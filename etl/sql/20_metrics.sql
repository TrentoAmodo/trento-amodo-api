-- Computes the per-edge attributes used by the preference-aware cost (see db/routing/functions.sql).
-- Inputs: routing.edges (10_graph.sql), routing_staging.edge_samples (DTM samples every 5 m, from
-- etl/build.sh) and the staging layers. Distances in meters (EPSG:25832).
--
-- Tuning knobs, kept here so the trade-offs stay visible:
--   street lamp reach     20 m  (typical urban lamp spacing is 25-35 m)
--   tree shade reach       8 m  (canopy radius plus sidewalk offset)
--   incident reach        15 m  (accident coordinates fall on or next to the carriageway)
--   footway-to-street     12 m  (a sidewalk inherits noise/traffic from the street it runs along)
--   barrier reach        1.5 m
--   max grade window     20 m
--   slope                 0 below 4% max grade, 1 from 10% up (wheelchair ramps: 5-8%)

-- Elevation ---------------------------------------------------------------------------------------
-- Consecutive valid samples (points outside the DTM coverage are skipped).
CREATE TEMP TABLE sample_steps AS
SELECT s.edge_id,
       s.dist_m - lag(s.dist_m) OVER w AS run,
       s.z - lag(s.z) OVER w AS rise,
       s.z - lag(s.z, 4) OVER w AS rise_4,
       s.dist_m - lag(s.dist_m, 4) OVER w AS run_4,
       -- The DTM is bare earth: under a viaduct it shows the valley, over a tunnel the mountain. Grades
       -- beyond what the edge type allows are treated as such structures and taken as flat.
       CASE e.kind WHEN 'steps' THEN 1.0 WHEN 'street' THEN 0.25 ELSE 0.4 END AS max_plausible
FROM routing_staging.edge_samples s
JOIN routing.edges e ON e.id = s.edge_id
WHERE s.z IS NOT NULL
WINDOW w AS (PARTITION BY s.edge_id ORDER BY s.seq);

DELETE FROM sample_steps WHERE run IS NULL OR run <= 0;

UPDATE sample_steps SET rise = 0 WHERE abs(rise / run) > max_plausible;
UPDATE sample_steps SET rise_4 = NULL WHERE abs(rise_4 / nullif(run_4, 0)) > max_plausible;

-- Walking speed from Tobler's hiking function: 6 * exp(-3.5 * |grade + 0.05|) km/h, i.e. ~5 km/h on the
-- flat, faster on gentle descents, slower uphill and on steep descents.
WITH per_edge AS (
  SELECT edge_id,
         sum(greatest(rise, 0)) AS ascent,
         sum(greatest(-rise, 0)) AS descent,
         -- Over ~20 m windows: shorter windows mostly measure DTM noise (walls and embankments next
         -- to hillside roads). Edges shorter than that use their overall grade.
         coalesce(max(abs(rise_4) / run_4) FILTER (WHERE run_4 BETWEEN 16 AND 24),
                  abs(sum(rise)) / nullif(sum(run), 0)) AS max_grade,
         sum(run / (6 * exp(-3.5 * abs(rise / run + 0.05)) / 3.6)) AS time_fwd,
         sum(run / (6 * exp(-3.5 * abs(-rise / run + 0.05)) / 3.6)) AS time_bwd,
         sum(run) AS covered
  FROM sample_steps
  GROUP BY edge_id
)
UPDATE routing.edges e
SET has_elevation = true,
    ascent_m = p.ascent,
    descent_m = p.descent,
    max_grade = least(coalesce(p.max_grade, 0), 1),
    -- Scale to the full edge length when part of it falls outside the DTM coverage.
    time_fwd_s = p.time_fwd * e.length_m / p.covered,
    time_bwd_s = p.time_bwd * e.length_m / p.covered
FROM per_edge p
WHERE p.edge_id = e.id AND p.covered >= 0.5 * e.length_m;

-- No usable elevation: assume flat ground at 5 km/h.
UPDATE routing.edges
SET time_fwd_s = length_m / (5 / 3.6), time_bwd_s = length_m / (5 / 3.6)
WHERE NOT has_elevation;

UPDATE routing.edges
SET slope = least(1, greatest(0, (max_grade - 0.04) / 0.06));

