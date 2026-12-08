# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project state

ASP.NET Core Web API (controller-based) targeting .NET 10, backed by Postgres (EF Core for the app schema, PostGIS + pgRouting for routing). The first real feature is preference-aware walking route planning (`POST /routes`). No authentication yet. The template's `WeatherForecastController` is still there.

## Commands

The repo root holds `TrentoAmodo.Api.slnx`, the solution file (the new XML-based `.slnx` format, .NET 10's default). Commands can run either from the repo root against the solution, or from `src/TrentoAmodo.Api/` against the project directly.

- Build: `dotnet build` (from repo root, builds the solution) or `dotnet build` (from `src/TrentoAmodo.Api/`)
- Run (default profile, HTTPS + HTTP, ports 7288/5121): `dotnet run --project src/TrentoAmodo.Api` (from repo root) or `dotnet run` (from `src/TrentoAmodo.Api/`)
- Run (HTTP only, port 5121): add `--launch-profile http`
- Restore packages: `dotnet restore`

There are no test projects and no lint/format configs in the repo yet.

## Architecture

Projects (hexagonal): `TrentoAmodo.Domain` (no dependencies) ← `TrentoAmodo.Application` (use cases + outbound ports) ← `TrentoAmodo.Infrastructure` (adapters: EF Core, Npgsql/pgRouting) and `TrentoAmodo.Api` (inbound HTTP adapter, composition root).

Routing:
- `Domain/Routing` — `RouteOptions` (priority + preferences), `CostWeightPolicy` (the business rule mapping options to path-finding penalties), `RouteAlternatives` (which alternative routes to compute), `RouteAssessment` (preference satisfaction and warnings), `Route` (stitches segments, totals, similarity), `ServiceArea` (Trento bounds).
- `Application/Routing` — `PlanRouteHandler` use case (computes the candidates, drops similar routes, compares to the fastest) and the `IPathFinder` port.
- `Infrastructure/Routing/PgRoutingPathFinder` — calls the `routing.plan_route` SQL function (`db/routing/functions.sql`), which applies the weights it receives and never decides them. The graph is directed: the base cost is the slope-aware walking time (Tobler) in the direction of travel.
- The `routing` schema is not managed by EF Core: it's built locally by `etl/build.sh` from `data/`, committed as `db/routing/routing-data.sql.gz`, and restored on staging by `deploy/apply-routing-data.sh` during deploy. Local Postgres must stay version-aligned with staging (PG 16, PostGIS 3.4, pgRouting 3.6.1).

API project:
- `Program.cs` — minimal hosting model entry point. Registers MVC controllers (`AddControllers`) and Swashbuckle (`AddSwaggerGen`/`UseSwagger`/`UseSwaggerUI`), with the Swagger UI exposed in every environment at `/swagger`.
- `Controllers/` — one controller per route group, following standard ASP.NET Core MVC conventions (`[ApiController]`, `[Route("[controller]")]`).
- `appsettings.json` / `appsettings.Development.json` — standard layered configuration; `ConnectionStrings:Default` points at Postgres (override locally in the gitignored `appsettings.Development.Local.json`).
- `Properties/launchSettings.json` — defines two launch profiles, `http` and `https`, used by `dotnet run --launch-profile <name>`.
- `TrentoAmodo.Api.http` — manual HTTP request file (usable with the VS Code/Rider HTTP client) for exercising endpoints during development.

## Conventions

- **Branching**: `main` only ever receives merges from `development` and exists to trigger staging deploy (`.github/workflows/deploy-staging.yml` runs on every push to `main`). Day-to-day work (small fixes, docs, config tweaks) happens as direct commits on `development`; only non-trivial work gets its own `feature/...`/`fix/...` branch off `development`, merged back when done. When ready to deploy, merge `development` into `main`.
- **Conventional Commits** and **Conventional Branch** naming are required for all commits and branches (e.g. `feat:`, `fix:`, `chore:`; branches like `feature/...`, `fix/...`).
- **Jira traceability**: every change to the code must be linked to a Jira issue in project `TA` (https://t55trentoamodo.atlassian.net), either in the branch name (e.g. `feature/TA-18-routing-core`) or in the commit message (e.g. a `Refs: TA-18` footer). If no issue exists for the work, create or ask for one first.
- **English only**: all user-visible text — code, comments, strings, commit messages, branch names, PR descriptions, docs, and Jira (issues, epics, descriptions, comments) — must be in English, with no exceptions.
- **Never push** to a remote unless explicitly asked to in that moment; a prior push approval does not carry over.
- **Design-first**: this project targets a hexagonal architecture (ports and adapters) as much as possible. Keep domain/application logic independent of infrastructure (ASP.NET Core, EF Core, external services), expose ports from the core and implement adapters around them. Never take a shortcut without asking first.
