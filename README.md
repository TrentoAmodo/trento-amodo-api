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

Tests: `dotnet test` from the repo root (domain unit tests in `tests/TrentoAmodo.Domain.Tests`, use case tests in `tests/TrentoAmodo.Application.Tests`).

## Local services

Local development dependencies (Postgres, and future services such as cache or search) run via Docker Compose.

1. Copy `.env.example` to `.env` and adjust the values (at minimum, set a real `POSTGRES_PASSWORD`). If port `5432` is already taken on your machine, set `POSTGRES_PORT` to a free one instead (e.g. `5433`).
2. Start the services: `docker compose up -d`
3. Stop them: `docker compose down` (add `-v` to also delete the Postgres data volume)

Postgres runs from the `pgrouting/pgrouting:16-3.4-3.6.1` image (PostgreSQL 16 + PostGIS 3.4 + pgRouting 3.6.1), matching staging. If you used this repo before the switch from `postgres:17-alpine`, the new image uses a new volume (`trento-amodo-postgres16-data`): re-apply migrations and build the routing data (below). The old `trento-amodo-postgres-data` volume can then be removed with `docker volume rm trento-amodo-postgres-data`.

## Routing data

Walking routes are computed by pgRouting over a pedestrian graph built from the data in `data/` (described in `data/README.md`): the municipal street graph merged with the OpenStreetMap footways, paths and stairs, enriched with elevation (LiDAR terrain model), street lamps, trees, acoustic zoning, road incidents and accessibility features (kerbs, barriers, surfaces).

The LiDAR terrain model (`data/lidar_2014.tiff`, 3.7 GB) is not versioned: get it from the data maintainers and put it in `data/` if you need to rebuild the dataset. Everyone else can just use the committed `db/routing/routing-data.sql.gz`.

- `etl/build.sh` loads the sources (through a one-shot GDAL container, the `gdal` service in the `etl` compose profile), builds the graph (`etl/sql/10_graph.sql`), samples the terrain model every 5 m along each edge, computes the per-edge attributes (`etl/sql/20_metrics.sql`) and exports the `routing` schema to `db/routing/routing-data.sql.gz`. It needs Docker, a running `docker compose up -d`, your `.env` and the LiDAR file. Run it whenever `data/` or `etl/` change.
- To load the committed dataset into your local database without rebuilding it: `docker compose exec -T postgres sh -c 'gunzip -c /db/routing/routing-data.sql.gz | psql -q -U $POSTGRES_USER -d $POSTGRES_DB && psql -q -U $POSTGRES_USER -d $POSTGRES_DB -f /db/routing/functions.sql'` (requires the postgis and pgrouting extensions, created by `etl/build.sh` or with `CREATE EXTENSION`).
- `db/routing/functions.sql` holds the routing SQL functions (`routing.plan_route`); `etl/build.sh` applies it locally too. After editing only this file, apply it with `docker compose exec -T postgres sh -c 'psql -U $POSTGRES_USER -d $POSTGRES_DB -f /db/routing/functions.sql'`.
- Commit `db/routing/routing-data.sql.gz` together with the changes that produced it. The build is deterministic, so an unchanged dataset produces a byte-identical file. On deploy, the workflow restores it on staging only if it changed (see `deploy/SERVER_SETUP.md`).

Try it from Swagger (`/swagger`) or with `TrentoAmodo.Api.http`. `POST /routes` takes:

- `origin`, `destination`: WGS84 coordinates inside Trento;
- `priority`: `Fastest`, `Balanced` (default) or `Comfort`, i.e. how much longer a walk is acceptable for the preferences;
- `preferences`: any combination of `Brighter` (street lamps), `Quieter` (acoustic zoning, busy roads), `Shadier` (trees), `Safer` (road incidents, busy roads), `Flatter` (less climbing), `StepFree` (no stairs or barriers, gentle slopes, smooth surfaces; applies whatever the priority).

