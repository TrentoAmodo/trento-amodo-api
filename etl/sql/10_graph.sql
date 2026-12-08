-- Builds the pedestrian routing graph (routing.edges, routing.vertices) by merging:
--   - the municipal street graph (routing_staging.streets), car-oriented but complete;
--   - the OpenStreetMap pedestrian network (routing_staging.paths: footways, paths, pedestrian areas...);
--   - OpenStreetMap stairs (routing_staging.steps).
-- The two sources don't share vertices, so they are connected here:
--   1. dangling line ends are snapped onto the closest line within 3 m (with a short connector);
--   2. OSM lines are split wherever they cross another line (e.g. a crossing footway over a street).
--   Street-street crossings are NOT split: the municipal graph is already noded, and its unnoded
--   crossings are over/underpasses. Known limitation: OSM ways have no bridge/tunnel tags here, so an
--   OSM footway passing over a street on a bridge gets connected to it.
-- All geometries are EPSG:25832, lengths in meters.

DROP SCHEMA IF EXISTS routing CASCADE;
CREATE SCHEMA routing;

-- 1. Source lines -------------------------------------------------------------------------------
CREATE TEMP TABLE lines (
  line_id     serial PRIMARY KEY,
  kind        text NOT NULL,      -- street | path | steps
  source_fid  integer NOT NULL,   -- fid in the source layer (street fid = acoustic fid)
  name        text,
  highway     text,
  tipo_arco   text,
  tipo_stra   text,
  surface     text,
  smoothness  text,
  wheelchair  text,
  geom        geometry(LineString, 25832) NOT NULL
);

-- Streets a pedestrian may walk on: drop the motorway and the SS 12 interchange ramps.
INSERT INTO lines (kind, source_fid, name, tipo_arco, tipo_stra, geom)
SELECT 'street', fid, desvia, tipo_arco, tipo_stra, ST_SnapToGrid(ST_Force2D(geom), 0.01)
FROM routing_staging.streets
WHERE coalesce(tipo_stra, '') NOT IN ('Autostrada A22', 'SS 12 svincoli')
ORDER BY fid;

