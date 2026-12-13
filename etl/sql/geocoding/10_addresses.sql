-- Builds the address dataset used by the geocoding endpoints (schema geocoding) from:
--   - the municipal house numbers (geocoding_staging.house_numbers, civic.gpkg);
--   - the municipal street graph (geocoding_staging.streets, streets.gpkg), for the street names and
--     for streets that have no house numbers.
-- Street names are kept exactly as in the official sources ("PIAZZA C. BATTISTI"): matching and
-- display formatting are business rules of the application, not of the dataset.
-- All geometries are EPSG:25832; latitude/longitude are precomputed in WGS84 for the application.

DROP SCHEMA IF EXISTS geocoding CASCADE;
CREATE SCHEMA geocoding;

-- 1. House numbers ------------------------------------------------------------------------------
CREATE TABLE geocoding.house_numbers (
  id           integer PRIMARY KEY,
  street_code  integer NOT NULL,
  number       integer NOT NULL,
  suffix       text,               -- letter or digit after the number ("A", "1"), NULL when absent
  number_text  text NOT NULL,      -- official full house number ("12", "12A", "12/1")
  label        text NOT NULL,      -- official label ("VIA ROMA, 18")
  postal_code  text NOT NULL,
  hamlet       text NOT NULL,      -- sobborgo ("Trento", "Povo", ...)
  entrance     text NOT NULL,      -- home | gate | other
  latitude     double precision NOT NULL,
  longitude    double precision NOT NULL,
  geom         geometry(Point, 25832) NOT NULL
);

INSERT INTO geocoding.house_numbers
  (id, street_code, number, suffix, number_text, label, postal_code, hamlet, entrance, latitude, longitude, geom)
SELECT h.fid,
       h.strada,
       h.civico_num,
       nullif(upper(btrim(h.civico_let)), ''),
       btrim(h.civico_alf),
       btrim(h.fumetto),
       h.cap::text,
       btrim(h.sobborgo),
       CASE lower(btrim(h.ingresso)) WHEN 'abitazione' THEN 'home' WHEN 'cancello' THEN 'gate' ELSE 'other' END,
       ST_Y(ST_Transform(p.geom, 4326)),
       ST_X(ST_Transform(p.geom, 4326)),
       p.geom
FROM geocoding_staging.house_numbers h
CROSS JOIN LATERAL (SELECT ST_Force2D(h.geom)::geometry(Point, 25832) AS geom) p;

CREATE INDEX house_numbers_street_idx ON geocoding.house_numbers (street_code);
-- For spatial queries on the dataset (the API does its lookups in memory).
CREATE INDEX house_numbers_geom_idx ON geocoding.house_numbers USING gist (geom);

-- 2. Streets ------------------------------------------------------------------------------------
-- One row per street code. The name comes from the house numbers when the street has any (it's the
-- name the official labels use), otherwise from the street graph. The representative point (used when
-- the query has no house number, or the number doesn't exist) is the point of the street geometry
-- closest to its centroid, so it always lies on the street; streets without arcs fall back to the
-- house number closest to the centroid of their house numbers.
CREATE TABLE geocoding.streets (
  code       integer PRIMARY KEY,
  name       text NOT NULL,
  hamlets    text[] NOT NULL,       -- hamlets of its house numbers (empty when it has none)
  latitude   double precision NOT NULL,
  longitude  double precision NOT NULL,
  geom       geometry(Point, 25832) NOT NULL
);

WITH civic_streets AS (
  SELECT street_code AS code,
         mode() WITHIN GROUP (ORDER BY btrim(s.desvia)) AS name,
         array_agg(DISTINCT hamlet ORDER BY hamlet) AS hamlets,
         ST_Collect(h.geom) AS points
  FROM geocoding.house_numbers h
  JOIN geocoding_staging.house_numbers s ON s.fid = h.id
  GROUP BY street_code
),
graph_streets AS (
  SELECT codice AS code,
         mode() WITHIN GROUP (ORDER BY btrim(desvia)) AS name,
         ST_Collect(ST_Force2D(geom)) AS lines
  FROM geocoding_staging.streets
  WHERE codice > 0 AND nullif(btrim(desvia), '') IS NOT NULL
  GROUP BY codice
),
merged AS (
  SELECT coalesce(c.code, g.code) AS code,
         coalesce(c.name, g.name) AS name,
         coalesce(c.hamlets, ARRAY[]::text[]) AS hamlets,
         CASE
           WHEN g.lines IS NOT NULL THEN ST_ClosestPoint(g.lines, ST_Centroid(g.lines))
           ELSE (SELECT d.geom
                 FROM ST_Dump(c.points) d
                 ORDER BY d.geom <-> ST_Centroid(c.points)
                 LIMIT 1)
         END AS geom
  FROM civic_streets c
  FULL JOIN graph_streets g ON g.code = c.code
)
INSERT INTO geocoding.streets (code, name, hamlets, latitude, longitude, geom)
SELECT code, name, hamlets,
       ST_Y(ST_Transform(geom, 4326)), ST_X(ST_Transform(geom, 4326)),
       geom::geometry(Point, 25832)
FROM merged;

ALTER TABLE geocoding.house_numbers
  ADD CONSTRAINT house_numbers_street_fk FOREIGN KEY (street_code) REFERENCES geocoding.streets (code);

ANALYZE geocoding.house_numbers;
ANALYZE geocoding.streets;
