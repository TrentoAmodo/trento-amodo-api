-- Routing functions on top of the routing schema restored from routing-data.sql.gz.
-- Idempotent: applied on every deploy (after the dataset) and at the end of etl/build.sh.

DROP FUNCTION IF EXISTS routing.plan_route(double precision, double precision, double precision, double precision,
  double precision, double precision, double precision, double precision, double precision, double precision);

-- Finds the cheapest walking path between two WGS84 coordinates.
--
-- The base cost of an edge is its walking time in the direction of travel (Tobler's hiking function over
-- the DTM profile), so the graph is directed: going uphill costs more than coming down. On top of it:
--
--   cost = time * (1 + w_unlit*(1-lit) + w_unshaded*(1-shade) + w_noise*noise + w_danger*danger
--                    + w_traffic*traffic + w_slope*slope + w_rough*rough
--                    + w_steps*is_steps + w_barrier*has_barrier)
--          + w_climb * climb_m
--
-- The weights are decided by the application (domain policy); this function only applies them.
-- Origin and destination are snapped onto the closest point of a nearby edge (not onto a vertex), so the
-- path starts and ends where the user actually is; among the few closest edges, the one giving the
-- cheapest overall path wins.
--
-- Returns one row per traversed (possibly partial) edge, in travel order, with the geometry and the
-- direction-dependent values (duration, ascent, descent) oriented in the direction of travel. Returns no
-- rows when either point is farther than max_snap_m from the network or when both snap onto the same
-- location.
CREATE OR REPLACE FUNCTION routing.plan_route(
  origin_lon double precision,
  origin_lat double precision,
  destination_lon double precision,
  destination_lat double precision,
  w_unlit double precision DEFAULT 0,
  w_unshaded double precision DEFAULT 0,
  w_noise double precision DEFAULT 0,
  w_danger double precision DEFAULT 0,
  w_traffic double precision DEFAULT 0,
  w_slope double precision DEFAULT 0,
  w_rough double precision DEFAULT 0,
  w_steps double precision DEFAULT 0,
  w_barrier double precision DEFAULT 0,
  w_climb double precision DEFAULT 0,
  max_snap_m double precision DEFAULT 300
)
RETURNS TABLE (
  seq integer,
  edge_id bigint,
  kind text,
  name text,
  length_m double precision,
  duration_s double precision,
  ascent_m double precision,
  descent_m double precision,
  lit double precision,
  shade double precision,
  noise double precision,
  danger double precision,
  traffic double precision,
  max_grade double precision,
  rough double precision,
  is_steps boolean,
  has_barrier boolean,
  has_elevation boolean,
  geojson text
)
LANGUAGE plpgsql
STABLE
-- PostGIS and pgRouting live in public; pin it so the function doesn't depend on the caller's search_path
-- (the restored dump, for instance, empties it for the rest of the session).
SET search_path = public
AS $fn$
DECLARE
  -- Snap candidates: up to 5 edges near each point (never stairs), within 25 m of the closest one.
  origin_edges bigint[];
  origin_fractions double precision[];
  origin_distances double precision[];
  destination_edges bigint[];
  destination_fractions double precision[];
  destination_distances double precision[];
  points_sql text;
  penalty text;
  edges_sql text;
