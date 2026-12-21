# Plan 002: Solution scaffold

**Date:** 2026-11-16
**Status:** Approved on 2026-11-16. Decisions: A = Controllers, B = one project with folders, `.env.example` holds a marked development-only SA password, the API runs in Docker Compose (Debian-family image or explicit `tzdata`, with a startup check for `Europe/Zurich`). If the API Dockerfile takes more than one hour, it is dropped and the fallback is documented.

**Outcome (2026-11-16):** Step 2 complete; the Dockerfile was kept (well under one hour). Deviations from this plan:

- Commit order: the frontend was committed before Docker Compose, because the Docker engine was unavailable for a while and Compose was committed only after it was verified.
- Added a `/health` endpoint to verify the database connection.
- No Debian-based .NET 10 image exists, so the API image is Ubuntu 24.04 with explicit `tzdata` (Decision 6).
- Host connection strings use `127.0.0.1,1433` instead of `localhost` (IPv6 resolution issue on Windows).
- The development-only JWT key generation from section 6 moves to plan 001 step 5 (authentication).

Verification evidence is in the `DECISIONS.md` verification table.
**Covers:** Plan 001 step 2 (scaffold), and the test project from step 3.
**Related:** `DECISIONS.md`, `docs/plans/001-architecture-and-delivery-plan.md`

## 1. Environment (checked 2026-11-16)

| Tool | Version found |
|---|---|
| .NET SDK | 10.0.404 (8.0.300 also installed) |
| Node / npm | 22.15.1 / 10.9.2 |
| Docker / Compose | 28.0.4 (Linux engine running) / 2.34.0 |
| Git | 2.45.1 |

.NET 10 is chosen over .NET 8 because .NET 8 support ended on 2026-11-10; .NET 10 is the current LTS (supported to November 2028).

## 2. Target layout

```
global.json                  pins the .NET SDK
TimeClock.sln
docker-compose.yml
.env.example                 committed template; .env is gitignored
src/Backend/...              see decision B
src/Frontend/                React + TypeScript + Vite
tests/TimeClock.Api.Tests/   created in step 3 (see section 5)
```

## 3. Decisions pending (developer decides)

### Decision A: Controllers or Minimal APIs

| Option | Pros | Cons |
|---|---|---|
| Controllers (`[ApiController]`) | Familiar to most .NET developers. Automatic model validation and `400` ProblemDetails. Filters and attributes are a mature, well-documented model. Clear one-class-per-resource structure. | More ceremony and files for about five endpoints. Conventions and attributes hide some behavior. Return types are less explicit unless `ActionResult<T>` is used carefully. |
| Minimal APIs (`MapGroup`, `TypedResults`) | Little ceremony; each endpoint is short and explicit. `TypedResults` makes possible responses (`200`, `409`, `503`) visible in the signature and in OpenAPI. .NET 10 includes built-in validation for Minimal APIs. Fits a small API well. | Needs discipline to avoid an oversized `Program.cs` (endpoints go into extension methods per group). Less familiar to some developers. Endpoint filters differ from MVC filters. |

Neither option affects the hard rules in `CLAUDE.md`.

### Decision B: One project or several

| Option | Pros | Cons |
|---|---|---|
| One API project, with folders (`Endpoints` or `Controllers`, `Shifts`, `Time`, `Auth`, `Data`) | Simplest to build, navigate and explain. Matches "keep it simple" in `CLAUDE.md`. No cross-project wiring. | Boundaries are enforced only by convention and review. For example, nothing stops endpoint code from using the `DbContext` directly. |
| Two projects: `TimeClock.Api` (HTTP, auth, DI) and `TimeClock.Core` (shift rules, `IAuthoritativeTimeProvider`, EF Core) | Some compile-time separation: the shift rules cannot depend on HTTP concerns. A natural seam for unit tests. | More wiring and a second project for a small domain. The split still needs a reason in `DECISIONS.md`, and it is easy to end up with shallow pass-through code. |
| Three or more (Api, Domain, Application, Infrastructure) | Strong boundaries, a familiar Clean Architecture shape. | Heavy ceremony for about five endpoints. Most layers would be pass-through. Conflicts with the stated preference for a small, deep core. |