It returns up to 3 distinct routes as a GeoJSON FeatureCollection, the suggested one first (the others: the fastest route, a more comfortable trade-off, or one preference at a time). Each route has its length, slope-aware walking time, ascent/descent, the difference from the fastest route, the share satisfying each preference (with data coverage), warnings (e.g. stairs that couldn't be avoided) and its segments.

## Address search (geocoding)

`GET /addresses/search?q=<text>&limit=<1-20, default 5>` turns what the user typed into ranked address candidates, so the frontend can geocode origin and destination before calling `POST /routes`. It searches the official house numbers and street directory of Trento (`data/civic.gpkg`, `data/streets.gpkg`) and returns, for each candidate, WGS84 coordinates, the match type (`Exact` house number, `NumberOnly` when the suffix differs, `Street` when no number was requested or it doesn't exist), a 0-1 score, a readable label ("Piazza C. Battisti 12, 38122 Trento") and the official attributes (street code and name, house number, postal code, hamlet). Text is Italian only; places that aren't addresses (POIs) are not covered.

Matching is tolerant on form and strict on content: case, accents, punctuation, commas, street-type abbreviations (`P.ZZA`, `VIC.`), initials in official names (`C.` for "Cesare"), number words ("quattro novembre"), house number suffixes (`12a`, `12/a`, `12 A`, `2/1`), hamlets, postal codes and small typos don't hide a match, but every significant word of the query must match the street name, so unrelated streets never show up. Typos are a fallback, used only when nothing matches exactly. The rules live in `src/TrentoAmodo.Domain/Geocoding` and are covered by the domain tests.

`GET /addresses/reverse?lat=<lat>&lon=<lon>&maxDistance=<meters, up to 500, default 100>` is the reverse lookup, e.g. to name the user's current position: it returns the closest house number (same attributes, plus `distanceMeters`), 404 when none is within the radius, 422 outside Trento.

- `etl/build-geocoding.sh` loads the two layers (same GDAL container as the routing ETL, no LiDAR needed), builds the `geocoding` schema (`etl/sql/geocoding/10_addresses.sql`) and exports it to `db/geocoding/geocoding-data.sql.gz`. Run it whenever those layers or the SQL change, and commit the file with the changes that produced it.
- To load the committed dataset into your local database without rebuilding it: `docker compose exec -T postgres sh -c 'gunzip -c /db/geocoding/geocoding-data.sql.gz | psql -q -U $POSTGRES_USER -d $POSTGRES_DB'`.
- The API loads the whole directory in memory on the first search (a few MB); restart it after reloading the dataset. On deploy, the dataset is restored on staging only if it changed (see `deploy/SERVER_SETUP.md`).

## Accounts

Login is optional: every routing and address feature works without an account.

- `POST /auth/register` (`email`, `password` of 8-128 characters): returns `email`, `token` and `expiresAt`, or 409 if the account exists.
- `POST /auth/login` (`email`, `password`): same response, or 401 on wrong credentials.
- `POST /auth/logout`: revokes the token sent as `Authorization: Bearer <token>` (204).
- `POST /auth/forgot-password` (`email`): sends a 6-digit code and always answers 202, so it does not reveal which accounts exist.
- `POST /auth/reset-password` (`email`, `code`, `newPassword`): 204, or 400 if the code is wrong or expired. It revokes all sessions of the user.

Sessions last 30 days. Codes expire after 15 minutes, allow 5 attempts and can be requested again after 1 minute. Each client can send 10 requests per minute to `/auth` (429 beyond that).

Reset e-mails are sent by a background queue through SMTP, configured with `Smtp:Host`, `Smtp:Port` (default 587), `Smtp:User`, `Smtp:Password` and `Smtp:From`. Without `Smtp:Host`, the code is written to the log in Development; elsewhere no e-mail is sent and an error is logged.

## Feedback

`POST /feedback` (`type`: `TechnicalProblem` or `Suggestion`; `description`: 1-1000 characters) saves a report or suggestion (UC-08) and returns 201. It needs no account and stores no user or device data, only the type, the text and the time. Each client can send 5 reports per minute (429 beyond that).

There is no endpoint to read feedback: the team reads it from the database, e.g. `SELECT "CreatedAt", "Type", "Description" FROM "Feedback" ORDER BY "CreatedAt" DESC;`.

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
3. Apply migrations to your local database: `dotnet tool run dotnet-ef database update --project src/TrentoAmodo.Infrastructure --startup-project src/TrentoAmodo.Api --connection "<your-connection-string>"`

After changing an entity, add a new migration with:
```
dotnet tool run dotnet-ef migrations add <Name> --project src/TrentoAmodo.Infrastructure --startup-project src/TrentoAmodo.Api --output-dir Persistence/Migrations
```

### CORS (browser clients)

Native mobile builds of the Flutter app are not subject to CORS; Flutter Web (`flutter run -d chrome`) is, since it runs in a browser on `http://localhost:<random port>`. Any `localhost` origin is allowed in Development and on staging (`Cors:AllowLoopbackOrigins`); other origins must be listed in `Cors:AllowedOrigins` (on staging, as `Cors__AllowedOrigins__0=...` in `/etc/trento-amodo-api/environment`).

### Checking DB connectivity

`GET /health` runs a real query against the database and returns `Healthy`/`Unhealthy`. Use it to verify the DB connection both locally and in staging, with the same tool.

See `CLAUDE.md` for project conventions and local development commands.
