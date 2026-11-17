# CLAUDE.md

Project guidance for Claude Code. Read this before making changes. If a rule here conflicts with a request, stop and ask.

## Project

A Time Clock (attendance) system: employees clock in and out of shifts.

- Backend: ASP.NET Core Web API
- Database: Microsoft SQL Server (EF Core)
- Frontend: React
- Decisions and their reasoning live in `DECISIONS.md`. Plans live in `docs/plans/`. The log of how Claude Code was used lives in `docs/claude-code-log.md`.

Current stage: delivered (plan 001 step 8, plan 008): API, React UI, hardening, final README and a clean-clone run-through. Do not start new work unless asked.

## Hard rules

### 1. Time source (the core constraint)

Every Clock In / Clock Out timestamp must come from an external time API for `Europe/Zurich`, called by the backend at request time.

Never use any of these to produce a recorded attendance timestamp:

- .NET: `DateTime.Now`, `DateTime.UtcNow`, `DateTimeOffset.Now`, `DateTimeOffset.UtcNow`, `TimeProvider.System`, `Stopwatch`-based extrapolation, SQL `GETDATE()`, `GETUTCDATE()`, `SYSDATETIME()`, `SYSUTCDATETIME()`, or EF/DB default values that produce the current time.
- JavaScript: `new Date()`, `Date.now()`, or any client-supplied timestamp.

Also:

- No fallback to the local clock when the time API fails. The operation is rejected instead (fail closed).
- No caching of "last known time".
- The frontend never sends a timestamp for recording purposes.
- All time access for recording goes through one abstraction (working name `IAuthoritativeTimeProvider`). Production code uses the HTTP implementation only.

Allowed exceptions, each with an explicit code comment explaining why:

- JWT lifetime validation and issuance (authentication, not attendance).
- Logging and diagnostics timestamps that are never stored as attendance data.
- Tests, using a fake provider.

If you are unsure whether a use of the clock is allowed, ask.

### 2. Identity

- The employee is identified only from the validated JWT. Never accept an employee ID from the request body, query string, or route for attendance actions.
- Passwords are stored only as salted hashes. Never log passwords or tokens.
- Never commit real secrets, signing keys, or production values. There are exactly two exceptions, both for local demo use only:
  1. The clearly marked development-only SA password in `.env.example`, used only by the local SQL Server container, which listens on `127.0.0.1` and holds demo data. It must not be reused anywhere else.
  2. The clearly marked demo account passwords in the Development-only seed (`Data/DevelopmentSeed.cs`) and in the README "Demo accounts" table. The seed runs only in the `Development` environment. These accounts and passwords must never be created, configured, or used in any other environment, and no other credentials may be added to the seed or the README.
- Test-only throwaway values (passwords of temporary employees created inside the test databases, and fake API responses in frontend tests) are not credentials and need no exception, provided they are obviously fake, differ from the demo passwords, and are valid in no environment.

### 3. Data integrity

- One row per shift in `Shifts`. Times are stored in UTC.
- Active shift means `ClockOutUtc IS NULL`. At most one active shift per employee, enforced by a unique filtered index in the database, not only in code.
- Duration math uses UTC. Zurich local time is for display only and is derived from UTC using time zone rules.
- Handle concurrent requests by relying on the database constraint and checking affected row counts, then mapping to a clear `409`.

### 4. Failure policy

- Short timeout, a small number of retries for transient failures only, then reject with `503` and a stable error code. No data change on failure.

### 5. Language

- Everything that is part of the project is in English: code, identifiers, comments, file and folder names, README, DECISIONS, CLAUDE.md, plans, commit messages, UI text, error messages, tests, API docs.
- Conversation with the developer is in Hebrew. Do not put Hebrew into project files.

### 6. Honesty about status

- Never state or document that a feature, test, or mechanism is implemented until it has been implemented and verified (tests run, or manual check performed and described).
- `DECISIONS.md` has a verification table. Update it only with evidence.

## Working agreement

- Plan first. For non-trivial work, write or update a plan in `docs/plans/` before coding, and wait for approval.
- Keep `DECISIONS.md` current. When a decision is made or changed, update the document in the same change.
- At the end of each step, scan `DECISIONS.md` for statements that the code or later decisions contradict, and fix them in the same step.
- Make small, meaningful commits with clear English messages (imperative mood, for example `Add unique filtered index for active shifts`). History must show the progression of the work; do not squash into one commit.
- Add tests with the code they cover. Priorities: sequence rules, concurrency, DST transitions, time API failure modes.
- Keep it simple. No layers or abstractions without a reason written in `DECISIONS.md`. Avoid speculative features; see the out-of-scope list in `DECISIONS.md`.
- When something is unclear or a decision is missing, list it under "Open items" in `DECISIONS.md` and ask rather than guessing.
- When Claude Code makes a mistake that the developer corrects, add an entry to `docs/claude-code-log.md`.