## 4. Scaffold steps (step 2)

1. **SDK pin.** `global.json` with `"version": "10.0.404"` and `"rollForward": "latestFeature"`. Any .NET 10 SDK at or above 10.0.404 works; an older one fails fast with a clear message.
2. **Backend.** Create the solution and the project or projects from decision B, using the template that matches decision A. Remove the template sample (`WeatherForecast`), because it uses `DateTime.Now`, which `CLAUDE.md` forbids. Add the EF Core SQL Server packages and `dotnet-ef` as a local tool (tool manifest). Add an empty `TimeClockDbContext` wired to a connection string. No entities or migrations yet (step 3).
3. **SQL Server.** `docker-compose.yml` with SQL Server 2022 on a pinned image tag (exact tag chosen at implementation time, not `latest`), port 1433, a named volume, and a `sqlcmd` healthcheck. The SA password comes from `.env`.
4. **Frontend.** `npm create vite` with the React + TypeScript template, pinned versions, template demo content removed, and a Vite dev-server proxy that forwards `/api` to the backend (no CORS setup in development).
5. **Verify.** `dotnet build`, `docker compose up` until the database is healthy, the API starts and connects to the database, `npm run build` and `npm run dev`.
6. **Document.** Fill `CLAUDE.md` Commands with only the commands that were run and worked. Start the README with the setup steps (section 6). Record decisions A and B, .NET 10, TypeScript, global.json and the configuration approach in `DECISIONS.md`. Add a log entry.

Planned commits: SDK pin and backend skeleton; Docker Compose for SQL Server; frontend skeleton; commands, README and decisions.

## 5. Test project (moved into step 3)

Created in step 3 together with the first test, not in step 4:

- Project: `tests/TimeClock.Api.Tests` (xUnit).
- First test: the database rejects a second active shift for the same employee (unique filtered index on `Shifts(EmployeeId)` where `ClockOutUtc IS NULL`). The test inserts directly through EF Core to prove the constraint holds in the database, not only in application code.
- It must run against real SQL Server. An in-memory provider or SQLite cannot prove a SQL Server filtered index. Proposed: Testcontainers for SQL Server, which gives each test run its own container. It needs Docker, which running the project already needs. The alternative is to reuse the Compose database, which is simpler but shares state with manual testing.
- Step 3 completes only after the test has been run and fails without the index, then passes with it.

## 6. How someone else runs the project

Goal: no `dotnet user-secrets` steps and no manual connection strings.

Proposed approach:

- **One configuration file to set up:** `.env`, created from `.env.example`. Docker Compose reads it.
- **The API runs in Docker Compose next to SQL Server** (adds a Dockerfile for the API). Compose passes the connection string to the API as an environment variable (`ConnectionStrings__TimeClock`), built from the same `.env` values, so the password exists in one place only.
- **JWT signing key:** in the `Development` environment only, if no key is configured, the API generates a random key at startup and logs a warning. Tokens become invalid on restart, which is acceptable for a demo. In any other environment a missing key stops startup. No key is ever committed.
- **Database schema:** depends on open item 9 (migrations by command or at startup). Applying migrations at startup in `Development` would keep the setup to one command. To be decided in step 3.
- **Time zone data:** the API container must include time zone data for `Europe/Zurich` (see Decision 2). Verified as part of step 2.

Setup steps, if approved:

```
copy .env.example .env        # set MSSQL_SA_PASSWORD
docker compose up -d --build  # SQL Server + API
cd src/Frontend
npm ci
npm run dev
```

Developers can still run the API with `dotnet run` against the Compose database; that path may use `user-secrets`, but it is not needed to run the project.

**Open question for the developer:** should `.env.example` contain a ready-to-use, local-only SA password, so running the project only takes copying the file? That removes a step, but it means committing a password. The container only listens on localhost and holds demo data. `CLAUDE.md` forbids committing secrets, so this needs an explicit decision. The alternative is a placeholder that whoever runs the project replaces.

## 7. Out of this plan

Entities, migrations, the time provider, authentication and endpoints belong to plan 001 steps 3 to 5.
