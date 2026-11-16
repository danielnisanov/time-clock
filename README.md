# Time Clock

An attendance system: employees clock in and out of shifts. Every recorded timestamp comes from an external time API for `Europe/Zurich`, never from the browser or server clock.

- Backend: ASP.NET Core Web API (.NET 10), EF Core, SQL Server
- Frontend: React + TypeScript (Vite)
- Design decisions and their reasoning: [`DECISIONS.md`](DECISIONS.md)
- Work plans: [`docs/plans/`](docs/plans/)

**Status:** scaffold only (plan 001 step 2). There is no database schema, authentication or clock in/out yet.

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

What to expect at this stage:

- `http://localhost:5173` shows a placeholder page.
- `http://localhost:5080/health` returns `Unhealthy` (`503`) because the database schema is not created yet. This changes in step 3.
- The Vite dev server forwards `/api/*` to the API.

Stop everything with `docker compose down`. Add `-v` to also delete the database volume.

## Run the backend on the host (developers)

Start only the database with `docker compose up -d db`, then:

```
# PowerShell
$env:ConnectionStrings__TimeClock = "Server=127.0.0.1,1433;Database=TimeClock;User Id=sa;Password=<MSSQL_SA_PASSWORD from .env>;TrustServerCertificate=True"
dotnet run --project src/Backend/TimeClock.Api   # http://localhost:5080
```

Use `127.0.0.1`, not `localhost`. On Windows `localhost` resolves to IPv6 first, and the container port is bound to IPv4 only.

The API refuses to start if the connection string is missing or if the `Europe/Zurich` time zone data is not available.
