# TrentoAmodo API

ASP.NET Core Web API for the TrentoAmodo project.

## Links

- Deliverables: [D1](https://docs.google.com/document/d/1uFCczYFwUQgwpmSV7Mbmf4OZb5k9oVVl/edit)
- Jira board: [TA](https://t55trentoamodo.atlassian.net/jira/software/projects/TA/boards/35)
- GitHub organization: [TrentoAmodo](https://github.com/TrentoAmodo)

## Running the API

`TrentoAmodo.Api` is the only runnable project (the rest are class libraries), so it's always the entry point:

- From the repo root: `dotnet run --project src/TrentoAmodo.Api`
- From `src/TrentoAmodo.Api/`: `dotnet run`
- HTTP only (port 5121): add `--launch-profile http`

## Local services

Local development dependencies (Postgres, and future services such as cache or search) run via Docker Compose.

1. Copy `.env.example` to `.env` and adjust the values (at minimum, set a real `POSTGRES_PASSWORD`). If port `5432` is already taken on your machine, set `POSTGRES_PORT` to a free one instead (e.g. `5433`).
2. Start the services: `docker compose up -d`
3. Stop them: `docker compose down` (add `-v` to also delete the Postgres data volume)

Postgres runs from the `pgrouting/pgrouting:16-3.4-3.6.1` image (PostgreSQL 16 + PostGIS 3.4 + pgRouting 3.6.1), matching staging. If you used this repo before the switch from `postgres:17-alpine`, the new image uses a new volume (`trento-amodo-postgres16-data`): re-apply migrations and build the routing data (below). The old `trento-amodo-postgres-data` volume can then be removed with `docker volume rm trento-amodo-postgres-data`.

## Routing data

Walking routes are computed by pgRouting over a graph built from the municipal open data in `data/` (street graph, acoustic zoning, street lamps, trees, road incidents).

- `etl/build.sh` loads the sources (through a one-shot GDAL container, the `gdal` service in the `etl` compose profile), builds the `routing` schema in your local database (`etl/sql/*.sql`) and exports it to `db/routing/routing-data.sql.gz`. It only needs Docker, a running `docker compose up -d` and your `.env`. Run it after cloning, and whenever `data/` or `etl/` change.
- `db/routing/functions.sql` holds the routing SQL functions (`routing.plan_route`); `etl/build.sh` applies it locally too. After editing only this file, apply it with `docker compose exec -T postgres sh -c 'psql -U $POSTGRES_USER -d $POSTGRES_DB -f /db/routing/functions.sql'`.
- Commit `db/routing/routing-data.sql.gz` together with the changes that produced it. The build is deterministic, so an unchanged dataset produces a byte-identical file. On deploy, the workflow restores it on staging only if it changed (see `deploy/SERVER_SETUP.md`).

Try it from Swagger (`/swagger`) or with `TrentoAmodo.Api.http`: `POST /routes` with an origin, a destination and optional preferences (`lighting`, `shade`, `quiet`, `safety`, each `Off`/`Low`/`Medium`/`High`) returns the route as a GeoJSON Feature.

## Database (EF Core)

The API connects to Postgres through `TrentoAmodo.Infrastructure` (the persistence adapter), using EF Core with a code-first workflow.

1. Restore the local tool (`dotnet-ef`): `dotnet tool restore`
2. Create `src/TrentoAmodo.Api/appsettings.Development.Local.json` (gitignored, overrides other `appsettings*.json`) with your connection string, matching the values in your `.env`:
   ```json
   {
     "ConnectionStrings": {
       "Default": "Host=localhost;Port=5433;Database=trento_amodo;Username=trento_amodo;Password=<your-password>"
     }
   }
   ```
3. Apply migrations to your local database: `dotnet tool run dotnet-ef database update --project src/TrentoAmodo.Infrastructure --startup-project src/TrentoAmodo.Api`

After changing an entity, add a new migration with:
```
dotnet tool run dotnet-ef migrations add <Name> --project src/TrentoAmodo.Infrastructure --startup-project src/TrentoAmodo.Api --output-dir Persistence/Migrations
```

### Checking DB connectivity

`GET /health` runs a real query against the database and returns `Healthy`/`Unhealthy`. Use it to verify the DB connection both locally and in staging, with the same tool.

See `CLAUDE.md` for project conventions and local development commands.
