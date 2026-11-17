# Time Clock

An attendance system: employees log in and clock in and out of shifts. **Every recorded timestamp comes from an external time API for `Europe/Zurich`, called by the backend at the moment of the punch.** The browser clock and the server clock are never used for attendance data. If the time API cannot be reached, the punch is rejected and nothing is recorded.

- Backend: ASP.NET Core Web API (.NET 10), EF Core 10, SQL Server 2022
- Frontend: React 19 + TypeScript (Vite)
- Decisions and their reasoning: [`DECISIONS.md`](DECISIONS.md) · Work plans: [`docs/plans/`](docs/plans/) · How Claude Code was used: [`docs/claude-code-log.md`](docs/claude-code-log.md)

## Status

**Implemented and verified:**
- Login with JWT.
- Clock in and clock out, with the time taken from TimeAPI.io and validated against the Zurich time zone rules.
- One active shift per employee, enforced by the database, including under concurrent requests.
- Failure handling: `503` with nothing written.
- Shift history with paging.
- A React UI with Zurich times (including the DST transitions), light and dark mode, and phone and desktop layouts.

The evidence (automated tests, red-green runs, manual and browser checks) is in the [verification table](DECISIONS.md#verification-status).

**Not included:** see Out of scope, Known limitations and Future improvements in `DECISIONS.md`. For example: no admin functions, no corrections of forgotten clock-outs, no rate limiting, a single time provider, and no deployment setup beyond local Docker Compose.

## Prerequisites

| Tool | Version | Needed for |
|---|---|---|
| Docker Desktop (Linux containers) with Docker Compose v2 | Checked with Docker 29.9.3 and Compose v5.7.0 | SQL Server and the API (`docker compose`), and the backend tests |
| Node.js with npm | `^22.22.2 \|\| ^24.15.0 \|\| >=26` (`src/Frontend/package.json` `engines`). Checked with 22.23.5 | The frontend. Older versions print `EBADENGINE` warnings during `npm ci` |
| .NET SDK | 10.0.404 or a later 10.0 feature band (`global.json`, `rollForward: latestFeature`) | Only for the backend tests or for running the API outside Docker |

## Quick start (from a clean clone)

Run these from the repository root. PowerShell is shown; on macOS or Linux use `cp` instead of `copy`.

```
copy .env.example .env
docker compose up -d --build
cd src/Frontend
npm ci
npm run dev
```

Then open the address that `npm run dev` prints (normally http://localhost:5173; if that port is busy, Vite picks the next one, for example 5174) and log in with a demo account.

- `.env.example` contains a **development-only** SA password for the local SQL Server container. It is the only password in the repository apart from the demo accounts below. Do not reuse it anywhere.
- Both containers listen on `127.0.0.1` only. The API runs in the `Development` environment: on startup it applies the database migrations and creates the demo accounts. There is no separate database setup step.
- `http://localhost:5080/health` returns `Healthy` once the API is ready (the first start takes a while, because SQL Server initializes).
- Stop everything with `docker compose down`. Add `-v` to also delete the database.

### Demo accounts

**Demo only.** These accounts exist only in the local `Development` setup and must never exist in any other environment. Passwords are stored only as salted hashes.

| Username | Display name | Password |
|---|---|---|
| `anna.keller` | Anna Keller | `Demo-Anna-2026!` |
| `marco.rossi` | Marco Rossi | `Demo-Marco-2026!` |
| `lea.meier` | Lea Meier | `Demo-Lea-2026!` |

### What you will see

- Your status as the main element: "You are not clocked in." or "Clocked in since 14:52", with one large button.
- Your shift history, newest first, 10 per page.
- All times are Zurich times as returned by the API, for example `17 Nov 2026 14:52` with the offset `UTC+01:00`, whatever the time zone of your computer. The offset tells the two passes of the autumn fall-back hour apart.
- A punch can take a few seconds, because the API asks the external time service. If the time service fails, the page says that nothing was recorded.
- There is no running timer: the browser never reads its own clock.
- After an API restart you are asked to log in again (the local signing key is regenerated).

## Screenshots

These show a short demo session made through the app itself (real clock-in and clock-out clicks against the real time API), so the shifts are minutes long. Desktop at 1280 px in light mode; phone at 360 px in dark mode.

| Clocked in (desktop, light) | Clocked in (phone, dark) |
|---|---|
| ![Clocked in, desktop, light](docs/images/clocked-in-desktop-light.png) | ![Clocked in, phone, dark](docs/images/clocked-in-phone-dark.png) |

More: [login](docs/images/login-desktop-light.png) · [no shifts yet](docs/images/empty-desktop-light.png) · [waiting for the time service](docs/images/pending-desktop-light.png) · [error from a second tab](docs/images/error-desktop-light.png) · [clocked out](docs/images/clocked-out-desktop-light.png) · phone, dark: [login](docs/images/login-phone-dark.png), [no shifts yet](docs/images/empty-phone-dark.png), [waiting](docs/images/pending-phone-dark.png), [error](docs/images/error-phone-dark.png), [clocked out](docs/images/clocked-out-phone-dark.png)

## Tests, lint and build

Backend: all tests, including the database tests, which start their own SQL Server with Testcontainers. Docker must be running, so check `docker info` first:

```
docker info
dotnet test --solution TimeClock.sln
```

The time provider tests use a stubbed HTTP handler and need neither Docker nor the internet: `dotnet test --solution TimeClock.sln --filter-namespace "TimeClock.Api.Tests.Time"`.

A live smoke test against the real TimeAPI.io runs only on explicit request:

```
dotnet test --solution TimeClock.sln --filter-class "TimeClock.Api.Tests.Time.TimeApiLiveSmokeTests" --explicit only --output detailed
```

Frontend (no Docker needed):

```
cd src/Frontend
npm ci
npm test
npm run lint
npm run build
```

`npm run lint` also enforces the ban on browser clock APIs (`Date`, `performance.now`, `Temporal.Now`, `Intl.DateTimeFormat`) and on HTML injection. `dotnet build` fails on any local clock API in the backend (`RS0030`).

## Manual verification

A copy-paste script for Windows PowerShell (checked with 5.1; PowerShell 7 was not tried), using `curl.exe`. Run it from the repository root while the Compose stack is running. It walks through:
1. Log in.
2. Clock in.
3. A second clock in (`409`).
4. Clock out.
5. A request without a token (`401`).
6. A simulated time API failure (`503`, with the shift count unchanged).

Step 6 uses `TIME_API_BASE_URL`, a **testing and demo hook only** (not a production setting): Compose passes it to the API as the time API base URL. Startup validation still requires an `https` URL.

```powershell
$api = "http://127.0.0.1:5080"

function Get-Token {
    # The JSON body goes through a file to avoid quoting problems with native commands.
    '{"username":"anna.keller","password":"Demo-Anna-2026!"}' | Set-Content -Encoding ascii login.json
    $login = curl.exe -s -X POST "$api/api/auth/login" -H "Content-Type: application/json" --data-binary "@login.json" | ConvertFrom-Json
    Remove-Item login.json
    "Logged in as $($login.displayName)" | Out-Host
    return "Authorization: Bearer $($login.accessToken)"
}

function Wait-Healthy {
    for ($i = 0; $i -lt 60; $i++) {
        if ((curl.exe -s "$api/health") -eq "Healthy") { return }
        Start-Sleep -Seconds 1
    }
    throw "The API did not become healthy."
}

function Get-ShiftCount($auth) {
    (curl.exe -s "$api/api/shifts?page=1&pageSize=1" -H $auth | ConvertFrom-Json).totalCount
}

$auth = Get-Token

"`n1. Clock in (expect 200):"
curl.exe -s -w "`nHTTP %{http_code}`n" -X POST "$api/api/shifts/clock-in" -H $auth

"`n2. Clock in again (expect 409 SHIFT_ALREADY_ACTIVE):"
curl.exe -s -w "`nHTTP %{http_code}`n" -X POST "$api/api/shifts/clock-in" -H $auth

"`n3. Clock out (expect 200):"
curl.exe -s -w "`nHTTP %{http_code}`n" -X POST "$api/api/shifts/clock-out" -H $auth

"`n4. No token (expect 401 UNAUTHENTICATED):"
curl.exe -s -w "`nHTTP %{http_code}`n" "$api/api/shifts/current"

"`n5. Simulated time API failure (expect 503 TIME_SERVICE_UNAVAILABLE, nothing written):"
$env:TIME_API_BASE_URL = "https://timeapi.invalid/"   # testing and demo hook only
docker compose up -d api
Wait-Healthy
$auth = Get-Token                                      # a restart generates a new signing key
"Shifts before: $(Get-ShiftCount $auth)"
curl.exe -s -w "`nHTTP %{http_code}`n" -X POST "$api/api/shifts/clock-in" -H $auth
"Shifts after:  $(Get-ShiftCount $auth)"

"`n6. Back to the real time API:"
Remove-Item Env:TIME_API_BASE_URL
docker compose up -d api
Wait-Healthy
"API restarted with the real time API."
```

Real output from the clean-clone run-through (Windows PowerShell 5.1, a fresh database, 2026-11-18 local time). Docker Compose progress lines and trace ids are shortened. The script creates `login.json` in the current folder for a moment and deletes it.

```
Logged in as Anna Keller

1. Clock in (expect 200):
{"id":1,"clockInUtc":"2026-11-17T22:30:54.179Z","clockOutUtc":null,"clockInZurich":"2026-11-17T23:30:54.179+01:00","clockOutZurich":null,"durationSeconds":null}
HTTP 200

2. Clock in again (expect 409 SHIFT_ALREADY_ACTIVE):
{"type":"https://tools.ietf.org/html/rfc9110#section-15.5.10","title":"Shift already active","status":409,"detail":"You already have an active shift. Clock out first.","traceId":"00-…","code":"SHIFT_ALREADY_ACTIVE"}
HTTP 409

3. Clock out (expect 200):
{"id":1,"clockInUtc":"2026-11-17T22:30:54.179Z","clockOutUtc":"2026-11-17T22:30:54.833Z","clockInZurich":"2026-11-17T23:30:54.179+01:00","clockOutZurich":"2026-11-17T23:30:54.833+01:00","durationSeconds":0}
HTTP 200

4. No token (expect 401 UNAUTHENTICATED):
{"type":"https://tools.ietf.org/html/rfc9110#section-15.5.2","title":"Unauthorized","status":401,"traceId":"00-…","code":"UNAUTHENTICATED"}
HTTP 401

5. Simulated time API failure (expect 503 TIME_SERVICE_UNAVAILABLE, nothing written):
 Container time-clock-api-1 Recreated
 Container time-clock-api-1 Started
Logged in as Anna Keller
Shifts before: 1
{"type":"https://tools.ietf.org/html/rfc9110#section-15.6.4","title":"Time service unavailable","status":503,"detail":"The official time could not be obtained. Nothing was recorded. Please try again.","code":"TIME_SERVICE_UNAVAILABLE","traceId":"00-…"}
HTTP 503
Shifts after:  1

6. Back to the real time API:
 Container time-clock-api-1 Recreated
 Container time-clock-api-1 Started
API restarted with the real time API.
```

## API

Every endpoint except login and `/health` requires `Authorization: Bearer <token>`. The employee always comes from the token; no endpoint accepts an employee id or a time. Errors are `application/problem+json` with a stable `code` ([Decision 10](DECISIONS.md)).

| Method and path | Success | Errors (`status code`) |
|---|---|---|
| `POST /api/auth/login` (body `{"username","password"}`) | `200` `{accessToken, tokenType, expiresAtUtc, displayName}` | `401 INVALID_CREDENTIALS`, `400 VALIDATION_FAILED`, `415 UNSUPPORTED_MEDIA_TYPE` |
| `GET /api/shifts/current` | `200` `{active, shift}` | `401 UNAUTHENTICATED` |
| `POST /api/shifts/clock-in` (no body) | `200` the new shift | `409 SHIFT_ALREADY_ACTIVE`, `503 TIME_SERVICE_UNAVAILABLE`, `503 TIME_NOT_PLAUSIBLE`, `401` |
| `POST /api/shifts/clock-out` (no body) | `200` the closed shift | `409 NO_ACTIVE_SHIFT`, `503 TIME_SERVICE_UNAVAILABLE`, `503 TIME_NOT_PLAUSIBLE`, `401` |
| `GET /api/shifts?page=1&pageSize=10` | `200` `{items, page, pageSize, totalCount}`, newest first | `400 VALIDATION_FAILED` (page 1 to 1,000,000, pageSize 1 to 100), `401` |
| `GET /health` | `200 Healthy` (plain text) | `503 Unhealthy` while the database is unreachable |

Any route also returns `500 INTERNAL_ERROR` (without details) for an unexpected error, `404 NOT_FOUND` or `405 METHOD_NOT_ALLOWED` with a token, and `401` for an unknown route without a token. A shift contains `id`, `clockInUtc`, `clockOutUtc`, `clockInZurich`, `clockOutZurich` (with offset) and `durationSeconds`, which is computed from UTC and is `null` while the shift is active. Tokens are valid for 12 hours.

## Architecture

```
Browser (React)  --/api-->  Vite dev proxy  -->  ASP.NET Core API  -->  SQL Server
                                                      |
                                                      +--> TimeAPI.io (Europe/Zurich), per punch
```

- **Time:** `IAuthoritativeTimeProvider` is the only source of recorded times. It is implemented by an HTTP client for TimeAPI.io with a short timeout, bounded retries for transient failures, and a total budget of 10 s. Responses are validated, including the offset against the Zurich time zone rules. Any failure becomes `503` with nothing written; there is no local clock fallback ([Decision 3](DECISIONS.md)).
- **Data:** one row per shift, in UTC. A unique filtered index allows at most one active shift per employee, and a check constraint keeps clock-out at or after clock-in. Concurrent requests are decided by the database and mapped to `409` ([Decisions 2 and 12](DECISIONS.md)).
- **Identity:** a JWT with an authenticated-by-default policy. Passwords are stored as salted hashes ([Decisions 1 and 11](DECISIONS.md)).
- **Frontend:** no browser clock. Times are shown as text from the API's Zurich values, and errors are handled by `code` ([Decisions 13 and 14](DECISIONS.md)).
- **Enforcement:** the local clock ban is a build error in C# and a lint error in TypeScript ([Decision 9](DECISIONS.md)).

## Project layout

```
.claude/settings.json             shared Claude Code project settings (Decision 16)
docker-compose.yml, .env.example  SQL Server and the API for local use
global.json, TimeClock.sln        .NET SDK pin and solution
src/Backend/TimeClock.Api/        API (Auth, Data, Employees, Errors, Shifts, Time)
src/Frontend/                     React UI (api, auth, components, display)
tests/TimeClock.Api.Tests/        backend tests (xUnit v3, Testcontainers)
docs/plans/                       work plans 001 to 008
docs/spikes/                      time provider spike evidence
docs/images/                      screenshots
docs/claude-code-log.md           how Claude Code was used, with corrections
DECISIONS.md, CLAUDE.md           decisions and evidence; rules for Claude Code
```

## How Claude Code was used

The project was built with Claude Code under the rules in [`CLAUDE.md`](CLAUDE.md):
- A plan for every step, approved before any code was written ([`docs/plans/`](docs/plans/)).
- Small commits.
- Tests with the code, and red-green evidence for every guard of an invariant.
- No status claimed without evidence.

[`docs/claude-code-log.md`](docs/claude-code-log.md) records each step: what Claude Code did, what the developer decided, and **who caught what**. That includes Claude Code's mistakes the developer corrected (for example an incomplete claim about .NET container images, and `EBADENGINE` warnings it missed), and issues Claude Code raised itself.

## Applying migrations outside Development

Outside `Development` the API never changes the schema. Apply migrations explicitly (demo accounts are not created this way):

```
$env:ConnectionStrings__TimeClock = "<connection string>"
dotnet tool restore
dotnet ef database update --project src/Backend/TimeClock.Api
```

## Run the backend on the host (developers)

Start only the database with `docker compose up -d db`, then (PowerShell):

```
$env:ConnectionStrings__TimeClock = "Server=127.0.0.1,1433;Database=TimeClock;User Id=sa;Password=<MSSQL_SA_PASSWORD from .env>;TrustServerCertificate=True"
dotnet run --project src/Backend/TimeClock.Api   # http://localhost:5080
```

The API refuses to start if the connection string is missing, or if the `Europe/Zurich` time zone data is not available.

## Troubleshooting

**Docker on Windows: the engine returns `500 Internal Server Error`, or Docker Desktop does not open.** `docker info` fails and the backend tests fail with `DockerUnavailableException`. This happened twice during development. Quit Docker Desktop and end any remaining Docker processes, run `wsl --shutdown`, start Docker Desktop again, and wait until `docker info` reports `OSType: linux`. If it keeps happening, update Docker Desktop and check the memory assigned to WSL.

**`localhost` versus `127.0.0.1`.** On Windows, `localhost` resolves to IPv6 `::1` first, while the containers are published on IPv4 `127.0.0.1` only. Use `127.0.0.1` in connection strings and scripts. The Vite proxy already uses `127.0.0.1:5080`.

**Port 1433 or 5080 is already in use** (for example by a local SQL Server, or by another copy of this project's Compose stack). `docker compose up` then fails with `Bind for 127.0.0.1:1433 failed: port is already allocated` (seen in the clean-clone run-through, with a second stack running). Stop the other service or stack (`docker compose down` in the other folder), or change the host side of the port in `docker-compose.yml`, for example `127.0.0.1:14330:1433`, and use that port in host connection strings.

**Two copies of the repository share one database.** Docker Compose names the project after the folder (`time-clock`). A second clone in another folder with the same name reuses the same containers and the same database volume, with no port conflict and no warning. This was seen in the clean-clone run-through. Run `docker compose down -v` in the old copy first, or start the new copy with its own name: `docker compose -p time-clock-review up -d --build`.

**Port 5173 is already in use.** Vite then starts on the next free port (for example 5174) and prints it; open that address.

**After an API restart the app asks you to log in again.** In `Development` the API generates a random signing key at every start (no key is committed), so earlier tokens become invalid. This is intended ([Decision 11](DECISIONS.md)).

**`npm test` fails with `TypeError: Cannot read properties of undefined (reading 'config')` and "no tests".** On Windows this happened when the shell's current directory had a lowercase drive letter (`c:\Users\…`, as in some VS Code terminals); Vitest then loads two copies of itself. Change to the folder with an uppercase drive letter (`cd C:\Users\…\src\Frontend`) and run `npm test` again.
