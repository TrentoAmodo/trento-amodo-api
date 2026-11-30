-- Computes the per-edge conditions used by the preference-aware cost (see db/routing/functions.sql).
-- Every metric is normalized to [0, 1]. Distances are in meters (EPSG:25832).
--
-- Tuning knobs, kept here so the trade-offs stay visible:
--   street lamp reach     20 m  (typical urban lamp spacing is 25-35 m)
--   tree shade reach       8 m  (canopy radius plus sidewalk offset)
--   incident reach        15 m  (accident coordinates fall on or next to the carriageway)
--   incident window       2010+ (older records weigh less; see recency weight below)

-- Lighting: share of the edge length within reach of a street lamp.
WITH coverage AS (
  SELECT e.id, ST_Union(ST_Buffer(l.geom, 20, 8)) AS area
  FROM routing.edges e
  JOIN routing_staging.lamps l ON ST_DWithin(e.geom, l.geom, 20)
  GROUP BY e.id
)
UPDATE routing.edges e
SET lit = least(1, ST_Length(ST_Intersection(e.geom, c.area)) / e.length_m)
FROM coverage c
WHERE e.id = c.id;

-- Shade: share of the edge length within reach of a tree or a tree row.
WITH shade_sources AS (
  SELECT geom FROM routing_staging.trees
  UNION ALL
  SELECT geom FROM routing_staging.tree_rows
),
coverage AS (
  SELECT e.id, ST_Union(ST_Buffer(t.geom, 8, 8)) AS area
  FROM routing.edges e
  JOIN shade_sources t ON ST_DWithin(e.geom, t.geom, 8)
  GROUP BY e.id
)
UPDATE routing.edges e
SET shade = least(1, ST_Length(ST_Intersection(e.geom, c.area)) / e.length_m)
FROM coverage c
WHERE e.id = c.id;

-- Noise: acoustic zoning class (1 = protected/quiet ... 6 = industrial), same feature ids as the street
-- graph. Rescaled as (class - 1) / 5. Edges without a class get the median class (3).
UPDATE routing.edges e
SET noise = (coalesce(a.classe_acustica, 3) - 1) / 5.0
FROM routing_staging.acoustic a
WHERE a.fid = e.source_fid;

-- Danger: recency-weighted road incidents near the edge, per 100 m (with a 50 m floor on the length so
-- very short edges at junctions don't explode), rescaled against the 95th percentile and capped at 1.
-- Weight: 1.0 for 2016 onwards, 0.5 for 2010-2015, older or undated records are ignored.
WITH weighted AS (
  SELECT geom,
         CASE WHEN anno >= 2016 THEN 1.0
              WHEN anno >= 2010 THEN 0.5
              ELSE 0 END AS weight
  FROM routing_staging.incidents
),
density AS (
  SELECT e.id, sum(w.weight) * 100 / greatest(e.length_m, 50) AS value
  FROM routing.edges e
  JOIN weighted w ON w.weight > 0 AND ST_DWithin(e.geom, w.geom, 15)
  GROUP BY e.id, e.length_m
),
reference AS (
  SELECT percentile_cont(0.95) WITHIN GROUP (ORDER BY value) AS p95 FROM density
)
UPDATE routing.edges e
SET danger = least(1, d.value / r.p95)
FROM density d, reference r
WHERE e.id = d.id AND r.p95 > 0;

-- Traffic: road hierarchy as a proxy for motor traffic next to the pedestrian.
UPDATE routing.edges
SET traffic = CASE
  WHEN tipo_stra LIKE 'SS %' OR tipo_stra LIKE 'SP %' OR tipo_stra = 'STRADA DELL''INTERPORTO' THEN 1.0
  WHEN tipo_arco = 'PRINCIPALE' THEN 0.7
  WHEN tipo_arco = 'SECONDARIO' THEN 0.4
  ELSE 0
END;

ANALYZE routing.edges;
ANALYZE routing.vertices;