INSERT INTO lines (kind, source_fid, name, highway, surface, smoothness, wheelchair, geom)
SELECT 'path', fid, name, highway, surface, smoothness, wheelchair, ST_SnapToGrid(ST_Force2D(geom), 0.01)
FROM routing_staging.paths
-- Lines without a highway tag are area outlines (e.g. the cathedral's), not walkable ways.
WHERE highway IS NOT NULL AND highway NOT IN ('construction', 'elevator')
ORDER BY fid;

INSERT INTO lines (kind, source_fid, highway, geom)
SELECT 'steps', fid, 'steps', ST_SnapToGrid(ST_Force2D(geom), 0.01)
FROM routing_staging.steps
ORDER BY fid;

DELETE FROM lines WHERE ST_Length(geom) < 0.05;
CREATE INDEX ON lines USING gist (geom);

-- 2. Snap dangling ends -------------------------------------------------------------------------
-- An end is dangling when no other line starts or ends there. Each dangling end within 3 m of another
-- line gets extended to the closest point of that line, where the target is split later on.
CREATE TEMP TABLE line_ends AS
SELECT line_id, true AS is_start, ST_StartPoint(geom) AS geom FROM lines
UNION ALL
SELECT line_id, false, ST_EndPoint(geom) FROM lines;

CREATE INDEX ON line_ends USING gist (geom);

CREATE TEMP TABLE snaps AS
SELECT d.line_id, d.is_start, t.line_id AS target_id, ST_ClosestPoint(t.geom, d.geom) AS point
FROM line_ends d
CROSS JOIN LATERAL (
  SELECT l.line_id, l.geom
  FROM lines l
  WHERE l.line_id <> d.line_id AND ST_DWithin(l.geom, d.geom, 3)
  ORDER BY l.geom <-> d.geom
  LIMIT 1
) t
WHERE NOT EXISTS (
  SELECT 1 FROM line_ends o
  WHERE o.line_id <> d.line_id AND ST_DWithin(o.geom, d.geom, 0.05)
);

UPDATE lines l
SET geom = CASE WHEN s.is_start THEN ST_AddPoint(l.geom, s.point, 0) ELSE ST_AddPoint(l.geom, s.point) END
FROM snaps s
WHERE s.line_id = l.line_id
  AND ST_Distance(s.point, CASE WHEN s.is_start THEN ST_StartPoint(l.geom) ELSE ST_EndPoint(l.geom) END) > 0.01;

-- 3. Split points: snap targets plus crossings between an OSM line and any other line ------------
CREATE TEMP TABLE split_points (line_id integer, point geometry(Point, 25832));

INSERT INTO split_points SELECT target_id, point FROM snaps;

INSERT INTO split_points
SELECT x.line_id, (ST_Dump(x.points)).geom
FROM (
  SELECT a.line_id AS a_id, b.line_id AS b_id,
         ST_CollectionExtract(ST_Intersection(a.geom, b.geom), 1) AS points
  FROM lines a
  JOIN lines b ON a.line_id < b.line_id AND ST_Intersects(a.geom, b.geom)
  WHERE a.kind <> 'street' OR b.kind <> 'street'
) i
CROSS JOIN LATERAL (VALUES (i.a_id, i.points), (i.b_id, i.points)) AS x(line_id, points)
WHERE NOT ST_IsEmpty(i.points);

-- 4. Cut every line at its split points ---------------------------------------------------------
CREATE TEMP TABLE cuts AS
SELECT line_id, fraction
FROM (
  SELECT l.line_id, ST_LineLocatePoint(l.geom, p.point) AS fraction, ST_Length(l.geom) AS len
  FROM split_points p JOIN lines l USING (line_id)
) c
WHERE fraction * len > 0.05 AND (1 - fraction) * len > 0.05
UNION
SELECT line_id, 0 FROM lines
UNION
SELECT line_id, 1 FROM lines;

CREATE TEMP TABLE pieces AS
SELECT l.line_id, ST_LineSubstring(l.geom, c.fraction, c.next_fraction) AS geom
FROM (
  SELECT line_id, fraction, lead(fraction) OVER (PARTITION BY line_id ORDER BY fraction) AS next_fraction
  FROM cuts
) c
JOIN lines l USING (line_id)
WHERE c.next_fraction IS NOT NULL AND c.next_fraction - c.fraction > 0;

-- Very close fractions can degenerate into a point.
DELETE FROM pieces WHERE GeometryType(geom) <> 'LINESTRING';

-- 5. Merge piece ends closer than 5 cm into one vertex (the cut points of two crossing lines are
--    computed separately and differ by floating-point noise) --------------------------------------
ALTER TABLE pieces ADD COLUMN piece_id serial;

CREATE TEMP TABLE piece_ends AS
SELECT piece_id, true AS is_start, ST_StartPoint(geom) AS geom FROM pieces
UNION ALL
SELECT piece_id, false, ST_EndPoint(geom) FROM pieces;

CREATE TEMP TABLE end_clusters AS
SELECT piece_id, is_start, ST_ClusterDBSCAN(geom, 0.05, 1) OVER () AS cluster_id, geom
FROM piece_ends;

CREATE TEMP TABLE cluster_points AS
SELECT cluster_id, ST_SnapToGrid(ST_Centroid(ST_Collect(geom)), 0.001) AS geom
FROM end_clusters
GROUP BY cluster_id;

UPDATE pieces p
SET geom = ST_SetPoint(p.geom, 0, c.geom)
FROM end_clusters e JOIN cluster_points c USING (cluster_id)
WHERE e.piece_id = p.piece_id AND e.is_start;

UPDATE pieces p
SET geom = ST_SetPoint(p.geom, ST_NPoints(p.geom) - 1, c.geom)
FROM end_clusters e JOIN cluster_points c USING (cluster_id)
WHERE e.piece_id = p.piece_id AND NOT e.is_start;

-- 6. Edges --------------------------------------------------------------------------------------
CREATE TABLE routing.edges (
  id           bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  kind         text NOT NULL,     -- street | path | steps
  source_fid   integer NOT NULL,  -- fid in the source layer (streets: same as the acoustic layer)
  name         text,
  highway      text,
  tipo_arco    text,
  tipo_stra    text,
  surface      text,
  smoothness   text,
  wheelchair   text,
  source       bigint,
  target       bigint,
  length_m     double precision NOT NULL,
  -- Elevation, from the DTM (20_metrics.sql). "fwd" is source -> target, "bwd" the other way round.
  has_elevation boolean NOT NULL DEFAULT false,
  ascent_m     double precision NOT NULL DEFAULT 0,  -- climb going source -> target
  descent_m    double precision NOT NULL DEFAULT 0,  -- drop going source -> target
  max_grade    double precision NOT NULL DEFAULT 0,  -- steepest ~20 m stretch, as a ratio (0.08 = 8%)
  time_fwd_s   double precision NOT NULL DEFAULT 0,  -- walking time source -> target (Tobler)
  time_bwd_s   double precision NOT NULL DEFAULT 0,  -- walking time target -> source
  -- Conditions, each normalized to [0, 1] (20_metrics.sql).
  lit          double precision NOT NULL DEFAULT 0,  -- share of the edge near a street lamp
  shade        double precision NOT NULL DEFAULT 0,  -- share of the edge near trees
  noise        double precision NOT NULL DEFAULT 0,  -- acoustic zoning class, rescaled
  danger       double precision NOT NULL DEFAULT 0,  -- road incident density, rescaled
  traffic      double precision NOT NULL DEFAULT 0,  -- motor traffic from the road hierarchy
  -- Accessibility.
  is_steps     boolean NOT NULL DEFAULT false,
  slope        double precision NOT NULL DEFAULT 0,  -- 0 below 4% max grade, 1 from 10% up
  rough        double precision NOT NULL DEFAULT 0,  -- surface difficulty (unpaved, bad smoothness...)
  has_barrier  boolean NOT NULL DEFAULT false,       -- raised kerb, blocks, cycle barriers... on the edge
  geom         geometry(LineString, 25832) NOT NULL
);

INSERT INTO routing.edges (kind, source_fid, name, highway, tipo_arco, tipo_stra, surface, smoothness,
                           wheelchair, is_steps, length_m, geom)
SELECT l.kind, l.source_fid, l.name, l.highway, l.tipo_arco, l.tipo_stra, l.surface, l.smoothness,
       l.wheelchair, l.kind = 'steps', ST_Length(p.geom), p.geom
FROM pieces p
JOIN lines l USING (line_id)
WHERE ST_Length(p.geom) >= 0.05
ORDER BY l.line_id, ST_X(ST_StartPoint(p.geom)), ST_Y(ST_StartPoint(p.geom));

-- 7. Topology -----------------------------------------------------------------------------------
CREATE TEMP TABLE extracted_vertices AS
SELECT id, in_edges, out_edges, geom
FROM pgr_extractVertices('SELECT id, geom FROM routing.edges ORDER BY id');

UPDATE routing.edges e SET source = v.id
FROM (SELECT id, unnest(out_edges) AS edge FROM extracted_vertices) v
WHERE e.id = v.edge;

UPDATE routing.edges e SET target = v.id
FROM (SELECT id, unnest(in_edges) AS edge FROM extracted_vertices) v
WHERE e.id = v.edge;

-- Self-loops (closed rings that were never split) are useless for routing.
DELETE FROM routing.edges WHERE source = target;

ALTER TABLE routing.edges
  ALTER COLUMN source SET NOT NULL,
  ALTER COLUMN target SET NOT NULL;

-- 8. Keep only the largest connected component --------------------------------------------------
CREATE TEMP TABLE components AS
SELECT node, component
FROM pgr_connectedComponents('SELECT id, source, target, length_m AS cost, length_m AS reverse_cost FROM routing.edges');

DELETE FROM routing.edges e
WHERE NOT EXISTS (
  SELECT 1
  FROM components c
  WHERE c.node = e.source
    AND c.component = (SELECT component FROM components GROUP BY component ORDER BY count(*) DESC, component LIMIT 1)
);

CREATE TABLE routing.vertices AS
SELECT v.id, v.geom::geometry(Point, 25832) AS geom
FROM extracted_vertices v
WHERE EXISTS (SELECT 1 FROM routing.edges e WHERE e.source = v.id OR e.target = v.id)
ORDER BY v.id;

ALTER TABLE routing.vertices ADD PRIMARY KEY (id);

CREATE INDEX edges_geom_idx ON routing.edges USING gist (geom);
CREATE INDEX vertices_geom_idx ON routing.vertices USING gist (geom);
