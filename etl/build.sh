#!/usr/bin/env bash
# Builds the pedestrian routing dataset from the raw sources in data/ and exports it to
# db/routing/routing-data.sql.gz, the versioned artifact that the deploy workflow restores on staging.
#
# Runs locally only, against the docker-compose Postgres (PostGIS + pgRouting) and a one-shot GDAL
# container. Requirements: Docker, a running `docker compose up -d`, and a filled-in .env.
#
# Usage (from anywhere): etl/build.sh
set -euo pipefail

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$REPO_ROOT"

if [[ ! -f .env ]]; then
  echo "Missing .env (copy .env.example and fill it in)." >&2
  exit 1
fi
set -a
# shellcheck disable=SC1091
source .env
set +a

OUTPUT_FILE="db/routing/routing-data.sql.gz"
STAGING_SCHEMA="routing_staging"
# Host/port as seen from the GDAL container, on the compose network.
PG_CONN="PG:host=postgres port=5432 dbname=${POSTGRES_DB} user=${POSTGRES_USER} password=${POSTGRES_PASSWORD}"

psql_exec() {
  docker compose exec -T postgres psql -X -q -v ON_ERROR_STOP=1 -U "$POSTGRES_USER" -d "$POSTGRES_DB" "$@"
}

# Loads one layer into the staging schema. Extra arguments are passed to ogr2ogr (e.g. -select, -where).
# data/ is mounted read-only, so GDAL warns that WAL-enabled GeoPackages can't be opened normally and
# retries with IMMUTABLE=YES: that warning is harmless.
load_layer() {
  local source_file="$1" layer="$2" table="$3"
  shift 3
  echo "  - $source_file:$layer -> $STAGING_SCHEMA.$table"
  docker compose --progress quiet --profile etl run --rm -T gdal ogr2ogr -q \
    -f PostgreSQL "$PG_CONN" "/data/$source_file" "$layer" \
    -nln "$STAGING_SCHEMA.$table" \
    -t_srs EPSG:25832 \
    -lco GEOMETRY_NAME=geom -lco FID=fid -lco SPATIAL_INDEX=GIST \
    -overwrite "$@"
}

# Bare-earth terrain model (0.5 m), clipped to a corridor around the streets. Too heavy for git (see
# .gitignore): get it from the data maintainers. Only needed to rebuild the dataset.
DTM_FILE="data/lidar_2014.tiff"
if [[ ! -f "$DTM_FILE" ]]; then
  echo "Missing $DTM_FILE (the LiDAR terrain model, not versioned): ask the data maintainers for it." >&2
  exit 1
fi

# Samples the DTM every 5 m along each routing edge into routing_staging.edge_samples
# (edge_id, seq, dist_m, z). Points outside the DTM coverage get z = NULL.
sample_elevations() {
  local work
  work="$(mktemp -d)"
  trap 'rm -rf "$work"' RETURN

  psql_exec -At -F ' ' -c "
    SELECT e.id, s.seq, round(s.dist::numeric, 2),
           round(ST_X(p)::numeric, 3), round(ST_Y(p)::numeric, 3)
    FROM routing.edges e
    CROSS JOIN LATERAL (
      SELECT row_number() OVER (ORDER BY d) AS seq, d AS dist
      FROM (SELECT generate_series(0, floor(e.length_m / 5)::int) * 5.0 AS d
            UNION SELECT e.length_m) ds
    ) s
    CROSS JOIN LATERAL (SELECT ST_LineInterpolatePoint(e.geom, least(1, s.dist / e.length_m)) AS p) pt
    ORDER BY e.id, s.seq" > "$work/points.txt"

  cut -d' ' -f4,5 "$work/points.txt" \
    | docker compose --progress quiet --profile etl run --rm -T gdal \
        gdallocationinfo -valonly -geoloc "/$DTM_FILE" > "$work/z.txt"

  if [[ "$(wc -l < "$work/points.txt")" -ne "$(wc -l < "$work/z.txt")" ]]; then
    echo "Elevation sampling returned a different number of values than requested points." >&2
    return 1
  fi

  paste -d' ' <(cut -d' ' -f1-3 "$work/points.txt") "$work/z.txt" \
    | awk '{ z = ($4 == "" || $4 < -1000) ? "\\N" : $4; print $1 "\t" $2 "\t" $3 "\t" z }' \
    > "$work/samples.tsv"

  psql_exec -c "CREATE TABLE routing_staging.edge_samples (edge_id bigint, seq int, dist_m double precision, z double precision);"
  psql_exec -c "\\copy routing_staging.edge_samples FROM pstdin" < "$work/samples.tsv"
  echo "  - $(wc -l < "$work/samples.tsv") samples"
}

echo "==> Preparing database"
psql_exec <<SQL
CREATE EXTENSION IF NOT EXISTS postgis;
CREATE EXTENSION IF NOT EXISTS pgrouting;
DROP SCHEMA IF EXISTS $STAGING_SCHEMA CASCADE;
CREATE SCHEMA $STAGING_SCHEMA;
SQL

echo "==> Loading raw sources"
# Streets and acoustic classes are the same municipal graph: keep the original fids to join them 1:1.
load_layer streets.gpkg street_graph streets -preserve_fid -select "codice,desvia,tipo_arco,tipo_stra"
load_layer acustic.gpkg acoustic_graph acoustic -preserve_fid -select "codice,classe_acustica"
load_layer illumination.gpkg lamps lamps -select "highway"
load_layer tree.gpkg tree trees -select "natural"
load_layer tree.gpkg tree-row tree_rows -select "natural"
load_layer incidents.gpkg incidents incidents -select "anno"
load_layer boundaries.gpkg trento_municipality boundary -select "COMUNE"
# OpenStreetMap pedestrian network and accessibility features.
load_layer accessibility.gpkg surfaces_and_inclines paths -select "osm_id,name,highway,surface,smoothness,wheelchair"
load_layer accessibility.gpkg steps steps -select "osm_id,handrail,ramp"
load_layer accessibility.gpkg kerbs_and_barriers_points barriers -select "barrier,kerb,wheelchair"
load_layer accessibility.gpkg crossings_points crossings -select "kerb,crossing"

echo "==> Building routing graph"
psql_exec -f /etl/sql/10_graph.sql

echo "==> Sampling elevations from $DTM_FILE"
sample_elevations

echo "==> Computing edge metrics"
psql_exec -f /etl/sql/20_metrics.sql

echo "==> Exporting $OUTPUT_FILE"
{
  cat <<'SQL'
-- Pedestrian routing dataset for TrentoAModo, generated by etl/build.sh. Do not edit by hand.
-- Restored on staging by .github/workflows/deploy-staging.yml (in a single transaction), then
-- db/routing/functions.sql is (re)applied on top of it.
DROP SCHEMA IF EXISTS routing CASCADE;
CREATE SCHEMA routing;
SQL
  docker compose exec -T postgres pg_dump -U "$POSTGRES_USER" -d "$POSTGRES_DB" \
    --table='routing.*' --no-owner --no-privileges --no-comments
} | gzip -n -9 > "$OUTPUT_FILE"

echo "==> Applying db/routing/functions.sql locally"
psql_exec -f /db/routing/functions.sql

psql_exec -c "DROP SCHEMA $STAGING_SCHEMA CASCADE;"

echo "Done: $(du -h "$OUTPUT_FILE" | cut -f1) written to $OUTPUT_FILE"
