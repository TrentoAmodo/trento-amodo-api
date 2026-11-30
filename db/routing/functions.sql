-- Routing functions on top of the routing schema restored from routing-data.sql.gz.
-- Idempotent: applied on every deploy (after the dataset) and at the end of etl/build.sh.

-- Finds the cheapest walking path between two WGS84 coordinates.
--
-- Each edge costs length_m * (1 + w_unlit*(1-lit) + w_unshaded*(1-shade) + w_noise*noise
--                               + w_danger*danger + w_traffic*traffic).
-- The weights are decided by the application (domain policy); this function only applies them.
-- Origin and destination are snapped onto the closest point of the closest edge (not the closest
-- vertex), so the path starts and ends where the user actually is.
--
-- Returns one row per traversed (possibly partial) edge, in travel order, with the geometry oriented
-- in the direction of travel. Returns no rows when either point is farther than max_snap_m from the
-- network or when both snap onto the same location.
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
  max_snap_m double precision DEFAULT 300
)
RETURNS TABLE (
  seq integer,
  edge_id bigint,
  street_name text,
  length_m double precision,
  lit double precision,
  shade double precision,
  noise double precision,
  danger double precision,
  traffic double precision,
  geojson text
)
LANGUAGE plpgsql
STABLE
-- PostGIS and pgRouting live in public; pin it so the function doesn't depend on the caller's search_path
-- (the restored dump, for instance, empties it for the rest of the session).
SET search_path = public
AS $fn$
DECLARE
  origin_edge bigint;
  origin_fraction double precision;
  destination_edge bigint;
  destination_fraction double precision;
  edges_sql text;
BEGIN
  IF least(w_unlit, w_unshaded, w_noise, w_danger, w_traffic) < 0 THEN
    RAISE EXCEPTION 'Cost weights must be non-negative';
  END IF;

  SELECT e.id, ST_LineLocatePoint(e.geom, p.geom)
  INTO origin_edge, origin_fraction
  FROM routing.edges e,
       (SELECT ST_Transform(ST_SetSRID(ST_MakePoint(origin_lon, origin_lat), 4326), 25832) AS geom) p
  WHERE ST_DWithin(e.geom, p.geom, max_snap_m)
  ORDER BY e.geom <-> p.geom
  LIMIT 1;

  SELECT e.id, ST_LineLocatePoint(e.geom, p.geom)
  INTO destination_edge, destination_fraction
  FROM routing.edges e,
       (SELECT ST_Transform(ST_SetSRID(ST_MakePoint(destination_lon, destination_lat), 4326), 25832) AS geom) p
  WHERE ST_DWithin(e.geom, p.geom, max_snap_m)
  ORDER BY e.geom <-> p.geom
  LIMIT 1;

  IF origin_edge IS NULL OR destination_edge IS NULL THEN
    RETURN;
  END IF;

  -- The weights are typed double precision parameters, so formatting them into the SQL text is safe.
  edges_sql := format(
    'SELECT id, source, target, '
    || 'length_m * (1 + %s * (1 - lit) + %s * (1 - shade) + %s * noise + %s * danger + %s * traffic) AS cost '
    || 'FROM routing.edges',
    w_unlit, w_unshaded, w_noise, w_danger, w_traffic);

  RETURN QUERY
  WITH points AS (
    SELECT 1 AS pid, origin_edge AS edge_id, origin_fraction AS fraction
    UNION ALL
    SELECT 2, destination_edge, destination_fraction
  ),
  path AS (
    SELECT r.path_seq, r.node, r.edge, lead(r.node) OVER (ORDER BY r.path_seq) AS next_node
    FROM pgr_withPoints(
      edges_sql,
      format('SELECT pid, edge_id, fraction FROM (VALUES (1, %s::bigint, %s::float8), (2, %s::bigint, %s::float8)) AS p(pid, edge_id, fraction)',
             origin_edge, origin_fraction, destination_edge, destination_fraction),
      -1, -2,
      directed => false,
      details => false
    ) r
  ),
  legs AS (
    -- Position (as a fraction along the edge) of the leg's start and end. Negative nodes are the
    -- snapped origin (-1) and destination (-2); positive ones are graph vertices.
    SELECT p.path_seq, e.*,
           CASE p.node WHEN -1 THEN origin_fraction
                       WHEN -2 THEN destination_fraction
                       WHEN e.source THEN 0.0
                       ELSE 1.0 END AS from_fraction,
           CASE p.next_node WHEN -1 THEN origin_fraction
                            WHEN -2 THEN destination_fraction
                            WHEN e.source THEN 0.0
                            ELSE 1.0 END AS to_fraction
    FROM path p
    JOIN routing.edges e ON e.id = p.edge
    WHERE p.edge > 0
  ),
  oriented AS (
    SELECT l.*,
           CASE WHEN l.from_fraction <= l.to_fraction
                THEN ST_LineSubstring(l.geom, l.from_fraction, l.to_fraction)
                ELSE ST_Reverse(ST_LineSubstring(l.geom, l.to_fraction, l.from_fraction))
           END AS leg_geom
    FROM legs l
  )
  SELECT row_number() OVER (ORDER BY o.path_seq)::integer,
         o.id,
         o.street_name,
         ST_Length(o.leg_geom),
         o.lit, o.shade, o.noise, o.danger, o.traffic,
         ST_AsGeoJSON(ST_Transform(o.leg_geom, 4326), 7)
  FROM oriented o
  WHERE ST_Length(o.leg_geom) > 0
  ORDER BY o.path_seq;
END;
$fn$;