BEGIN
  IF least(w_unlit, w_unshaded, w_noise, w_danger, w_traffic, w_slope, w_rough, w_steps, w_barrier, w_climb) < 0 THEN
    RAISE EXCEPTION 'Cost weights must be non-negative';
  END IF;

  -- The closest edge alone can be a poor entry point (e.g. a short stub that only leads to stairs), so a
  -- few nearby edges are tried and the cheapest combination wins, the walk to the network included.
  -- pgr_withPoints replaces a point lying exactly on a vertex (fraction 0 or 1) with the vertex itself,
  -- and then can't find it as a start/end: fractions are kept strictly inside their edges.
  SELECT array_agg(c.id ORDER BY c.d), array_agg(c.f ORDER BY c.d), array_agg(c.d ORDER BY c.d)
  INTO origin_edges, origin_fractions, origin_distances
  FROM (
    SELECT n.*, min(n.d) OVER () AS nearest
    FROM (
      SELECT e.id, least(greatest(ST_LineLocatePoint(e.geom, p.geom), 1e-6), 1 - 1e-6) AS f,
             ST_Distance(e.geom, p.geom) AS d
      FROM routing.edges e,
           (SELECT ST_Transform(ST_SetSRID(ST_MakePoint(origin_lon, origin_lat), 4326), 25832) AS geom) p
      WHERE ST_DWithin(e.geom, p.geom, max_snap_m) AND NOT e.is_steps
      ORDER BY e.geom <-> p.geom
      LIMIT 5
    ) n
  ) c
  WHERE c.d <= c.nearest + 25;

  SELECT array_agg(c.id ORDER BY c.d), array_agg(c.f ORDER BY c.d), array_agg(c.d ORDER BY c.d)
  INTO destination_edges, destination_fractions, destination_distances
  FROM (
    SELECT n.*, min(n.d) OVER () AS nearest
    FROM (
      SELECT e.id, least(greatest(ST_LineLocatePoint(e.geom, p.geom), 1e-6), 1 - 1e-6) AS f,
             ST_Distance(e.geom, p.geom) AS d
      FROM routing.edges e,
           (SELECT ST_Transform(ST_SetSRID(ST_MakePoint(destination_lon, destination_lat), 4326), 25832) AS geom) p
      WHERE ST_DWithin(e.geom, p.geom, max_snap_m) AND NOT e.is_steps
      ORDER BY e.geom <-> p.geom
      LIMIT 5
    ) n
  ) c
  WHERE c.d <= c.nearest + 25;

  IF origin_edges IS NULL OR destination_edges IS NULL THEN
    RETURN;
  END IF;

  -- Point ids: origin candidates 1..5, destination candidates 11..15 (negated as pgRouting node ids).
  SELECT 'SELECT pid, edge_id, fraction FROM (VALUES '
         || string_agg(format('(%s, %s::bigint, %s::float8)', pts.pt_id, pts.pt_edge, pts.pt_fraction), ', ')
         || ') AS p(pid, edge_id, fraction)'
  INTO points_sql
  FROM (
    SELECT o.k AS pt_id, o.e AS pt_edge, origin_fractions[o.k] AS pt_fraction
    FROM unnest(origin_edges) WITH ORDINALITY AS o(e, k)
    UNION ALL
    SELECT 10 + d.k, d.e, destination_fractions[d.k]
    FROM unnest(destination_edges) WITH ORDINALITY AS d(e, k)
  ) pts;

  -- The weights are typed double precision parameters, so formatting them into the SQL text is safe.
  penalty := format(
    '(1 + %s * (1 - lit) + %s * (1 - shade) + %s * noise + %s * danger + %s * traffic'
    || ' + %s * slope + %s * rough + %s * is_steps::int + %s * has_barrier::int)',
    w_unlit, w_unshaded, w_noise, w_danger, w_traffic, w_slope, w_rough, w_steps, w_barrier);
  edges_sql := format(
    'SELECT id, source, target, time_fwd_s * %1$s + %2$s * ascent_m AS cost, '
    || 'time_bwd_s * %1$s + %2$s * descent_m AS reverse_cost FROM routing.edges',
    penalty, w_climb);

  RETURN QUERY
  WITH results AS MATERIALIZED (
    SELECT r.*
    FROM pgr_withPoints(
      edges_sql,
      points_sql,
      (SELECT array_agg(-k) FROM generate_series(1, array_length(origin_edges, 1)) AS k),
      (SELECT array_agg(-(10 + k)) FROM generate_series(1, array_length(destination_edges, 1)) AS k),
      directed => true,
      details => false
    ) r
  ),
  best AS (
    -- The last row of each path (edge = -1) carries its total cost; add the walk to/from the network
    -- (straight line at ~5 km/h).
    SELECT r.start_pid, r.end_pid
    FROM results r
    WHERE r.edge = -1
    ORDER BY r.agg_cost
             + (origin_distances[abs(r.start_pid)] + destination_distances[abs(r.end_pid) - 10]) / 1.39
    LIMIT 1
  ),
  path AS (
    SELECT r.path_seq, r.node, r.edge, lead(r.node) OVER (ORDER BY r.path_seq) AS next_node
    FROM results r
    JOIN best b ON b.start_pid = r.start_pid AND b.end_pid = r.end_pid
  ),
  legs AS (
    -- Position (as a fraction along the edge) of the leg's start and end. Negative nodes are snapped
    -- points (see the point ids above); positive ones are graph vertices.
    SELECT p.path_seq, e.*,
           CASE WHEN p.node < 0 THEN
                  CASE WHEN -p.node < 10 THEN origin_fractions[-p.node] ELSE destination_fractions[-p.node - 10] END
                WHEN p.node = e.source THEN 0.0
                ELSE 1.0 END AS from_fraction,
           CASE WHEN p.next_node < 0 THEN
                  CASE WHEN -p.next_node < 10 THEN origin_fractions[-p.next_node] ELSE destination_fractions[-p.next_node - 10] END
                WHEN p.next_node = e.source THEN 0.0
                ELSE 1.0 END AS to_fraction
    FROM path p
    JOIN routing.edges e ON e.id = p.edge
    WHERE p.edge > 0
  ),
  oriented AS (
    SELECT l.*,
           l.from_fraction <= l.to_fraction AS forward,
           abs(l.to_fraction - l.from_fraction) AS share,
           CASE WHEN l.from_fraction <= l.to_fraction
                THEN ST_LineSubstring(l.geom, l.from_fraction, l.to_fraction)
                ELSE ST_Reverse(ST_LineSubstring(l.geom, l.to_fraction, l.from_fraction))
           END AS leg_geom
    FROM legs l
  )
  SELECT row_number() OVER (ORDER BY o.path_seq)::integer,
         o.id,
         o.kind,
         o.name,
         ST_Length(o.leg_geom),
         o.share * CASE WHEN o.forward THEN o.time_fwd_s ELSE o.time_bwd_s END,
         o.share * CASE WHEN o.forward THEN o.ascent_m ELSE o.descent_m END,
         o.share * CASE WHEN o.forward THEN o.descent_m ELSE o.ascent_m END,
         o.lit, o.shade, o.noise, o.danger, o.traffic,
         o.max_grade, o.rough, o.is_steps, o.has_barrier, o.has_elevation,
         ST_AsGeoJSON(ST_Transform(o.leg_geom, 4326), 7)
  FROM oriented o
  WHERE ST_Length(o.leg_geom) > 0
  ORDER BY o.path_seq;
END;
$fn$;
