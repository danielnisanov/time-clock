# CLAUDE.md

Project guidance for Claude Code. Read this before making changes. If a rule here conflicts with a request, stop and ask.

## Project

A Time Clock (attendance) system: employees clock in and out of shifts.

- Backend: ASP.NET Core Web API
- Database: Microsoft SQL Server (EF Core)
- Frontend: React
- Decisions and their reasoning live in `DECISIONS.md`. Plans live in `docs/plans/`. The log of how Claude Code was used lives in `docs/claude-code-log.md`.

Current stage: planning and documentation. No application code exists yet. Do not start implementation unless asked.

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
- Never commit real secrets, signing keys, or production values. The single exception is the clearly marked development-only SA password in `.env.example`, used only by the local SQL Server container, which listens on `127.0.0.1` and holds demo data. It must not be reused anywhere else.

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
- Make small, meaningful commits with clear English messages (imperative mood, for example `Add unique filtered index for active shifts`). History must show the progression of the work; do not squash into one commit.
- Add tests with the code they cover. Priorities: sequence rules, concurrency, DST transitions, time API failure modes.
- Keep it simple. No layers or abstractions without a reason written in `DECISIONS.md`. Avoid speculative features; see the out-of-scope list in `DECISIONS.md`.
- When something is unclear or a decision is missing, list it under "Open items" in `DECISIONS.md` and ask rather than guessing.
- When Claude Code makes a mistake that the developer corrects, add an entry to `docs/claude-code-log.md`.

## Commands

To be filled in when the solution is scaffolded. Keep this section accurate: only list commands that were actually run and work.

- Build backend: _TBD_
- Run backend tests: _TBD_
- Apply database migrations: _TBD_
- Start SQL Server (Docker Compose): _TBD_
- Run frontend: _TBD_
- Run frontend tests: _TBD_

## Planned layout

Indicative only; finalize in the first implementation plan.

```
/DECISIONS.md
/CLAUDE.md
/README.md                (to be written with the first runnable version)
/docs/plans/              work plans
/docs/claude-code-log.md  how Claude Code was used, including corrections
/src/Backend/             ASP.NET Core API
/src/Frontend/            React app
/tests/                   backend tests
```
