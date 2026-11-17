# Time Clock

An attendance system: employees clock in and out of shifts. Every recorded timestamp comes from an external time API for `Europe/Zurich`, never from the browser or server clock.

- Backend: ASP.NET Core Web API (.NET 10), EF Core, SQL Server
- Frontend: React + TypeScript (Vite)
- Design decisions and their reasoning: [`DECISIONS.md`](DECISIONS.md)
- Work plans: [`docs/plans/`](docs/plans/)

**Status:** API complete: login and clock in/out (plan 001 step 5). The frontend is still a placeholder.

## Prerequisites

- Docker Desktop (Linux containers) with Docker Compose
- Node.js 22 and npm
- .NET 10 SDK 10.0.404 or later. Only needed to build or run the backend outside Docker.

## Run locally (reviewers)

```
copy .env.example .env          # macOS/Linux: cp .env.example .env
docker compose up -d --build    # SQL Server + API on http://localhost:5080
cd src/Frontend
npm ci
npm run dev                     # http://localhost:5173
```

`.env.example` contains a development-only SA password for the local SQL Server container. Both containers listen on `127.0.0.1` only. Do not reuse that password anywhere else.

The API container runs in the `Development` environment. On startup it applies the database migrations and creates the demo accounts below.

What to expect at this stage:

- `http://localhost:5173` shows a placeholder page.
- `http://localhost:5080/health` returns `Healthy`.
- The Vite dev server forwards `/api/*` to the API.

Stop everything with `docker compose down`. Add `-v` to also delete the database volume.

## Demo accounts

**Demo only.** These accounts are created only in the local `Development` setup and must never exist in any other environment.

| Username | Display name | Password |
|---|---|---|
| `anna.keller` | Anna Keller | `Demo-Anna-2026!` |
| `marco.rossi` | Marco Rossi | `Demo-Marco-2026!` |
| `lea.meier` | Lea Meier | `Demo-Lea-2026!` |

Passwords are stored only as salted hashes.

## Using the API

Every endpoint except `POST /api/auth/login` and `GET /health` requires a bearer token. Errors are `application/problem+json` with a stable `code` (see `DECISIONS.md`, Decision 10). These commands were run in Git Bash against the Docker Compose setup:

```
# Log in (returns accessToken, tokenType, expiresAtUtc, displayName)
curl -s -X POST http://localhost:5080/api/auth/login \
  -H 'Content-Type: application/json' \
  -d '{"username":"anna.keller","password":"Demo-Anna-2026!"}'

# Use the token
TOKEN=<accessToken from the login response>
curl -s http://localhost:5080/api/shifts/current -H "Authorization: Bearer $TOKEN"
curl -s -X POST http://localhost:5080/api/shifts/clock-in -H "Authorization: Bearer $TOKEN"
curl -s -X POST http://localhost:5080/api/shifts/clock-out -H "Authorization: Bearer $TOKEN"
curl -s "http://localhost:5080/api/shifts?page=1&pageSize=20" -H "Authorization: Bearer $TOKEN"
```

Notes:

- Clock in and clock out take no body. The time always comes from the external time API, and the employee always comes from the token.
- Responses contain UTC values and Zurich display values with an explicit offset. `durationSeconds` is `null` while a shift is active.
- In this local setup the token signing key is generated when the API starts, so tokens become invalid after an API restart. Log in again.
- Tokens are valid for 12 hours.

## Tests

```
dotnet test --solution TimeClock.sln
```

The database tests require Docker: they start their own SQL Server container with Testcontainers. The time provider tests use a stubbed HTTP handler and need neither Docker nor the internet.

A live smoke test against the real TimeAPI.io runs only on explicit request:

```
dotnet test --solution TimeClock.sln --filter-class "TimeClock.Api.Tests.Time.TimeApiLiveSmokeTests" --explicit only --output detailed
```

## Applying migrations outside Development

Outside `Development` the API never changes the schema. Apply migrations explicitly:

```
# PowerShell, with the target connection string
$env:ConnectionStrings__TimeClock = "<connection string>"
dotnet tool restore
dotnet ef database update --project src/Backend/TimeClock.Api
```

Demo accounts are not created by this command.

## Run the backend on the host (developers)

Start only the database with `docker compose up -d db`, then:

```
# PowerShell
$env:ConnectionStrings__TimeClock = "Server=127.0.0.1,1433;Database=TimeClock;User Id=sa;Password=<MSSQL_SA_PASSWORD from .env>;TrustServerCertificate=True"
dotnet run --project src/Backend/TimeClock.Api   # http://localhost:5080
```

Use `127.0.0.1`, not `localhost`. On Windows `localhost` resolves to IPv6 first, and the container port is bound to IPv4 only.

The API refuses to start if the connection string is missing or if the `Europe/Zurich` time zone data is not available.

## Troubleshooting

**The Docker engine returns `500 Internal Server Error`, or Docker Desktop does not open.** `docker info` fails with `request returned 500 Internal Server Error`, and the tests fail with `DockerUnavailableException`. This happened twice during development. To recover:

1. Quit Docker Desktop and end any remaining Docker processes (`Docker Desktop.exe`, `com.docker.backend.exe`), for example in Task Manager.
2. Run `wsl --shutdown`.
3. Start Docker Desktop again and wait until `docker info` reports `OSType: linux`.

If it keeps happening, update Docker Desktop and check the memory assigned to WSL.
