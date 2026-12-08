#!/usr/bin/env bash
# Applies the versioned routing dataset and functions to a Postgres database.
# Used by .github/workflows/deploy-staging.yml on the staging server; runnable by hand as well.
#
# Usage: apply-routing-data.sh <ado-net-connection-string> <routing-data.sql.gz> <functions.sql>
#
# - The dataset is restored only when its SHA-256 differs from the one recorded in routing.dataset_meta,
#   so deploys without new data don't touch the tables.
# - Dataset and functions are applied in a single transaction: readers see either the old routing
#   schema or the new one, never a half-restored one (restoring the dataset drops the functions too).
# - Requires psql and the postgis + pgrouting extensions already created in the database
#   (see deploy/SERVER_SETUP.md).
set -euo pipefail

if [[ $# -ne 3 ]]; then
  echo "Usage: $0 <ado-net-connection-string> <routing-data.sql.gz> <functions.sql>" >&2
  exit 2
fi

CONNECTION_STRING="$1"
DATA_FILE="$2"
FUNCTIONS_FILE="$3"

# Translate the ADO.NET connection string used by the app (Host=...;Port=...;...) into libpq variables.
while IFS='=' read -r key value; do
  case "$(echo "$key" | tr '[:upper:]' '[:lower:]' | tr -d ' ')" in
    host|server) export PGHOST="$value" ;;
    port) export PGPORT="$value" ;;
    database) export PGDATABASE="$value" ;;
    username|userid|user) export PGUSER="$value" ;;
    password) export PGPASSWORD="$value" ;;
  esac
done < <(echo "$CONNECTION_STRING" | tr ';' '\n')

PSQL=(psql -X -q -v ON_ERROR_STOP=1)

NEW_SHA="$(sha256sum "$DATA_FILE" | cut -d' ' -f1)"
CURRENT_SHA="$("${PSQL[@]}" -At -c "SELECT sha256 FROM routing.dataset_meta" 2>/dev/null || true)"

if [[ "$NEW_SHA" == "$CURRENT_SHA" ]]; then
  echo "Routing dataset unchanged ($NEW_SHA): applying functions only."
  "${PSQL[@]}" --single-transaction -f "$FUNCTIONS_FILE"
else
  echo "Restoring routing dataset ${CURRENT_SHA:-<none>} -> $NEW_SHA."
  {
    gunzip -c "$DATA_FILE"
    cat <<SQL
CREATE TABLE routing.dataset_meta (sha256 text NOT NULL, applied_at timestamptz NOT NULL DEFAULT now());
INSERT INTO routing.dataset_meta (sha256) VALUES ('$NEW_SHA');
SET search_path = public;
SQL
    cat "$FUNCTIONS_FILE"
  } | "${PSQL[@]}" --single-transaction -o /dev/null -f -
fi

echo "Routing data applied."
