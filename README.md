# Time Clock

An attendance system: employees clock in and out of shifts. Every recorded timestamp comes from an external time API for `Europe/Zurich`, never from the browser or server clock.

- Backend: ASP.NET Core Web API (.NET 10), EF Core, SQL Server
- Frontend: React + TypeScript (Vite)
- Design decisions and their reasoning: [`DECISIONS.md`](DECISIONS.md)
- Work plans: [`docs/plans/`](docs/plans/)

**Status:** data model and time provider in place (plan 001 steps 3 and 4). There is no authentication or clock in/out yet.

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

Passwords are stored only as salted hashes. Login is added in a later step.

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