## Commands

Keep this section accurate: only list commands that were actually run and work. Run from the repository root unless stated otherwise. Last verified 2026-11-18.

- Build backend: `dotnet build TimeClock.sln`
- Run backend tests: `dotnet test --solution TimeClock.sln` (the database tests require Docker; check `docker info` first). Single test: add `--filter-method "*.TestName"`. Time tests only, no Docker needed: `--filter-namespace "TimeClock.Api.Tests.Time"`.
- Live smoke test against TimeAPI.io (explicit only, needs internet): `dotnet test --solution TimeClock.sln --filter-class "TimeClock.Api.Tests.Time.TimeApiLiveSmokeTests" --explicit only --output detailed`
- Clock-ban enforcement: any use of a banned clock API fails `dotnet build` with `RS0030` (Decision 9). An allowed exception is a one-line `#pragma warning disable RS0030 // CLAUDE.md rule 1 exception: <jwt-lifetime|logging-diagnostics> - <reason>` plus `#pragma warning restore RS0030`.
- Apply database migrations: automatic at API startup in `Development` (Decision 8). Elsewhere: set `ConnectionStrings__TimeClock`, then `dotnet tool restore` and `dotnet ef database update --project src/Backend/TimeClock.Api`
- Add a migration: set `ConnectionStrings__TimeClock` to any value (no connection is opened), then `dotnet ef migrations add <Name> --project src/Backend/TimeClock.Api --output-dir Data/Migrations`. Review the generated SQL (`dotnet ef migrations script`) for clock functions and defaults.
- Start SQL Server and API (Docker Compose): `docker compose up -d --build` (requires `.env`, copied from `.env.example`). A second copy of the repository in a folder with the same name shares the project and its database; give it its own name with `docker compose -p <name> up -d --build` (and `docker compose -p <name> down -v`).
- Start SQL Server only: `docker compose up -d db`
- Stop: `docker compose down` (add `-v` to delete the database volume)
- Run backend on the host: set `ConnectionStrings__TimeClock` (use `127.0.0.1,1433`, see README), then `dotnet run --project src/Backend/TimeClock.Api`
- Manual verification against Docker Compose (Windows PowerShell 5.1, `curl.exe`): the script in README "Manual verification", run from the repository root. It logs in with a demo account from the README, walks through `200`, `409`, `200`, `401`, and a simulated time API failure (`503`, nothing written) through the `TIME_API_BASE_URL` demo hook, then restores the real time API.
- Dependency audits: `dotnet list TimeClock.sln package --vulnerable --include-transitive`, and `npm audit` (in `src/Frontend`). Report results; do not change versions without approval.
- Install frontend dependencies: `npm ci` (in `src/Frontend`; Node `^22.22.2 || ^24.15.0 || >=26`, see `engines`)
- Run frontend: `npm run dev` (in `src/Frontend`, http://localhost:5173, proxies `/api` to `127.0.0.1:5080`)
- Lint and build frontend: `npm run lint`, `npm run build` (in `src/Frontend`). `npm run lint` also enforces the browser clock ban (Decision 9).
- Run frontend tests: `npm test` (in `src/Frontend`). Single file or test: `npx vitest run src/components/StatusPanel.test.tsx -t "<test name>"`. On Windows, run it from a path with an uppercase drive letter (`C:\…`); with `c:\…` Vitest fails with "Cannot read properties of undefined (reading 'config')" (README Troubleshooting).

## Layout

```
/DECISIONS.md
/CLAUDE.md
/README.md
/global.json                      .NET SDK pin
/TimeClock.sln
/docker-compose.yml               SQL Server + API
/.env.example                     dev-only values; copy to .env
/docs/plans/                      work plans
/docs/spikes/                     spike evidence
/docs/claude-code-log.md          how Claude Code was used, including corrections
/src/Backend/TimeClock.Api/       ASP.NET Core API (single project, see Decision 4)
/src/Frontend/                    React + TypeScript (Vite)
/tests/                           backend tests (from step 3)
```
