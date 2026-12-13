#!/usr/bin/env bash
# Applies a versioned dataset (and optionally its SQL functions) to a Postgres database.
# Used by .github/workflows/deploy-staging.yml on the staging server for the `routing` and `geocoding`
# schemas; runnable by hand as well.
#
# Usage: apply-dataset.sh <ado-net-connection-string> <schema> <dataset.sql.gz> [functions.sql]
#
# - The dataset is restored only when its SHA-256 differs from the one recorded in <schema>.dataset_meta,
#   so deploys without new data don't touch the tables.
# - Dataset and functions are applied in a single transaction: readers see either the old schema or the
#   new one, never a half-restored one (restoring the dataset drops the functions too).
# - Requires psql and the extensions the dataset needs already created in the database
#   (see deploy/SERVER_SETUP.md).
set -euo pipefail

if [[ $# -lt 3 || $# -gt 4 ]]; then
  echo "Usage: $0 <ado-net-connection-string> <schema> <dataset.sql.gz> [functions.sql]" >&2
  exit 2
fi

CONNECTION_STRING="$1"
SCHEMA="$2"
DATA_FILE="$3"
FUNCTIONS_FILE="${4:-}"

if [[ ! "$SCHEMA" =~ ^[a-z_][a-z0-9_]*$ ]]; then
  echo "Invalid schema name '$SCHEMA'." >&2
  exit 2
fi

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
CURRENT_SHA="$("${PSQL[@]}" -At -c "SELECT sha256 FROM $SCHEMA.dataset_meta" 2>/dev/null || true)"

if [[ "$NEW_SHA" == "$CURRENT_SHA" ]]; then
  if [[ -n "$FUNCTIONS_FILE" ]]; then
    echo "Dataset $SCHEMA unchanged ($NEW_SHA): applying functions only."
    "${PSQL[@]}" --single-transaction -f "$FUNCTIONS_FILE"
  else
    echo "Dataset $SCHEMA unchanged ($NEW_SHA): nothing to do."
  fi
else
  echo "Restoring dataset $SCHEMA ${CURRENT_SHA:-<none>} -> $NEW_SHA."
  {
    gunzip -c "$DATA_FILE"
    cat <<SQL
CREATE TABLE $SCHEMA.dataset_meta (sha256 text NOT NULL, applied_at timestamptz NOT NULL DEFAULT now());
INSERT INTO $SCHEMA.dataset_meta (sha256) VALUES ('$NEW_SHA');
SET search_path = public;
SQL
    if [[ -n "$FUNCTIONS_FILE" ]]; then
      cat "$FUNCTIONS_FILE"
    fi
  } | "${PSQL[@]}" --single-transaction -o /dev/null -f -
fi

echo "Dataset $SCHEMA applied."
