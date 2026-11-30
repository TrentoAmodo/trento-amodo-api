-- Builds the pedestrian routing graph (routing.edges, routing.vertices) from the municipal street graph.
-- Input: routing_staging.streets (EPSG:25832). Lengths and distances are in meters.

DROP SCHEMA IF EXISTS routing CASCADE;
CREATE SCHEMA routing;

-- 1. Street edges a pedestrian may walk on. The municipal graph is car-oriented: drop the motorway
--    and the SS 12 interchange ramps. One-way flags (sensouni) are ignored, since they don't apply on foot.
CREATE TEMP TABLE walkable AS
SELECT s.fid AS source_fid,
       s.codice,
       s.desvia AS street_name,
       s.tipo_arco,
       s.tipo_stra,
       ST_SnapToGrid(ST_Force2D(s.geom), 0.01) AS geom
FROM routing_staging.streets s
WHERE coalesce(s.tipo_stra, '') NOT IN ('Autostrada A22', 'SS 12 svincoli')
  AND ST_Length(s.geom) > 0;

CREATE INDEX ON walkable USING gist (geom);

-- 2. Node "T" junctions: dangling endpoints that lie on the interior of another edge without a shared
--    vertex there. Each such edge is split at those points so the junction becomes routable.
CREATE TEMP TABLE endpoints AS
SELECT pt AS geom
FROM (
  SELECT ST_StartPoint(geom) AS pt FROM walkable
  UNION ALL
  SELECT ST_EndPoint(geom) FROM walkable
) e
GROUP BY pt
HAVING count(*) = 1;

CREATE TEMP TABLE split_points AS
SELECT w.source_fid, ST_Collect(e.geom) AS points
FROM walkable w
JOIN endpoints e
  ON ST_DWithin(w.geom, e.geom, 0.05)
 AND NOT ST_DWithin(ST_StartPoint(w.geom), e.geom, 0.05)
 AND NOT ST_DWithin(ST_EndPoint(w.geom), e.geom, 0.05)
GROUP BY w.source_fid;

CREATE TABLE routing.edges (
  id          bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  source_fid  integer NOT NULL,  -- fid in the original streets/acoustic layers
  street_name text,
  tipo_arco   text,
  tipo_stra   text,
  source      bigint,
  target      bigint,
  length_m    double precision NOT NULL,
  -- Edge conditions, each normalized to [0, 1]; filled in by 20_metrics.sql.
  lit         double precision NOT NULL DEFAULT 0,  -- share of the edge length near a street lamp
  shade       double precision NOT NULL DEFAULT 0,  -- share of the edge length near trees
  noise       double precision NOT NULL DEFAULT 0,  -- acoustic zoning class, rescaled
  danger      double precision NOT NULL DEFAULT 0,  -- road incident density, rescaled
  traffic     double precision NOT NULL DEFAULT 0,  -- road hierarchy (main / provincial / state roads)
  geom        geometry(LineString, 25832) NOT NULL
);

INSERT INTO routing.edges (source_fid, street_name, tipo_arco, tipo_stra, length_m, geom)
SELECT source_fid, street_name, tipo_arco, tipo_stra, ST_Length(geom), geom
FROM (
  SELECT w.source_fid, w.street_name, w.tipo_arco, w.tipo_stra,
         (ST_Dump(
            CASE WHEN sp.points IS NULL THEN w.geom
                 ELSE ST_Split(ST_Snap(w.geom, sp.points, 0.05), sp.points)
            END)).geom AS geom
  FROM walkable w
  LEFT JOIN split_points sp USING (source_fid)
) parts
WHERE ST_Length(geom) > 0
ORDER BY source_fid, ST_X(ST_StartPoint(geom)), ST_Y(ST_StartPoint(geom));

-- 3. Topology: one vertex per distinct edge endpoint, then source/target on each edge.
CREATE TEMP TABLE extracted_vertices AS
SELECT id, in_edges, out_edges, geom
FROM pgr_extractVertices('SELECT id, geom FROM routing.edges ORDER BY id');

UPDATE routing.edges e SET source = v.id
FROM (SELECT id, unnest(out_edges) AS edge FROM extracted_vertices) v
WHERE e.id = v.edge;

UPDATE routing.edges e SET target = v.id
FROM (SELECT id, unnest(in_edges) AS edge FROM extracted_vertices) v
WHERE e.id = v.edge;

ALTER TABLE routing.edges
  ALTER COLUMN source SET NOT NULL,
  ALTER COLUMN target SET NOT NULL;

-- 4. Keep only the largest connected component: a start/end point snapped onto a small isolated
--    fragment (e.g. a stretch cut off by the removed motorway) could never reach anything else.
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