-- Lighting: share of the edge length within reach of a street lamp --------------------------------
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

-- Shade: share of the edge length within reach of a tree or a tree row -----------------------------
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

-- Noise and traffic on streets ---------------------------------------------------------------------
-- Acoustic zoning class (1 = protected/quiet ... 6 = industrial), joined by the shared street fid and
-- rescaled as (class - 1) / 5; edges without a class get the median class (3).
UPDATE routing.edges e
SET noise = (coalesce(a.classe_acustica, 3) - 1) / 5.0
FROM routing_staging.acoustic a
WHERE e.kind = 'street' AND a.fid = e.source_fid;

UPDATE routing.edges
SET traffic = CASE
  WHEN tipo_stra LIKE 'SS %' OR tipo_stra LIKE 'SP %' OR tipo_stra = 'STRADA DELL''INTERPORTO' THEN 1.0
  WHEN tipo_arco = 'PRINCIPALE' THEN 0.7
  WHEN tipo_arco = 'SECONDARIO' THEN 0.4
  ELSE 0
END
WHERE kind = 'street';

-- Noise and traffic on OSM paths and steps: inherited from the closest street within 12 m (a sidewalk
-- is as noisy as its street; traffic is halved, since the pedestrian is off the carriageway).
-- Paths away from streets (parks, hillside paths) get class 2 noise and no traffic.
UPDATE routing.edges e
SET noise = coalesce(s.noise, 0.2),
    traffic = coalesce(s.traffic * 0.5, 0)
FROM routing.edges p
LEFT JOIN LATERAL (
  SELECT st.noise, st.traffic
  FROM routing.edges st
  WHERE st.kind = 'street' AND ST_DWithin(st.geom, p.geom, 12)
  ORDER BY st.geom <-> p.geom, st.id  -- id breaks ties, keeping the build deterministic
  LIMIT 1
) s ON true
WHERE p.id = e.id AND e.kind <> 'street';

-- Danger: recency-weighted road incidents near the edge -------------------------------------------
-- Per 100 m (with a 50 m floor on the length so very short edges at junctions don't explode), rescaled
-- against the 95th percentile and capped at 1. Weight: 1.0 for 2016 onwards, 0.5 for 2010-2015.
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

-- Accessibility -----------------------------------------------------------------------------------
-- Surface difficulty for wheelchairs and strollers, from OSM smoothness/surface/wheelchair tags.
UPDATE routing.edges
SET rough = CASE
  WHEN wheelchair = 'no' THEN 1.0
  WHEN smoothness IN ('bad', 'very_bad', 'horrible', 'very_horrible', 'impassable') THEN 1.0
  WHEN surface IN ('ground', 'dirt', 'earth', 'grass', 'sand', 'mud', 'gravel', 'pebblestone',
                   'rock', 'unpaved', 'woodchips', 'grass_paver') THEN 0.7
  WHEN surface IN ('fine_gravel', 'compacted') OR smoothness = 'intermediate' THEN 0.4
  WHEN surface IN ('sett', 'cobblestone', 'unhewn_cobblestone') THEN 0.3
  ELSE 0
END;

-- Barriers on or right next to the edge that a wheelchair can't pass: raised kerbs, blocks, stiles...
UPDATE routing.edges e
SET has_barrier = true
WHERE EXISTS (
  SELECT 1
  FROM (
    SELECT geom FROM routing_staging.barriers
    WHERE wheelchair = 'no'
       OR kerb IN ('raised', 'rolled')
       OR barrier IN ('block', 'stile', 'turnstile', 'kissing_gate', 'cycle_barrier', 'full-height_turnstile')
    UNION ALL
    SELECT geom FROM routing_staging.crossings WHERE kerb = 'raised'
  ) b
  WHERE ST_DWithin(e.geom, b.geom, 1.5)
);

-- Rewrite the tables in primary-key order: pg_dump follows the physical order, which the updates above
-- shuffle differently on each run. This keeps the exported dataset byte-identical across rebuilds.
CLUSTER routing.edges USING edges_pkey;
CLUSTER routing.vertices USING vertices_pkey;

ANALYZE routing.edges;
ANALYZE routing.vertices;
