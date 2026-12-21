# DECISIONS

Living document. It records the decisions made for the Time Clock system, the reasoning behind them, the edge cases identified, and what was deliberately left out. It is updated as decisions are made or changed.

**Last updated:** 2026-11-17
**Implementation status:** All steps of plan 001 (0 to 8) are done: decisions, time provider spike, scaffold, data model, time provider, the authentication and shift API, the React UI (with the plan 006b polish), hardening, and the final README with a clean-clone run-through. What is not built is listed under Out of scope, Known limitations and Future improvements. Items move to "Verified" only after they are implemented and checked (tests run or manual verification performed); see Verification status.

## How to read this document

| Label | Meaning |
|---|---|
| **Decided** | A choice that was made, with reasoning. Changing it requires updating this file. |
| **Assumption** | A working assumption used to move forward. It may be revisited. |
| **Open** | Not yet decided. Needs a decision before or during implementation. |
| **Out of scope** | Deliberately excluded from the MVP. |

## Overview

A web-based attendance clock that lets employees clock in and out of a shift.

- Backend: ASP.NET Core
- Database: Microsoft SQL Server
- Frontend: React
- Hard constraint: every Clock In / Clock Out timestamp must come from an external time API for the `Europe/Zurich` time zone. The browser clock and the server's local clock must never be used to produce a recorded timestamp.

Guiding principle: a small, deep, well-justified core is preferred over many shallow features.

---

## Decision 1: Authentication is basic JWT with seeded demo employees

**Status:** Decided

### Decision

- Authentication uses JWT bearer tokens.
- No role-based authorization in the MVP. All authenticated users are employees with identical permissions over their own data.
- Employees are demo users seeded in advance. Passwords are stored only as salted hashes.
- The backend identifies the employee from the JWT (the subject claim). It never trusts an employee ID supplied by the frontend, in the URL, query string, or body.

### Context

The system needs to know who is clocking in. Without authentication, any client could record attendance for any employee, which makes the attendance data meaningless. At the same time, the project deliberately favors depth on the core problem (trustworthy time and shift integrity) over broad feature coverage, so identity should be solid but small.

### Alternatives Considered

| Alternative | Pros | Cons |
|---|---|---|
| Pick an employee from a dropdown, no auth | Fastest to build | Anyone can clock in as anyone. Undermines the trust model that the time-source constraint exists to protect. |
| Full ASP.NET Core Identity with roles | Standard, feature-rich | Large surface area (tables, UI, flows) that does not serve the core of the task. |
| Cookie-based session auth | No token handling in the SPA | Needs CSRF protection. Less natural for a separate React SPA and API. |
| External identity provider (OIDC) | Production-grade | Heavy setup for anyone running it locally; out of proportion for an MVP. |
| **Basic JWT with seeded users (chosen)** | Small, secure enough, stateless, easy to explain | No user management, no roles, limited revocation. |

### Rationale

JWT gives a real identity boundary for little code. The key security property, that the server derives the employee identity from a validated token, is preserved. Roles are omitted because no MVP feature needs them: there is no admin functionality in scope.

### Consequences

- Positive: simple to run and review; the API cannot be used to act on behalf of another employee.
- Credentials in the repository: only the two `CLAUDE.md` rule 2 exceptions (the development SA password in `.env.example`, the demo passwords in the Development seed and the README). Test-only throwaway values, such as the passwords of temporary employees created inside Testcontainers databases (`"Correct-Horse-Battery-9!"` in `LoginTests`) and fake values in frontend tests (`"secret"`, `"token-abc"`), are not credentials: they are obviously fake, differ from the demo passwords, and are valid in no environment (open item 24, rule 2 as amended on 2026-11-18).
- Limitation: no registration, password reset, or user management. Demo credentials are documented in the README.
- Limitation: a stateless JWT cannot be revoked before it expires. There is no employee deactivation in the MVP (open item 4, resolved; see Known limitations).
- Limitation: JWT lifetime validation relies on the server clock. This is an authentication concern, not an attendance timestamp, and is the one permitted use of the local clock (see CLAUDE.md).

### Edge Cases

- Expired or malformed token: respond `401`; the frontend returns to the login screen.
- Valid token for an employee that no longer exists in the database: respond `401`, not `500`.
- Employee ID present in a request body or query string: ignored; the JWT subject is the only source of identity.
- Repeated failed logins: no lockout or rate limiting in the MVP (listed under known limitations).
- Signing key: loaded from configuration (`Jwt:SigningKey`), never committed to the repository. In Development only, a random in-memory key is generated when none is configured (Decision 11).

---

## Decision 2: One row per shift in a `Shifts` table

**Status:** Decided

### Decision

- A `Shifts` table where each row is one shift of one employee.
- `ClockInUtc` and `ClockOutUtc` are stored in UTC. `ClockOutUtc` is `NULL` while the shift is active.
- An employee may have at most one active shift. This is enforced by the database, not only by application code: a unique filtered index on `EmployeeId` where `ClockOutUtc IS NULL`.
- A check constraint ensures `ClockOutUtc >= ClockInUtc` when `ClockOutUtc` is not null.

### Context

The core operations are "start a shift" and "end the current shift". The data model must make invalid states impossible or hard to reach, including under concurrent requests (double click, two tabs, two devices).

### Alternatives Considered

| Alternative | Pros | Cons |
|---|---|---|
| Event table (one row per punch, type In/Out) | Natural audit trail; append-only | Shift duration and "is the employee currently in?" require pairing events. Invalid sequences (two Ins in a row) are harder to prevent in the database. |
| Shift row plus separate audit table | Simple reads and a full history | More schema and code; corrections and audit are out of MVP scope anyway. |
| Store Zurich local time instead of UTC | Matches what users see | Ambiguous during the DST fall-back hour; duration math becomes error-prone. |
| Store `DateTimeOffset` with the Zurich offset | Keeps the offset at time of punch | Two representations of the same instant; adds little because the offset can be derived from the time zone rules. |
| **One row per shift, UTC (chosen)** | Simple invariants, easy queries, DB-enforced integrity | No built-in history of edits (no edits exist in the MVP). |

### Rationale

The most important invariant, "at most one open shift per employee", maps directly onto a filtered unique index. Shift duration is a plain subtraction of two UTC instants, which stays correct across DST transitions. Zurich local time is a display concern, derived from the UTC value using the `Europe/Zurich` time zone rules.

### Consequences

- Positive: the invariant holds even if the application has a bug or two requests race.
- Positive: duration and totals are computed on UTC, so DST never corrupts them.
- Limitation: no audit trail of changes. Acceptable because shifts are write-once for clock-in and write-once for clock-out in the MVP; manual corrections are out of scope.
- Implementation note: converting UTC to Zurich for display uses the time zone database (rules), not the current clock. This is allowed. The time zone database must be available on the host (relevant for Linux containers).

### Edge Cases

- **Double Clock In (race):** both requests try to insert an open shift. One succeeds, the other violates the unique index and the API returns `409 SHIFT_ALREADY_ACTIVE`. The API maps the SQL Server unique-violation error (2601/2627) on `IX_Shifts_EmployeeId_Active` to this response (Decision 12).
- **Clock Out without an open shift:** `409 NO_ACTIVE_SHIFT`, no data change (Decisions 10 and 12).
- **Double Clock Out (race):** the update targets only rows where `ClockOutUtc IS NULL` and checks the affected row count. Only one request wins; the other gets `409 NO_ACTIVE_SHIFT`.
- **Shift crossing midnight:** no special handling. A shift is one row regardless of date. Display uses the Zurich date of `ClockInUtc`.
- **DST spring forward / fall back:** a shift may last one hour more or less than the wall clock difference suggests. Durations are computed from UTC. The ambiguous local hour in autumn is why local time is not stored.
- **Forgotten Clock Out:** the shift stays open and is shown as active with its Zurich clock-in time. There is no running duration (`durationSeconds` is `null`, Decision 12), no auto-close and no correction flow in the MVP (see Out of scope and Open items).
- **Clock Out time earlier than Clock In time** (for example, the time API returns inconsistent values): the conditional update includes `ClockInUtc <= @now`, so nothing is written, the shift stays open, and the API returns `503 TIME_NOT_PLAUSIBLE` (Decision 12). The check constraint is the database backstop.
- **Clock In time earlier than the employee's latest recorded punch:** `503 TIME_NOT_PLAUSIBLE`, nothing written (Decision 12).

---

## Decision 3: Time comes from an external API, with bounded retries and fail-closed behavior

**Status:** Decided (policy and provider).

### Decision

- Every Clock In and Clock Out uses a time value obtained, at request time, from an external time API for `Europe/Zurich`.
- The call is made by the backend, never by the frontend.
- The call has a short timeout and a small, bounded number of retries for transient failures.
- If the time cannot be obtained or the response is invalid, the operation is rejected and no attendance data changes (fail closed).
- The browser clock and the server's local clock are never used as a fallback, a default, or a cache of last-known time.
- The provider is **TimeAPI.io**, endpoint `GET https://timeapi.io/api/v1/time/current/zone?timezone=Europe/Zurich`. There is a single provider in the MVP and no secondary provider (see Future improvements).

### Provider selection (spike, 2026-11-16)

A short spike called candidate providers with `curl` from the developer's machine on 2026-11-16. These are observations from one network on one day, not a reliability measurement. Raw TimeAPI.io responses are kept as evidence in `docs/spikes/001-time-provider-responses.md`.

| Provider and endpoint | Result | Unambiguous instant | Notes |
|---|---|---|---|
| **TimeAPI.io** `/api/v1/time/current/zone?timezone=Europe/Zurich` (chosen) | 12 of 12 requests returned `200`, about 0.26 to 0.52 s | Yes: `date_time` carries an offset (for example `2026-11-16T14:52:05.853685+01:00`), plus `utc_offset_seconds` and `timezone` | No API key. OpenAPI document published at `/swagger/v1/swagger.json`. No documented rate limits or SLA were found. An unknown zone returns `400` with a plain-text body (`Invalid Timezone`), although the OpenAPI document describes a ProblemDetails body. |
| TimeAPI.io legacy `/api/time/current/zone?timeZone=Europe/Zurich` | `200` | **No**: `dateTime` has no offset | Rejected: ambiguous during the autumn fall-back hour. Must not be used. |
| WorldTimeAPI `/api/timezone/Europe/Zurich` | 0 of 12 requests succeeded (connection reset or TLS failure, over HTTP and HTTPS) | Not observed | Rejected: unreachable from the test network. It could not be determined whether the outage is global or network-specific; other users could hit the same problem. |
| Time.now `/developer/api/timezone/Europe/Zurich` | 11 of 11 requests returned `200`, about 0.46 s | Yes: `utc_datetime` in UTC, `unixtime`, and `datetime` with an offset | No API key. Unknown zone returns `404` with a JSON error. Response echoes the caller's IP address. Usage and attribution terms could not be read in full. Best candidate for a future secondary provider. |

Reasons for choosing TimeAPI.io: an unambiguous instant with an explicit offset, the requested zone echoed back, a published schema, no API key, and consistent success during the spike. The main weakness is the absence of documented limits or an SLA, recorded under Known limitations.

### Response validation

A response is accepted only if all of the following hold. Otherwise it is an invalid response: not retried, operation rejected with `503`, nothing written.

1. HTTP status is `2xx`. Error responses are classified by status code only; their body is never parsed, because the provider's error body format does not match its documentation.
2. The body is valid JSON and contains `date_time`, `timezone` and `utc_offset_seconds`.
3. `timezone` equals `Europe/Zurich`.
4. `date_time` parses as a date and time **with an explicit offset**. A value without an offset is rejected.
5. The offset inside `date_time` equals `utc_offset_seconds`.
6. The offset matches the `Europe/Zurich` time zone rules for that instant: convert `date_time` to UTC, look up the Zurich UTC offset for that UTC instant in the time zone database, and require it to equal the offset received. This catches a provider that applies the wrong DST state, including around the spring-forward and fall-back transitions (for 2026: 2026-03-29 01:00 UTC and 2026-10-25 01:00 UTC).

The recorded value is the UTC instant derived from `date_time`. Check 6 uses the time zone rules database, not the current clock, so it is consistent with the time-source constraint.

### Context

The system requires a trustworthy time source independent of the client and of the server's own clock. A client-supplied time is trivially forgeable. A server clock fallback would silently violate the requirement exactly when the external service is unhealthy, which is when the guarantee matters most.

### Alternatives Considered

| Alternative | Pros | Cons |
|---|---|---|
| Frontend fetches the time and sends it to the backend | Fewer backend dependencies | Client can forge any value. Rejected on security grounds. |
| Fall back to server clock when the API fails | High availability | Violates the explicit constraint. Rejected. |
| Queue the punch and resolve the time later | High availability | The recorded time would not be the time of the punch. Rejected for the MVP. |
| Cache the last API time and advance it with a local stopwatch | Fewer calls | Reintroduces the local clock and drift. Rejected. |
| **Backend calls the API per punch, fail closed (chosen)** | Satisfies the constraint strictly; simple to reason about | Punches fail while the API is down. |

### Rationale

The product value of an attendance clock is a trustworthy timestamp. Refusing to record is better than recording a wrong time, and the user can simply retry. Putting the call in the backend keeps the trust boundary on the server.

### Consequences

- Availability of punches is bounded by the availability of the time provider. This trade-off is accepted and documented.
- The recorded time is the time at which the API answered, which can be slightly earlier than the moment the row is committed (network and DB latency). Accepted; the difference is small relative to shift length.
- Time access is behind an abstraction (`IAuthoritativeTimeProvider`) so tests can substitute a deterministic implementation. The abstraction does not wrap the system clock; the production implementation is the HTTP client only.
- The time API call happens before the database transaction starts, so no transaction is held open during network I/O.
- The instant from the provider is truncated to whole milliseconds by **flooring** (rounding down to the start of the millisecond) before it is used or stored, matching the `datetime2(3)` columns (plan 003). Flooring never produces a time later than the one the API returned, and it makes the value returned to the client identical to the stored value, with no implicit rounding by SQL Server or SqlClient.
- Retries and timeouts use `Microsoft.Extensions.Http.Resilience` (Polly v8) with an explicit pipeline: a total timeout, then retries with exponential backoff and jitter, then a timeout per attempt (plan 004). `Retry-After` headers are ignored so the budget stays bounded. `408` is retried as well, as a transient timeout.
- **Duration measurement versus recorded timestamps.** To enforce the timeouts and wait between retries, the resilience library measures *elapsed durations* internally with the system clock (`TimeProvider.System`). It never produces a point in time that is returned, stored or shown, and it is not called from this project's code. This is different from a *recorded timestamp*, which comes only from the time API. `CLAUDE.md` rule 1 governs recorded timestamps, so this needs no exception there.

### Edge Cases

- Timeout, connection failure, HTTP `5xx`, or `429`: treated as transient, retried within the retry budget.
- Other `4xx` responses: treated as non-transient, not retried.
- Malformed JSON, missing fields, unparseable timestamp, a timestamp without an offset, a time zone other than `Europe/Zurich`, or an offset that disagrees with `utc_offset_seconds` or with the Zurich time zone rules for that instant: treated as an invalid response, not retried, operation rejected (see Response validation).
- Retry budget exhausted: API returns `503 TIME_SERVICE_UNAVAILABLE` with a user-friendly message (Decision 10). Nothing is written.
- Response returns local time without an offset: the Zurich fall-back hour is ambiguous. The chosen provider must expose an unambiguous instant (UTC or an offset). This is a selection criterion for the provider.
- Implausible value (earlier than the employee's latest recorded punch, or earlier than the active shift's clock-in on clock-out): rejected with `503 TIME_NOT_PLAUSIBLE`, nothing stored (Decision 12).
- Time API returns a successful response but the database write then fails: nothing is recorded, the user sees an error and may retry with a fresh time.

### Testing approach for the time provider

The HTTP implementation is tested with mocked HTTP responses (a stub `HttpMessageHandler` behind the typed `HttpClient`), so no test calls the real provider. Required scenarios:

- Timeout on every attempt: retries up to the limit, then `503`.
- Timeout, then success within the retry budget: succeeds with the returned instant.
- Transient HTTP errors (`5xx`, `429`): retried; when the budget is exhausted, `503`.
- Non-transient HTTP errors (other `4xx`): not retried, `503`.
- Invalid JSON, missing fields, unparseable `date_time`, `date_time` without an offset, wrong `timezone`: not retried, `503`.
- Offset in `date_time` disagrees with `utc_offset_seconds`: rejected.
- Offset disagrees with Zurich rules, including instants just before and just after the 2026 spring-forward and fall-back transitions: rejected; correct offsets on both sides: accepted.
- Retry exhaustion: the number of attempts equals the configured maximum, and no shift row is written (checked at the service level).

---

## Decision 4: .NET 10, Controllers, and a single API project

**Status:** Decided (2026-11-16, plan 002)

### Decision

- The backend targets .NET 10 (LTS). `global.json` pins SDK `10.0.404` with `rollForward: latestFeature`, so any .NET 10 SDK at or above 10.0.404 builds the project and an older one fails with a clear message.
- The API uses Controllers (`[ApiController]`), not Minimal APIs.
- The backend is a single project, `src/Backend/TimeClock.Api`, organized by feature folders (`Auth`, `Data`, `Employees`, `Errors`, `Shifts`, `Time`). Controllers live in their feature folders (`Auth/AuthController.cs`, `Shifts/ShiftsController.cs`).
- EF Core packages and the local `dotnet-ef` tool are pinned to the 10.0.x line (10.0.15).

### Context

The project needs a supported runtime for the foreseeable future, an API style that other developers can read easily, and a structure that does not add ceremony to a domain with about five endpoints.

### Alternatives Considered

| Alternative | Pros | Cons |
|---|---|---|
| .NET 8 | Already installed | Support ended on 2026-11-10. |
| Minimal APIs | Less ceremony; `TypedResults` make responses explicit | Less familiar to some developers; needs discipline to keep `Program.cs` small. |
| Two projects (Api + Core) | Some compile-time separation between HTTP concerns and shift rules | More wiring for a small domain; risk of pass-through code. |
| Three or more projects (Clean Architecture) | Strong boundaries | Heavy ceremony; most layers would be pass-through. |
| **.NET 10, Controllers, one project (chosen)** | Supported until November 2028; familiar; simplest structure | Boundaries enforced by convention and review only. |

### Rationale

Controllers are the most familiar model for .NET developers and give automatic validation and ProblemDetails responses. A single project matches the "keep it simple" rule: the important invariants are enforced by the database and by one time abstraction, not by project boundaries.

### Consequences

- Positive: one project to build, run and explain.
- Limitation: nothing at compile time prevents, for example, a controller from using the `DbContext` directly. This is handled by review and by the rules in `CLAUDE.md`.
- **Natural next step:** split into `TimeClock.Api` (HTTP, authentication, composition) and `TimeClock.Core` (shift rules, `IAuthoritativeTimeProvider`, data access) when the domain grows or a second host appears (for example a background worker). The folder structure is kept aligned with that split so it stays a mechanical change.
- EF Core 11 is already released but targets .NET 11 only, so packages are pinned to 10.0.x deliberately.

### Edge Cases

- The template's `WeatherForecast` sample was removed because it calls `DateTime.Now`, which `CLAUDE.md` forbids.
- A `GET /health` endpoint (EF Core database check) was added so the database connection can be verified; it is not an attendance endpoint and is one of the two anonymous endpoints under the fallback policy (Decision 11).

---

## Decision 5: React with TypeScript, built with Vite

**Status:** Decided (2026-11-16, plan 002)

### Decision

- The frontend is React with TypeScript, scaffolded with `create-vite` 9.3.4 (`react-ts` template, ESLint). Exact dependency versions are locked in `package-lock.json`.
- In development, the Vite dev server proxies `/api` to the backend on `http://127.0.0.1:5080` (changed from `localhost` in step 6, see Decision 14), so the browser sees one origin and no CORS configuration is needed.
- The template demo content (logos, counter, links) was removed.

### Context and alternatives

| Alternative | Pros | Cons |
|---|---|---|
| JavaScript | No type step | API response shapes and shift states are easy to get wrong without types. |
| Create React App | Familiar | Deprecated. |
| **TypeScript + Vite (chosen)** | Types for API contracts; fast dev server; current standard tooling | One extra build step (`tsc -b`). |

### Consequences

- `npm audit` reports a moderate advisory (minimatch, denial of service via glob patterns) in `typescript-eslint`, which is lint tooling only and not part of the browser bundle. The suggested fix downgrades `typescript-eslint` with breaking changes, so it is not applied. Revisit when `typescript-eslint` releases a fixed version.
- **2026-11-18:** `npm audit` also reports a newer advisory, `picomatch` ReDoS (GHSA-fc5q-39xc-vjpf, high, `picomatch` up to 4.0.7). It reaches `vite`, `vitest`, `tinyglobby`, `fdir` and `@vitejs/plugin-react`. The audit now reports 13 entries (6 moderate, 7 high). No fixed `picomatch` exists (4.0.7 is the latest release); npm only suggests downgrading `vite` or `vitest` by a major version, which is not applied. All affected packages are build and test tooling: the runtime dependencies are only `react`, `react-dom` and `scheduler` (`npm ls --omit=dev`), so nothing affected ships to the browser. Versions unchanged; revisit when a fix is released.

---

## Decision 6: Local run with Docker Compose (SQL Server and API)

**Status:** Decided (2026-11-16, plan 002)

### Decision

- `docker-compose.yml` runs SQL Server 2022 (`mcr.microsoft.com/mssql/server:2022-CU28-ubuntu-22.04`) and the API, built from `src/Backend/TimeClock.Api/Dockerfile`.
- Whoever runs the project creates `.env` from `.env.example`. `.env.example` contains a clearly marked, development-only SA password. Both ports (1433 and 5080) are bound to `127.0.0.1` only.
- Compose builds the API connection string from the same `.env` value, so the password is defined in one place.
- The API image is `mcr.microsoft.com/dotnet/aspnet:10.0.15-noble` (Ubuntu 24.04). `tzdata` is installed explicitly, the build fails if `/usr/share/zoneinfo/Europe/Zurich` is missing, and the application refuses to start if the `Europe/Zurich` rules cannot be loaded.

### Base image: why not Debian

The developer asked for a Debian-based image or an explicit `tzdata` installation. Findings, checked on 2026-11-16:

- **No Debian-based .NET 10 GA image exists.** The MCR tag lists (`https://mcr.microsoft.com/v2/dotnet/aspnet/tags/list`, and the same for `sdk` and `runtime`) contain Debian tags for .NET 10 only for previews 1 to 5 (`10.0.0-preview.N-trixie-slim`). Debian `bookworm` tags stop at .NET 9.
- **The GA Linux options are** Ubuntu 24.04 (`noble`, plus `chiseled` variants), Ubuntu 26.04 (`resolute`, plus `chiseled` variants), Alpine (3.22 to 3.24) and Azure Linux 3.0 (including `distroless`). This matches the official "Full Tag Listing" in `https://github.com/dotnet/dotnet-docker/blob/main/README.aspnet.md`.
- **The `noble` base already includes tzdata:** the official `runtime-deps` Dockerfile (`src/runtime-deps/10.0/noble/amd64/Dockerfile` in the same repository) installs `tzdata` and `tzdata-legacy`. Inside the built image, `dpkg` reports `tzdata 2026e-0ubuntu0.24.04.1`.

Chosen: Ubuntu 24.04 `noble` (Debian family, uses `apt`/`dpkg`), with the explicit `tzdata` installation as approved. The chiseled, distroless and Alpine variants were not evaluated.

### Alternatives Considered

| Alternative | Pros | Cons |
|---|---|---|
| SQL Server only in Compose; API via `dotnet run` | No Dockerfile | Anyone running it must configure a connection string (user secrets or environment variables). |
| **SQL Server and API in Compose (chosen)** | One configuration file, one command; same image shape as a deployment | A Dockerfile to maintain; slower edit-run loop than `dotnet run` (developers can still use `dotnet run`). |
| Placeholder password in `.env.example` | Nothing secret-looking in the repository | One more manual step for everyone who runs it. |
| **Marked dev-only password in `.env.example` (chosen)** | Running it only takes copying the file | A password is committed. Accepted because it is local-only and demo-only; `CLAUDE.md` rule 2 states this single exception. |

### Consequences

- **Time API URL hook (open item 22):** the `api` service sets `TimeApi__BaseUrl: ${TIME_API_BASE_URL:-https://timeapi.io/}`. It exists only to demonstrate and test a time API failure locally (for example `https://timeapi.invalid/` gives `503 TIME_SERVICE_UNAVAILABLE`). It is not a production setting. The default is the real provider, and startup validation still rejects a URL that is not `https`.
- The API connects as `sa`. Acceptable for local development only; a real deployment would use a least-privilege login.
- `GET /health` reports `Unhealthy` (`503`) while the `TimeClock` database is unreachable or does not exist. In the Compose setup the API runs in `Development` and creates the database and schema at startup (Decision 8, which resolved open item 9), so `/health` is `Healthy` once startup completes.
- When running the API on the host with `dotnet run`, the connection string must use `127.0.0.1,1433`, not `localhost,1433`. On Windows `localhost` resolves to IPv6 `::1` first, the container port is bound to IPv4 `127.0.0.1` only, and SqlClient timed out instead of falling back (observed 2026-11-16).
- The development-only JWT signing key behavior described in plan 002 section 6 was implemented in plan 001 step 5 (Decision 11).

---

## Decision 7: Integration tests run against SQL Server in Testcontainers

**Status:** Decided (2026-11-16, for plan 003)

### Decision

- Tests that depend on database behavior (unique filtered index, check constraint, unique-violation mapping, concurrency) run against a real SQL Server started by Testcontainers (`Testcontainers.MsSql`), using the same image tag as `docker-compose.yml`.
- The test database schema is created by applying the real EF Core migrations, not `EnsureCreated`, so the tests prove that the migrations contain the constraints.

### Alternatives Considered

| Alternative | Pros | Cons |
|---|---|---|
| EF Core in-memory provider | Fast, no Docker | Has no indexes or constraints; cannot prove any database invariant. |
| SQLite | Fast; supports partial indexes | Different engine, SQL dialect and error codes; a passing test says little about SQL Server. |
| Reuse the Docker Compose database | No extra container | Shares state with manual testing; tests depend on the developer having started Compose; harder to isolate. |
| **Testcontainers (chosen)** | Real SQL Server; isolated, disposable instance per test run; no manual setup | Needs Docker (already required); container start adds roughly tens of seconds per test run. |

### Consequences

- `dotnet test` requires a running Docker engine.
- Tests are independent of the developer's local Compose data.
- Test framework: xUnit v3 (4.0.3) on Microsoft.Testing.Platform. The .NET 10 SDK no longer runs this combination through VSTest, so `global.json` opts in with `"test": { "runner": "Microsoft.Testing.Platform" }`, and the VSTest packages (`Microsoft.NET.Test.Sdk`, `xunit.runner.visualstudio`) are not used. Filters use the new syntax, for example `--filter-method "*.TestName"`.

---

## Decision 8: Migrations apply automatically only in Development

**Status:** Decided (2026-11-16, for plan 003). Resolves open item 9.

### Decision

- In the `Development` environment, the API applies pending EF Core migrations at startup (`Database.MigrateAsync()`), and seeds the demo employees (see plan 003).
- In every other environment, the API never changes the schema. Migrations are applied by an explicit command (`dotnet ef database update`, or a reviewed idempotent SQL script from `dotnet ef migrations script --idempotent`).
- The Docker Compose setup runs the API in `Development`, so getting started stays one command.

### Alternatives Considered

| Alternative | Pros | Cons |
|---|---|---|
| Always migrate at startup | Simplest; schema always current | In production: the app account needs DDL rights, several instances can race, and schema changes go out without review. |
| Always an explicit command | Same process everywhere; full control | One more manual step for everyone who runs it. |
| `EnsureCreated` | No migrations to maintain | Cannot evolve the schema; bypasses migrations entirely. |
| Migration bundle (`dotnet ef migrations bundle`) | Self-contained executable for deployment pipelines | More tooling than the MVP needs; can be adopted later for non-Development environments. |
| **Automatic in Development only, explicit elsewhere (chosen)** | One-command local setup; production schema changes stay deliberate | Two paths to document; startup in Development fails if the database is unreachable (Compose waits for the database healthcheck). |

### Consequences

- `GET /health` in the Compose setup becomes `Healthy` once migrations have run.
- The demo seed never runs outside `Development`, so demo accounts cannot reach other environments through the application.

---

## Decision 9: Automated enforcement of the local-clock ban

**Status:** Decided (2026-11-16, plan 004)

### Decision

- **Backend (now):** `Microsoft.CodeAnalysis.BannedApiAnalyzers` in the API project. `BannedSymbols.txt` lists `DateTime.Now`, `DateTime.UtcNow`, `DateTime.Today`, `DateTimeOffset.Now`, `DateTimeOffset.UtcNow`, `TimeProvider.System`, `Stopwatch`, and `Environment.TickCount`/`TickCount64`. Rule `RS0030` is an error, so any use fails the build.
- **Frontend (step 6, plan 006, open item 16):** ESLint bans the `Date` global entirely (`no-restricted-globals`), `window.Date`, `globalThis.Date` and `self.Date`, `performance.now`, `Temporal.Now`, and `Intl.DateTimeFormat` (`no-restricted-properties`). Banning only `Date.now()` and `new Date()` without arguments would miss `Date()` called as a function (it returns the current time as a string) and aliases such as `const D = Date`. The frontend needs none of these APIs (Decision 14). Test files may use `Intl.DateTimeFormat` to read the resolved time zone, which reads no clock. Computed property access, for example `globalThis['Da' + 'te']`, is not caught; review covers it.
- **Database:** the existing model test guards against database defaults on time columns (plan 003).
- **Allowed exceptions** (`CLAUDE.md` rule 1) are marked with a scoped suppression on one line plus a mandatory marker: `#pragma warning disable RS0030 // CLAUDE.md rule 1 exception: <category> - <reason>`, followed by `#pragma warning restore RS0030`. The allowed categories are `jwt-lifetime` and `logging-diagnostics`. A guard test fails if a suppression has no valid marker, or if `BannedSymbols.txt` no longer lists a required symbol.
- The test project does not use the analyzer; tests are an allowed exception.

### Alternatives Considered

| Alternative | Pros | Cons |
|---|---|---|
| A. BannedApiAnalyzers only | Compile time, semantic (catches `using static` and aliases), visible in the IDE, no false positives | C# only; not SQL text, not the frontend. |
| B. Test that scans source files | One mechanism for C#, SQL and TypeScript | Text-based: misses aliases and `using static`, false positives in comments, runs only with the tests. |
| **C. A + ESLint + model test (chosen)** | Each layer guarded by its native tool | Three mechanisms to explain; the frontend part was added in step 6. |

---

## Decision 10: Error responses use ProblemDetails with a stable `code`

**Status:** Decided (2026-11-16, plan 004). Resolves the response-shape part of open item 5.

- Every API error is an RFC 9457 ProblemDetails response (`application/problem+json`) with an added `code` property that holds a stable, machine-readable identifier, for example `TIME_SERVICE_UNAVAILABLE`.
- Clients branch on `status` and `code`, never on `title` or `detail` text. No internal details (exception messages, URLs, upstream status codes) are returned.
- Codes are introduced with the endpoints that produce them. Step 4 added `TIME_SERVICE_UNAVAILABLE`; step 5 added the rest of the set below.

### Error code set (plan 005)

| Status | `code` | When |
|---|---|---|
| 400 | `VALIDATION_FAILED` | Invalid login body, invalid paging parameters, malformed JSON |
| 401 | `INVALID_CREDENTIALS` | Login with an unknown user or a wrong password (identical responses) |
| 401 | `UNAUTHENTICATED` | Missing, malformed, expired, tampered or wrongly signed token; token of an employee that no longer exists |
| 404 | `NOT_FOUND` | Unknown route |
| 405 | `METHOD_NOT_ALLOWED` | Wrong HTTP method on a known route |
| 409 | `SHIFT_ALREADY_ACTIVE` | Clock in while a shift is active, including the loser of a concurrent clock-in |
| 409 | `NO_ACTIVE_SHIFT` | Clock out without an active shift, including the loser of a concurrent clock-out |
| 415 | `UNSUPPORTED_MEDIA_TYPE` | Login body that is not JSON |
| 500 | `INTERNAL_ERROR` | Any unhandled exception; generic detail only |
| 503 | `TIME_SERVICE_UNAVAILABLE` | Time API failed after retries, or its response was invalid |
| 503 | `TIME_NOT_PLAUSIBLE` | The authoritative time is earlier than the employee's latest recorded punch (Decision 12) |

`403` is not used, because there are no roles. Because of the fallback policy, an unknown route without a token gives `401`, not `404`; routes cannot be probed anonymously. Framework-generated errors (status code pages, model validation, unhandled exceptions) receive the code for their status from one central customization. `GET /health` is an infrastructure endpoint and keeps the standard health-check text body (`Healthy` or `Unhealthy`).

**Exception (plan 007):** Kestrel rejects a request whose headers exceed its limit (32 KB in total by default), for example a huge `Authorization` header, with `431 Request Header Fields Too Large` **before** the application runs. That response has no body and therefore no `code`. The limit is left at its default. The frontend treats it as an unexpected response.

---

## Decision 11: JWT authentication details

**Status:** Decided (2026-11-17, plan 005). Resolves open items 3, 10, 11 and 14.

### Decision

- **Token:** JWT with HS256, issued with `JsonWebTokenHandler` and validated by `JwtBearer`. Claims: `sub` (employee id), `name`, `jti`, `iat`, `nbf`, `exp`. Issuer `time-clock-api` and audience `time-clock-web` are both validated. Clock skew is 1 minute. Inbound claim mapping is off, and `IncludeErrorDetails` is off, so a `401` does not reveal why the token was rejected.
- **Lifetime:** 12 hours (`Jwt:LifetimeHours`), with no refresh token (open item 3).
- **Signing key:** `Jwt:SigningKey`, base64, at least 32 bytes. Outside Development a missing, invalid or short key stops startup. **In Development only**, if no key is configured, the API generates a random 32-byte key in memory at startup and logs a warning that tokens become invalid after a restart. Nothing is committed, so `CLAUDE.md` rule 2 is unchanged (open item 10).
- **Authenticated by default:** a fallback authorization policy requires an authenticated user for every endpoint without explicit metadata. Only `POST /api/auth/login` and `GET /health` are anonymous. The Development-only OpenAPI document stays behind the default policy (open item 11).
- **Deleted employee:** `OnTokenValidated` checks that the `sub` employee exists (one primary-key lookup per authenticated request). If not, the request gets `401` (open item 14, Decision 1).
- **Login:** `PasswordHasher<Employee>` verifies the password. An unknown user and a wrong password return the same `401 INVALID_CREDENTIALS` body.
- **Timing equalization is approximate, not exact:** for an unknown user the password is checked against a dummy hash created at startup, so both paths pay the PBKDF2 cost. The database lookup and other small differences remain, and timing is not measured by tests.
- **Logging:** the outcome only, plus the employee id on success. Never passwords, tokens or the `Authorization` header, and not the submitted username on failure, because a password typed into the username field would otherwise reach the logs (changed during implementation; plan 005 said "username and outcome").

### Clock use (CLAUDE.md rule 1)

- **Issuance** reads the clock in exactly one line in `Auth/TokenService.cs`, marked `// CLAUDE.md rule 1 exception: jwt-lifetime - …`. This is the documented allowed exception (authentication, not attendance), and the enforcement guard test checks the marker.
- **Validation** of `nbf` and `exp` happens inside the JwtBearer and IdentityModel libraries, which read the system clock internally. It is not in this project's code and produces no recorded timestamp. Like the resilience library's duration measurement (Decision 3), it is noted here for transparency.

### Alternatives Considered

| Alternative | Pros | Cons |
|---|---|---|
| Let `JsonWebTokenHandler` fill in token times itself | No suppression in our code | Hides the clock use inside a library; one visible marked line is easier to audit. |
| Committed Development signing key | Tokens survive restarts | Needs a third rule 2 exception; rejected. |
| Anonymous OpenAPI document in Development | Easier exploration | Rejected by the developer: only login and `/health` are anonymous. |
| No per-request employee check | No extra query | A token of a deleted employee would reach the endpoints (foreign-key errors on clock-in, empty reads elsewhere) instead of a clean `401`. |

---

## Decision 12: Shift endpoints and the plausibility check

**Status:** Decided (2026-11-17, plan 005). Resolves open items 5, 12, 13 and 15.

### Decision

- Identity comes only from `sub`. No endpoint binds a body, and no route or query parameter carries an employee id or a time.
- `GET /api/shifts/current` always returns `200`: `{ "active": false, "shift": null }` or `{ "active": true, "shift": {…} }`.
- `POST /api/shifts/clock-in`: authoritative time first (failure gives `503`, nothing written), then the plausibility check, then the insert. A violation of `IX_Shifts_EmployeeId_Active` gives `409 SHIFT_ALREADY_ACTIVE`. Success returns `200` with the shift (open item 15). There is no pre-check for an active shift before the time call (open item 13).
- `POST /api/shifts/clock-out`: authoritative time first, then a single conditional `UPDATE … SET ClockOutUtc = @now WHERE … ClockOutUtc IS NULL AND ClockInUtc <= @now` with an affected-row check. Zero rows gives `409 NO_ACTIVE_SHIFT` if no shift is active (open item 5: `409`, not `404`), or `503 TIME_NOT_PLAUSIBLE` if one is active but started later than the authoritative time.
- `GET /api/shifts?page=&pageSize=`: own shifts, newest first, `pageSize` 1 to 100.
- Responses contain UTC values and Zurich display values with an explicit offset, derived from UTC with the time zone database. `durationSeconds` is computed from UTC.
- **Active shift:** `clockOutUtc`, `clockOutZurich` and `durationSeconds` are `null`. The UI shows only the Zurich clock-in time, with no running timer and no browser clock (open item 12).
- **Paging bounds:** `page` 1 to 1,000,000 and `pageSize` 1 to 100. The upper bound on `page` keeps the database offset `(page - 1) * pageSize` far from `int` overflow; without it, `page=2147483647` gave `500` (plan 007 red-green).

### Failure cases documented by design and by code reading, not covered by a test (plan 007)

- **Client disconnects during a punch.** The request's cancellation token is passed to the time call and to EF Core. A disconnect during the time call cancels it, and nothing is written. A disconnect during the write cannot leave a partial state: the write is one statement (an `INSERT`, or one conditional `UPDATE`), which commits completely or not at all. The client never sees the answer, and the UI treats a lost response as "outcome unknown" with one status refresh (Decision 14).
- **The database write fails after the time call succeeded.** The exception becomes `500 INTERNAL_ERROR`, and the statement is not committed. The UI treats a `500` on a punch as "outcome unknown" (Decision 14).
- **The employee is deleted between token validation and the write.** The foreign key rejects the insert, giving `500`. There is no function in the application that deletes employees.

### Plausibility check

A punch whose authoritative time is earlier than the employee's latest recorded time (`MAX(COALESCE(ClockOutUtc, ClockInUtc))`) is rejected with `503 TIME_NOT_PLAUSIBLE` and nothing is written (open item 13). Equal times are allowed. **This is not a local-clock use:** it compares the new value from the time API with values recorded earlier from the same API. No local clock is read and nothing is extrapolated. `503` was chosen over `409` because the fault is an inconsistent upstream time source that the client cannot fix.

### Active-shift duration: alternatives considered (open item 12)

| Alternative | Pros | Cons |
|---|---|---|
| Browser ticking clock (now minus clock-in in the browser) | Live timer | Uses the browser clock, which may be wrong and is banned by rule 1 for anything time-related on the client. |
| **Clock-in time only (chosen)** | No clock anywhere; simplest; nothing to explain | No live duration in the UI. |
| On-demand server calculation (an "elapsed time" action) | Authoritative; no client clock | An extra time API call per request, which can fail with `503`; more scope. Kept as a future improvement. |
| Authoritative time on every status call | Always accurate | Every read depends on the time API (latency up to the 10 s budget, `503` on reads, more load on a provider without a documented rate limit). |
| Server time once, then `performance.now()` in the browser | Monotonic, accurate elapsed time without the wall clock | Still a client-side calculation; more complexity and edge cases (sleeping tabs, reloads) than the MVP needs. |

---

## Decision 13: The frontend keeps the session in `sessionStorage`

**Status:** Decided (2026-11-17, plan 006). Resolves open item 2.

### Decision

- The access token and the display name are stored under one `sessionStorage` key. `expiresAtUtc` is neither stored nor compared with anything; expiry is detected only by a `401` from the API.
- Every storage read and write is wrapped in `try/catch`. If storage is unavailable, the session lives in memory only, so the app works until a reload.
- Logout removes the key and the in-memory copy. It is client-side only: the token stays valid on the server until it expires (Decision 1, Known limitations).
- A `401` on any authenticated call clears the session and shows the login screen with a short message. A `401` from login means wrong credentials, not an ended session.
- The token is sent only in the `Authorization` header. It is never logged, never put in a URL and never rendered.

### Alternatives Considered

| Alternative | Pros | Cons |
|---|---|---|
| In memory only | Not readable after a reload; nothing persisted | Every reload logs the user out |
| **`sessionStorage` (chosen)** | Survives a reload; cleared when the tab closes; per tab | Readable by any script on the page; a new tab needs a new login |
| `localStorage` | Survives closing the browser | Readable by any script and persists longest |
| `HttpOnly` cookie | Not readable by script | Needs CSRF protection and backend changes (Decision 1) |

### Consequences

- **Not immune to XSS.** A script injected into the page could read the token. Mitigations: React escapes all rendered text; ESLint bans `dangerouslySetInnerHTML`, assignments to `innerHTML` and `outerHTML`, and `insertAdjacentHTML` (plan 007); `eval` is not used (not enforced by lint); no third-party scripts or CDNs (everything is bundled from `package-lock.json`); API values are rendered only as text. A Content-Security-Policy is not added, because the Vite dev server used for local runs injects inline scripts (Future improvements).

---

## Decision 14: Frontend design

**Status:** Decided (2026-11-17, plan 006). Resolves open items 16 to 19 and the frontend part of open item 8.

### Decision

- **No browser clock, anywhere.** The frontend never creates, reads or sends a time. Punch requests have no body, no query string and no employee id. Enforced by ESLint (Decision 9).
- **Display is string formatting only.** The API's Zurich value (for example `2026-11-17T11:05:13.450+01:00`) is reshaped as text into a date `17 Nov 2026` (month names from a 12-entry lookup table), a time `11:05`, and the offset `UTC+01:00`, which is always shown (smaller and muted) so the fall-back hour stays unambiguous (open item 17). The full value with seconds is kept in a tooltip (`title`). No `Date` or `Intl` object is used, so the browser's time zone is never consulted. A value that does not match the expected pattern is shown unchanged. Durations come only from `durationSeconds`, shown as `8 h 05 min` (minutes floored, never rounded up), or as `42 s` under one minute. **Changed in plan 006b (2026-11-17)** from `2026-11-17 11:05:13 (UTC+01:00)` and `8 h 05 min 03 s`: employees read a date and an hour-and-minute faster than an ISO string, and seconds add noise on the screen. The API still returns full precision. An active shift shows only "Clocked in since …", with no duration and no timer (Decision 12).
- **Punches:** the button is disabled while a request is pending, with a spinner and the message "Contacting the time service. This can take a few seconds.", and an in-flight guard stops a second request from a quick second click. There is no automatic retry and no client-side timeout (open item 18): aborting in the browser would not stop the server.
- **Errors are handled by `status` and `code` only**, never by `title` or `detail`. Messages are defined in plan 006 section 6.2. For clock-in and clock-out the outcome is **unknown** after a network failure, after any `500`, and after a `502`, `503` or `504` without a `code`: the message says the punch may not have been recorded, and the status is refreshed once with a `GET`, never by repeating the punch (open item 19). Only `503 TIME_SERVICE_UNAVAILABLE` and `503 TIME_NOT_PLAUSIBLE` say "Nothing was recorded", because the server guarantees it. For read-only calls a `502`, `503` or `504` without a `code` means "server unreachable".
- **Structure:** plain React state, no routing library, no state management library, no CSS framework. All HTTP goes through one API client module.
- **Vite proxy target `http://127.0.0.1:5080`.** On the developer's machine `localhost` resolves to `::1` first, and `::1:5080` is refused when the Compose API publishes only on `127.0.0.1`. `localhost` worked only because Node 22 falls back to IPv4 (`autoSelectFamily`); with the fallback off the connection was refused (checked 2026-11-17, plan 006 section 8). `127.0.0.1` also works with `dotnet run`, which binds both loopback addresses.
- **Node version (open item 20):** `^22.22.2 || ^24.15.0 || >=26`, declared in `package.json` `engines` and the README. It is the strictest range in the lockfile (`jsdom` 31.0.1 and `w3c-xmlserializer` 6.0.0, test dependencies). `engine-strict` is not set, so older versions install with `EBADENGINE` warnings. Verified versions are in the verification table.
- **The frontend runs with `npm run dev`**, not in Compose (plan 006 section 9: a third container or nginx adds configuration without a real gain).
- **Tests (frontend part of open item 8):** Vitest with jsdom and React Testing Library, `fetch` replaced by a recording stub. Scope: login and session storage (including unavailable storage), `401` handling, every error message, pending state and double click, the exact punch request, Zurich display in other time zones, the active-shift display, formatting and paging.

### Alternatives Considered

| Alternative | Pros | Cons |
|---|---|---|
| `new Date(utc)` with `Intl.DateTimeFormat` and `timeZone: 'Europe/Zurich'` | Flexible formatting | Uses the browser's time zone database, which can differ from the server's; repeats a conversion the server already did; needs `Date` |
| Ban only `Date.now()` and `new Date()` without arguments | Matches the original wording | Misses `Date()` called as a function and aliases |
| A client timeout on punches | The user is never left waiting | The server could still record a punch reported as failed |
| Treat a network failure on a punch as "nothing was recorded" | Simpler message | Wrong when the response is lost after the commit |
| A routing library | URLs per screen | Two views do not need it |
| `@testing-library/user-event`, `@testing-library/jest-dom` | More realistic events, nicer matchers | Two more dependencies; `fireEvent` and plain assertions are enough |
| Frontend in Docker Compose | One command | A third container or nginx configuration; file watching on Windows mounts |

---

## Decision 15: Styling with one global stylesheet and CSS custom properties

**Status:** Decided (2026-11-17, plan 006b).

### Decision

- All styles live in `src/Frontend/src/index.css`.
- A small palette is defined as CSS custom properties (background, surface, text, muted, border, accent, success, danger) and redefined under `prefers-color-scheme: dark`, so dark mode needs no second set of rules.
- System font stack, no external fonts, icons or CDN assets. The few icons are inline SVG.
- Text colors are chosen for WCAG AA contrast (at least 4.5:1).

### Alternatives Considered

| Alternative | Pros | Cons |
|---|---|---|
| **One global stylesheet with custom properties (chosen)** | No dependency, no build step; dark mode by redefining variables; easy to review | Global class names, kept few and descriptive |
| CSS Modules (built into Vite) | Scoped class names | More files and imports for about ten components; little gain at this size |
| Tailwind or another CSS framework | Fast styling | A new dependency and build configuration |
| CSS-in-JS (styled-components, Emotion) | Styles next to components | A runtime dependency |

---

## Decision 16: Shared Claude Code project settings

**Status:** Decided (2026-11-18, plan 008). Resolves open item 21.

- `.claude/settings.json` is committed and contains no secrets.
- **Allowed without prompting:** build, test, lint and `npm ci`; `docker info` and `docker compose ps`, needed for the Docker check before every test run; `git status`, `git diff` and `git log`.
- **Denied:** `git push`, because the developer pushes personally and this makes the rule technical, not only written; and reading `.env`, which holds the local SA password and is never needed.
- **Asked for each time:** `docker compose up`/`down` (it changes local state, and `-v` deletes the database) and `git commit`.
- `.claude/settings.local.json` stays personal and ignored.
- No hooks, agents or custom commands; none is needed for this project.

---

## Working assumptions

| # | Assumption | Notes |
|---|---|---|
| A1 | Roughly a handful of demo employees; no scale requirements | The design does not target high throughput. |
| A2 | The workplace is in Switzerland; Zurich time is the business time | Time zone is fixed in configuration, not per employee. |
| A3 | Initial parameters: 3 second timeout per attempt, up to 3 attempts, short backoff with jitter (base delay 200 ms), and a total budget of 10 seconds for the whole call | Configurable in `appsettings.json`, section `TimeApi`, and validated at startup. In the 2026-11-16 spike TimeAPI.io answered in about 0.26 to 0.52 s, well within a 3 second timeout. The total budget (added in plan 004) bounds the user's wait; the worst case with the defaults is about 9.6 s. |
| A4 | Retries use a standard resilience library for `HttpClient` rather than hand-written loops | Fewer bugs, easier to explain. |
| A5 | SQL Server is run locally through Docker Compose | Documented in the README ("Run locally"). |
| A6 | Password hashing uses the ASP.NET Core password hasher | Salted, iterated hashing without adopting the full Identity framework. |
| A7 | UI language is English only | Per project language rules. |
| A8 | Local development and the Docker Compose setup use HTTP only (port 5080); HTTPS redirection is not enabled | Avoids certificate setup for local runs. A real deployment would terminate TLS at a reverse proxy. Revisit if the deployment target changes. |

## Open items

All open items are resolved (1 to 20 by 2026-11-17, 21 to 24 on 2026-11-18). New questions are added here as they come up.

1. ~~**Time API provider.**~~ Resolved on 2026-11-16: TimeAPI.io v1. See Decision 3.
2. ~~**Frontend token storage.**~~ Resolved on 2026-11-17: `sessionStorage`, with an in-memory fallback. See Decision 13.
3. ~~**Token lifetime.**~~ Resolved on 2026-11-17: 12 hours, no refresh token. See Decision 11.
4. ~~**Employee deactivation.**~~ Resolved on 2026-11-16: no deactivation in the MVP and no `IsActive` column, because there is no admin UI that could set it. See Known limitations and Out of scope.
5. ~~**Error status codes**~~ Resolved on 2026-11-17: clock-out without an active shift returns `409 NO_ACTIVE_SHIFT`. See Decisions 10 and 12.
6. ~~**Sanity checks on API time.**~~ Resolved on 2026-11-17: not implemented. See Future improvements ("Log-only comparison of the API time with the server clock") and Known limitations (a far-future provider time).
7. ~~**Handling of very long open shifts.**~~ Resolved on 2026-11-17: no warning. The UI has no clock, and the server cannot know the elapsed time without a fresh authoritative time. A warning would become possible with the "on-demand elapsed time" future improvement.
8. ~~**Testing scope.**~~ Resolved on 2026-11-17. Backend: sequence rules (`ClockInTests`, `ClockOutTests`), concurrency (`Concurrent_clock_ins_create_exactly_one_shift`, `Concurrent_clock_outs_close_the_shift_exactly_once`), DST (`ShiftReadTests.Zurich_display_and_duration_are_derived_from_utc`, plus the endpoint-level `DstPunchTests` added in step 7), and time API failure modes (`TimeProviderResilienceTests`, `TimeApiResponseParserTests`, `TimeApiIoTimeProviderTests`, the `503` tests in `ClockInTests` and `ClockOutTests`), as listed in the verification table. Frontend: decided in step 6 (Decision 14).
9. ~~**Database setup path.**~~ Resolved on 2026-11-16: automatic in Development only, explicit command elsewhere. See Decision 8.
10. ~~**Development JWT signing key.**~~ Resolved on 2026-11-17: random in-memory key in Development only, with a warning; fail fast elsewhere; `CLAUDE.md` rule 2 unchanged. See Decision 11.
11. ~~**OpenAPI document and the fallback policy.**~~ Resolved on 2026-11-17: it stays behind the default policy; only login and `/health` are anonymous. See Decision 11.
12. ~~**Running duration of an active shift.**~~ Resolved on 2026-11-17: the API returns `null`; the UI shows only the Zurich clock-in time, with no timer and no browser clock. See Decision 12 and Future improvements.
13. ~~**Plausibility check response, and an optional pre-check.**~~ Resolved on 2026-11-17: `503 TIME_NOT_PLAUSIBLE`; no pre-check before the time call. See Decision 12.
14. ~~**Token of a deleted employee.**~~ Resolved on 2026-11-17: existence check in `OnTokenValidated`, `401`. See Decision 11.
15. ~~**Status code of a successful clock-in.**~~ Resolved on 2026-11-17: `200` with the shift. See Decision 12.
16. ~~**Scope of the frontend ESLint clock ban.**~~ Resolved on 2026-11-17: the `Date` global entirely, plus `performance.now`, `Temporal.Now` and `Intl.DateTimeFormat`. See Decision 9.
17. ~~**Display format of Zurich times.**~~ Resolved on 2026-11-17: offset always shown. Format changed in plan 006b from `2026-11-17 11:05:13 (UTC+01:00)` to `17 Nov 2026`, `11:05` and a muted `UTC+01:00`. See Decision 14.
18. ~~**Client-side timeout on punch requests.**~~ Resolved on 2026-11-17: none. See Decision 14.
19. ~~**Outcome of a punch without a clear answer.**~~ Resolved on 2026-11-17: after a network failure, a `500`, or a `502`, `503` or `504` without a `code`, the punch "may not have been recorded" and the status is refreshed once with a `GET`, never repeating the punch. Only the two `503` codes say "Nothing was recorded". For reads, `502`, `503` and `504` without a `code` mean "server unreachable". See Decision 14.
20. ~~**Minimum Node version.**~~ Resolved on 2026-11-17: `^22.22.2 || ^24.15.0 || >=26`, the strictest range in the lockfile (`jsdom` 31.0.1 and `w3c-xmlserializer` 6.0.0, tests only), declared in `package.json` `engines` and the README. The developer updated Node on the development machine from 22.15.1 to 22.23.5. See Decision 14 and the verification table.
21. ~~**The `.claude` folder.**~~ Resolved on 2026-11-18: a shared, secret-free `.claude/settings.json` (allow build, test, lint, `npm ci` and read-only Docker and git commands; deny `git push` and reading `.env`; no hooks, no custom commands). See Decision 16.
22. ~~**Simulating a time API failure in Compose.**~~ Resolved on 2026-11-18: Compose passes `TimeApi__BaseUrl` from an optional `TIME_API_BASE_URL` variable, as a testing and demo hook only. See Decision 6.
23. ~~**Realistic shifts for the screenshots.**~~ Resolved on 2026-11-18: the screenshots show a short demo session made through the app only, and the README says so.
24. ~~**Throwaway passwords in test code.**~~ Resolved on 2026-11-18: not credentials, under conditions now written into `CLAUDE.md` rule 2. See Decision 1.

## Out of scope for the MVP

| Feature | Reason |
|---|---|
| Roles, admin UI, manager approvals | No MVP workflow needs them; avoids a large permission surface. |
| Manual corrections of shifts, audit log | Requires approval flows and audit design; documented as the main next step. |
| Automatic closing of forgotten shifts | Any automatic end time would be invented data. Needs a product decision and a correction flow. |
| Reports, charts, Excel export | Shallow features that do not strengthen the core. |
| Breaks, overtime rules, labor-law calculations | Jurisdiction-specific and not requested. |
| Registration, password reset, MFA, account lockout | Identity management is outside the core problem. |
| Employee deactivation (`IsActive`) | No admin UI could set it; the column would be unused. |
| Offline mode or queued punches | Conflicts with the "time from external API at the moment of punching" constraint. |
| Multiple time zones per employee | The business zone is fixed to Zurich. |
| Geofencing or IP restrictions | Not requested; adds privacy and configuration concerns. |
| Localization of the UI | English only. |

## Future improvements

| Improvement | Notes |
|---|---|
| Secondary external time provider | Use a second external provider (Time.now is the best candidate from the spike) when the primary fails after its retries. This does not violate the time-source constraint because both sources are external. Deferred to keep the MVP simple; it adds a second response format, validation path and tests. |
| On-demand "elapsed time in shift" | An action in the UI that asks the server for the elapsed time of the active shift; the server computes it from a fresh authoritative time. Rejected for now to keep the scope small (Decision 12 lists the alternatives). It would also make a warning for very long open shifts possible (open item 7). |
| Log-only comparison of the API time with the server clock (open item 6) | Not planned. It puts a local clock read next to the most important rule (`CLAUDE.md` rule 1) for little benefit. Its only real use would be to *detect* a provider time far in the future (Known limitations); it could not prevent it without letting the local clock influence the stored value, which rule 1 forbids. |
| Daily totals in the history | Group the history by the Zurich date of the clock-in (Decision 2) with a total per day. Not built in the browser: the history is paged (10 shifts per page), so a day can be split across two pages, and a total computed from one page would be wrong for that day without any sign of it. A correct version needs per-day totals computed by the server, which is a new API feature (plan 006b). |
| Content-Security-Policy for a production build | Limits what an XSS payload can load or run (Decision 13). Not added now because the Vite dev server used for local runs injects inline scripts. |

## Known limitations (so far)

- Punching is unavailable while the external time API is unavailable (by design).
- Single time provider: an outage or breaking change at TimeAPI.io stops all punches. TimeAPI.io publishes no rate limits or SLA that could be found.
- Recorded time reflects the moment the API answered, not the DB commit moment.
- JWTs cannot be revoked before expiry (12-hour lifetime).
- In Development (and therefore in the Docker Compose setup) the signing key is random per API start, so all tokens become invalid when the API restarts and users must log in again.
- Login timing equalization is approximate, not exact (Decision 11).
- No employee deactivation: removing an employee's access requires a database change, and a token that was already issued stays valid until it expires.
- No rate limiting or lockout on login.
- No way to correct a forgotten Clock Out.
- No audit history beyond the shift row itself.
- The frontend keeps the token in `sessionStorage`, which a script injected into the page could read (Decision 13). Logout is client-side only; the token stays valid on the server until it expires.
- No Content-Security-Policy (Future improvements).
- Development tooling has open `npm audit` advisories without an available fix (`minimatch` and `picomatch`; Decision 5). They affect only the dev server, the build and the tests, not the code shipped to the browser.
- Usernames are not trimmed. SQL Server's `=` ignores trailing spaces, so `"anna.keller "` logs in, while a leading space or tab does not (pinned by `LoginTests.Username_with_surrounding_spaces_follows_sql_server_comparison`). Usernames are unique under the same comparison, so this cannot match a different employee.
- **A provider time far in the future is recorded.** If TimeAPI.io returned a wrong future time that still passes validation (Decision 3), the punch would be stored with it. Every later punch of that employee would then be rejected with `503 TIME_NOT_PLAUSIBLE` until real time passes the stored value. Recovery is manual: correct or delete the affected row in the database (`ClockInUtc` or `ClockOutUtc` of that employee's latest shift). There is no correction flow in the MVP. A local clock check could detect but not prevent this (open item 6).

## Verification status

| Item | Status |
|---|---|
| Unique filtered index prevents two open shifts | **Verified 2026-11-16 by automated test**, red then green (outputs below): `Second_active_shift_for_same_employee_is_rejected_by_database` failed against a migration without `IX_Shifts_EmployeeId_Active` and passed with it (SQL Server error 2601). `Active_shifts_for_different_employees_are_allowed` and `New_active_shift_is_allowed_after_previous_one_is_closed` pass (index is per employee and filtered). Concurrent requests: see the clock-in concurrency row (2026-11-17). |
| Check constraint on Clock Out >= Clock In | **Verified 2026-11-16 by automated test** `Clock_out_before_clock_in_is_rejected_by_database` (SQL Server error 547, constraint `CK_Shifts_ClockOutUtc_NotBeforeClockInUtc`). |
| Time columns `datetime2(3)` with no database default | **Verified 2026-11-16**: model test `Time_columns_are_datetime2_3_without_database_default` passes, and fails when `HasDefaultValueSql("GETUTCDATE()")` is added temporarily (mutation check, reverted). The generated SQL script contains no `GETDATE`, `GETUTCDATE`, `SYSDATETIME`, `SYSUTCDATETIME`, `CURRENT_TIMESTAMP` or `DEFAULT`. |
| Migrations applied at startup in Development only | **Verified manually 2026-11-16**: Compose from an empty volume (`docker compose down -v`, `up -d --build`, API environment `Development`) applied `InitialCreate` and `/health` returned `200`. The same image in `Production` against a new database name applied nothing (database not created, `/health` `503`). |
| Explicit migration command outside Development | **Verified manually 2026-11-16**: `dotnet ef database update` (environment unset) against a new database created `Employees`, `Shifts` and the filtered unique index, with 0 employees (no seed). Database dropped afterwards. |
| Demo seed: Development only, hashed, idempotent | **Verified manually 2026-11-16**: three employees created on first start; hashes 84 characters with the ASP.NET Core v3 format marker (`AQAA`); still 3 employees after an API restart; none created by the explicit command or in `Production`. |
| TimeAPI.io v1 response format (fields, offset, zone echo, error on unknown zone) | Checked manually with `curl` on 2026-11-16 against the live API; raw responses in `docs/spikes/001-time-provider-responses.md`. The code's handling of this format is covered by the automated tests in the rows below (2026-11-16): `TimeApiResponseParserTests.Real_captured_response_is_accepted_and_floored` parses a verbatim body from the spike file, other parser tests cover the fields, offset and zone checks, and `TimeApiIoTimeProviderTests.Valid_response_returns_floored_utc_instant_from_the_v1_zone_endpoint` checks the v1 URL and query string. Error responses are classified by status code only: `400`, `401` and `404` give one attempt and a failure (`TimeApiIoTimeProviderTests`, `TimeProviderResilienceTests`). The plain-text `Invalid Timezone` body itself is not replayed in a test. The live format through the production code was confirmed by the explicit smoke test (row "Live call to TimeAPI.io"). |
| Backend-only time retrieval with retries | **Verified 2026-11-16 by automated tests** (`TimeProviderResilienceTests`, stub handler under the real pipeline): timeout on every attempt gives 3 attempts then failure; timeout then success gives 2 attempts; `500`, `502`, `503`, `504`, `408`, `429` give 3 attempts then failure; connection failure is retried; `400`, `401`, `404` and invalid bodies give 1 attempt; a `429` with `Retry-After: 1 h` does not extend the wait; the attempt count follows `MaxAttempts` (1 and 5); the total budget ends the call before all attempts. Three consecutive runs passed. |
| Response validation, including offset against Zurich rules | **Verified 2026-11-16 by automated tests** (`TimeApiResponseParserTests`): accepted and rejected offsets just before and after 2026-03-29 01:00 UTC and 2026-10-25 01:00 UTC (rejections come from check 6, because `utc_offset_seconds` matches the stated offset); both passes of the ambiguous hour `02:30` accepted as different instants; floor (`.853685` gives `.853`, `.999999` gives `.999`); no fraction digits and 7 fraction digits accepted; missing, null and mistyped fields, malformed JSON, non-object JSON, no offset, unparseable values, other zone (including `Europe/Berlin` with the same offset) and offset mismatches rejected. |
| Mocked HTTP tests for timeout, HTTP errors, invalid JSON, retry exhaustion | **Verified 2026-11-16**: see the two rows above. The stub is the primary handler and the test base URL is `https://timeapi.invalid/`; the time tests need no Docker. |
| Live call to TimeAPI.io through the production registration | **Verified 2026-11-16** by the explicit smoke test (`dotnet test --solution TimeClock.sln --filter-class "TimeClock.Api.Tests.Time.TimeApiLiveSmokeTests" --explicit only --output detailed`): passed in 591 ms and returned `2026-11-16T17:26:16.064Z` (UTC, floored). A `curl` to the same endpoint a moment later showed the HTTP header `Date: Mon, 16 Nov 2026 17:26:17 GMT`. Not part of the normal test run. |
| Fail-closed behavior on API failure | **Verified 2026-11-17 by automated tests.** Every failure raises `TimeServiceUnavailableException` (no fallback value), mapped to `503` ProblemDetails with `TIME_SERVICE_UNAVAILABLE` and no internal details (`TimeServiceUnavailableExceptionHandlerTests`, 2026-11-16). Through the endpoints: `ClockInTests.Time_service_failure_is_503_and_writes_nothing` (no row written; red then green, outputs below: red when a row is written before the time call) and `ClockOutTests.Time_service_failure_is_503_and_leaves_the_shift_open` (shift still open, unchanged). |
| Local-clock ban enforced at build time (Decision 9) | **Verified 2026-11-16 by mutation**: adding `var mutationCheck = DateTime.UtcNow;` to `TimeApiIoTimeProvider.cs` failed the build with `error RS0030: The symbol 'DateTime.UtcNow' is banned in this project`; reverted, the build succeeded and `git diff` was empty. An unmarked `#pragma warning disable RS0030` let the build pass but failed the guard test `Every_suppression_is_a_marked_allowed_exception`; a correctly marked suppression (`jwt-lifetime`) passed it. Both reverted. |
| Time API settings validated at startup | **Verified manually 2026-11-16**: the API image with `TimeApi__MaxAttempts=0` and an `http://` base URL stopped at startup with `OptionsValidationException` listing both errors. |
| JWT authentication and identity from claims | **Verified 2026-11-17 by automated tests** (`AuthenticationTests`): no token, expired, tampered payload, wrong key, unsigned (`alg: none`), wrong issuer, wrong audience and garbage tokens all give `401 UNAUTHENTICATED` without error details in `WWW-Authenticate`; a hand-made token with valid claims is accepted (control); a token of a deleted employee gives `401`. Identity: employee ids and timestamps in the body or query string are ignored, and one employee can neither see nor close another employee's shift (`ShiftReadTests`, `ClockInTests`, `ClockOutTests`). |
| Authenticated by default (fallback policy) | **Verified 2026-11-17**, red then green (outputs below): a test-only endpoint without any attribute returned `200` without a token when the fallback policy was removed, and `401` with it. `Only_allowlisted_endpoints_are_anonymous` checks that exactly `/api/auth/login` and `/health` are anonymous. Manually in Compose: `/openapi/v1.json` gives `401` without a token and `200` with one. |
| Login without user enumeration | **Verified 2026-11-17 by automated tests** (`LoginTests`): wrong password and unknown user give identical `401 INVALID_CREDENTIALS` bodies (apart from `traceId`); case-insensitive username; invalid bodies `400`, non-JSON `415`. Timing equalization is approximate and **not** measured. |
| No passwords or tokens in logs | **Verified 2026-11-17**: `Passwords_and_tokens_never_reach_the_logs` captures all log output during a login, an authenticated request, a tampered-token request, and a login with the password typed into the username field. Manually: the Compose API log contained neither the demo password nor the token after the end-to-end check. |
| Signing key handling | **Verified 2026-11-17 by automated tests** (`SigningKeyTests`): outside Development, a missing, 16-byte or non-base64 key stops startup with `OptionsValidationException`; Development without a key starts, logs the random-key warning, and its tokens work. |
| Clock-in concurrency | **Verified 2026-11-17**, red then green (outputs below): 10 concurrent clock-ins released together by the fake time source give exactly one `200`, nine `409 SHIFT_ALREADY_ACTIVE`, and one row. Without the 2601/2627 mapping the losers got `500`. |
| Clock-out concurrency (single conditional update) | **Verified 2026-11-17**, red then green (outputs below): 10 concurrent clock-outs give exactly one `200` and nine `409 NO_ACTIVE_SHIFT`, with the history row untouched. Without `ClockOutUtc IS NULL` in the update, all 10 succeeded. |
| Plausibility check | **Verified 2026-11-17**, red then green for clock-in (outputs below): a clock-in 1 ms before the latest clock-out gives `503 TIME_NOT_PLAUSIBLE` with nothing written; without the check it was recorded (`200`). Clock-out before the clock-in gives `503 TIME_NOT_PLAUSIBLE` with the shift still open. Equal times are allowed (both directions). |
| Sequence rules through the API | **Verified 2026-11-17 by automated tests**: clock in then out (duration correct, row closed, `current` inactive); second clock-in `409 SHIFT_ALREADY_ACTIVE`; clock-out without an active shift `409 NO_ACTIVE_SHIFT`; a new shift after a closed one is allowed. |
| DST-correct duration calculation | **Verified 2026-11-17 by automated tests** (`ShiftReadTests.Zurich_display_and_duration_are_derived_from_utc`): fall back (`02:30+02:00` to `02:30+01:00`, 3600 s), spring forward (`01:30+01:00` to `03:30+02:00`, 3600 s), and midnight crossings in winter and summer. |
| Error responses | **Verified 2026-11-17 by automated tests** (`ErrorResponseTests`, `LoginTests`): `500 INTERNAL_ERROR` without exception details, `404 NOT_FOUND`, `405 METHOD_NOT_ALLOWED`, `400 VALIDATION_FAILED`, `415 UNSUPPORTED_MEDIA_TYPE`; an unknown route without a token gives `401`. |
| End-to-end in Docker Compose with the real time API | **Verified manually 2026-11-17** with `curl` (demo account `anna.keller`): wrong password `401 INVALID_CREDENTIALS`; login `200`; `current` empty; clock-in `200` at `2026-11-17T10:05:13.450Z` (`11:05:13.450+01:00`); second clock-in `409`; clock-out `200` (duration 1 s); second clock-out `409`; history returned the shift. |
| Automated tests | **2026-11-17, after step 7:** 151 passed, 1 explicit smoke test not run by default (`dotnet test --solution TimeClock.sln`, 152 total, 17 s). After step 5 it was 134 passed of 135. They cover database constraints, the time provider, error responses, authentication, login, and all shift endpoints, including concurrency. |
| Backend builds (`dotnet build`, 0 warnings) | Verified manually 2026-11-16 |
| API fails at startup without a connection string | Verified manually 2026-11-16 (`dotnet run`, unhandled `InvalidOperationException` with a clear message) |
| API container fails at startup without `Europe/Zurich` data | Verified manually 2026-11-16: image run with an empty `tmpfs` over `/usr/share/zoneinfo` exited after about 2 s with "Time zone 'Europe/Zurich' is not available on this host" (exit code 139). The same image without the override started normally. |
| `tzdata` present in the API image | Verified manually 2026-11-16 (`dpkg -s tzdata`: 2026e-0ubuntu0.24.04.1; zone file present) |
| Docker Compose: SQL Server healthy, API reaches it | Verified manually 2026-11-16: `docker compose up -d --build`, db `healthy`; `/health` returned `503` without the database, `200` after a temporary `CREATE DATABASE TimeClock`, `503` again after dropping it. Same check passed with `dotnet run` on the host using `127.0.0.1,1433`. |
| Frontend installs, lints, builds and serves | Verified manually 2026-11-16 (`npm ci`, `npm run lint`, `npm run build`, `npm run dev` serving the page titled "Time Clock") |
| Vite proxy forwards `/api` to the API | Verified manually 2026-11-16: `/api/x` through port 5173 returned `404` with `Server: Kestrel`; with the API stopped it returned `502` |
| Vite proxy target `127.0.0.1` (Decision 14) | **Verified 2026-11-17.** Before the change, Node checks on the developer's machine: `localhost` resolves to `[::1, 127.0.0.1]`; `::1:5080` gives `ECONNREFUSED`; `localhost:5080` connects only with `autoSelectFamily` on (to `127.0.0.1`) and is refused with it off. After the change: `POST http://localhost:5173/api/auth/login` (unknown user) through the dev server returned `401` with `server: Kestrel` and `code` `INVALID_CREDENTIALS`. The browser check below went through the same proxy. |
| Frontend clock ban (ESLint, Decision 9) | **Verified 2026-11-17**, red then green (outputs below): seven clock uses added to `App.tsx` gave seven `no-restricted-globals` / `no-restricted-properties` errors; reverted (`git diff` empty), `npm run lint` passed. |
| Frontend automated tests (step 6) | **2026-11-17:** `npm test` in `src/Frontend`: 7 files, 120 tests passed (Vitest 5.1.0, jsdom). They cover formatting, the API client, the token store, the message mapping, login and logout, the status screen and punches, and the history. `npm run lint` and `npm run build` passed. `npm ci` passed. These step 6 runs, and the browser check, used Node 22.15.1 (see the Node row). |
| Node version (`^22.22.2 \|\| ^24.15.0 \|\| >=26`) | **Node 22.23.5, 2026-11-17:** verified by the developer after updating Node with winget (`OpenJS.NodeJS.22`): `npm ci` without `EBADENGINE`, `npm test` 120 of 120, `npm audit` unchanged (7 moderate, `minimatch`). Repeated by Claude Code on 22.23.5 (npm 10.9.9) with `engines` declared: `npm ci` 0 `EBADENGINE` warnings, `npm run lint` and `npm run build` passed, `npm test` 120 of 120, `npm audit` 7 moderate (same advisory). **Node 22.15.1, earlier (step 6):** below the declared minimum; `npm ci` printed 15 `EBADENGINE` warnings; lint, build and 120 of 120 tests passed. |
| DST transitions through the endpoints | **Verified 2026-11-17** by `DstPunchTests`, red then green (outputs below): in the repeated fall-back hour, a clock-in at `02:05+01:00` after a clock-out at `02:10+02:00` is accepted (UTC is later); a clock-out at `02:15+01:00` after a clock-in at `02:40+02:00` is accepted with 2100 s; across the spring-forward gap, `01:59:59+01:00` to `03:00:00+02:00` is 1 s. A shift crossing midnight and the fall-back transition (`22:00+02:00` to `07:00+01:00`) is 36000 s (`ShiftReadTests`). |
| Paging bounds | **Verified 2026-11-17**, red then green (outputs below): `page=1000000&pageSize=100` gives an empty page; `page=1000001` and `page=2147483647&pageSize=100` give `400 VALIDATION_FAILED`. |
| Malformed or oversized `Authorization` header | **Verified 2026-11-17:** `Malformed_or_oversized_authorization_header_is_rejected_with_401` (a `Basic` scheme, `Bearer` with no or an empty value, `Bearer a.b.c`, a 20,000-character value, a 20 KB three-part value) gives `401 UNAUTHENTICATED`. Manually against the Compose API with `curl` 8.7.1: a 40,023-byte header line gave `431` with no body and no content type (Decision 10 exception); a 20 KB bearer value gave `401` with `code` `UNAUTHENTICATED`. |
| Frontend HTML injection ban (Decision 13) | **Verified 2026-11-17**, red then green (outputs below), on Node 22.23.5. |
| Dependency audits | **2026-11-17 (step 7):** `dotnet list TimeClock.sln package --vulnerable --include-transitive`: no vulnerable packages in `TimeClock.Api` or `TimeClock.Api.Tests`. `npm audit`: 7 moderate entries, all the `minimatch` advisory through `typescript-eslint` (unchanged). No versions changed. |
| Punch requests carry no body, time or employee id | **Verified 2026-11-17** by automated test, red then green (outputs below): the recorded clock-in and clock-out requests are `POST` to the exact URL with no body, no `Content-Type`, and `Authorization` as the only header. In the browser check, Chrome's network log showed both punches with `hasPostData: false` and `Authorization` as the only non-browser header. |
| Zurich display independent of the browser's time zone | **Verified again 2026-11-17 for the plan 006b format**, red then green (outputs below, Node 22.23.5): with `TZ` set to `Asia/Jerusalem`, `America/New_York` and `UTC` (each first checked with `Intl.DateTimeFormat().resolvedOptions().timeZone`), `2026-11-17T11:05:13.450+01:00` gives date `17 Nov 2026`, time `11:05` and offset `UTC+01:00`, and both fall-back `02:30` values keep their offsets (`format.test.ts`, and `StatusPanel.test.tsx` for the status card in `Asia/Jerusalem` and `America/New_York`). The step 6 evidence (format `2026-11-17 11:05:13 (UTC+01:00)`, Node 22.15.1) is kept below for the record. |
| Session handling (storage, logout, `401`) | **Verified 2026-11-17** by automated tests (red-green for logout and for `401`, outputs below): login stores the session in `sessionStorage`; logout removes it; a stored session survives a reload; storage that throws on every access still allows login and logout; a `401` from status, history or a punch clears the session and shows the login screen with "Your session has ended. Please log in again."; a `401` from login is "Incorrect username or password." In the browser check, a `401` after an API restart did the same. |
| No double punch | **Verified 2026-11-17** (step 6 texts; the pending text changed in plan 006b and the test was updated) by automated tests, red then green (outputs below): two clicks inside one React batch send one request; while a punch is pending the punch button and Log out are disabled and "Contacting the time service…" is shown. |
| Frontend error messages | **Verified 2026-11-17** by automated tests: every row of plan 006 section 6.2 by `status` and `code`, including open item 19: for clock-in and clock-out, `500` (with and without a code), `502`, `503` and `504` without a code, and no response, each show "may not have been recorded", send exactly one status `GET` and no second punch; the two `503` codes say "Nothing was recorded" and do not refresh; for status and history, `502`, `503` and `504` without a code show "Cannot reach the server". |
| npm audit after the new test packages | **Checked 2026-11-17:** 7 moderate entries before and after (`vitest`, `jsdom`, `@testing-library/react`, `@testing-library/dom`): all the existing `minimatch` advisory through `typescript-eslint` (Decision 5). Nothing new. |
| Frontend automated tests after the UI polish (plan 006b) | **2026-11-17, Node 22.23.5:** `npm test` 7 files, 149 tests passed; `npm run lint` and `npm run build` passed. Tests changed only where text or markup changed (format outputs, the status card text, the pending text, history cells), and new tests cover the month table, durations, the confirmations, the empty state, the offset in every history row, the tooltip, the password toggle, autofocus and the autocomplete attributes. One earlier full run during the work showed `1 failed | 143 passed` and the failing test name was not captured; 11 further full runs passed (see `docs/claude-code-log.md`). Investigated and fixed afterwards: see the next row. |
| Repeated runs (flaky-test investigation) | **2026-11-17, Node 22.23.5.** All outputs were saved outside the repository.<br>**Frontend before the fix:** 30 runs of `npx vitest run`; 7 failed, each with one test. 6 times `App.test.tsx` "logs out: removes the session …": after Log out the login screen showed "Your session has ended. Please log in again." Once `HistoryList.test.tsx` "reloads after a clock-in": `expected [ '/api/shifts?page=1&pageSize=10' ] to have a length of 2 but got 1`.<br>**Causes:** (1) an app bug: if Log out happened before the status and history effects had run, they ran afterwards without a token, the client called `onUnauthorized`, and the app showed "session ended" after a deliberate logout; a late `401` would do the same. (2) A test race: the history reload is sent by an effect after the render that the test waited for.<br>**Fixes:** `onUnauthorized` ends the session only while one is active; the test waits with `vi.waitFor`.<br>**Red-green for (1):** the new deterministic test `does not report an ended session for a late 401 after logout` failed before the fix (`expected <span></span> to be null`, received "Your session has ended. Please log in again.") and passed after it. (2) could not be forced deterministically; its evidence is the repeated runs.<br>**After the fixes:** 30 of 30 runs passed (150 tests).<br>**Backend:** 5 runs of `dotnet test --solution TimeClock.sln --no-build` after `docker info`: 5 of 5 passed (151 passed, 1 skipped, 0 failed). |
| UI polish in a real browser (plan 006b) | **Verified 2026-11-17** with headless Chrome 157 through the DevTools protocol (scripted, not clicked by a person), against `npm run dev` and the Compose API with the real time API, at 1280 px and 360 px, light and dark (`prefers-color-scheme` emulated): 16 screens (login, not clocked in with an empty history as `lea.meier`, pending, clocked in, a real `409` from a second tab, clocked out) plus checks. The page title is "Time Clock". No horizontal scrolling at either width (`scrollWidth` equals `clientWidth`). Focus starts in Username, Tab moves to Password, and Enter submits the login. During the pending state, Clock in and Log out are disabled and "Contacting the time service. This can take a few seconds." is shown; for that screenshot the real clock-in request was held in the browser with the DevTools `Fetch` domain and then released. The password toggle switches `type` to `text` and back. At 360 px the history rows are stacked blocks with labels. Screenshots are in `docs/images/`. |
| Color contrast (Decision 15) | **Calculated 2026-11-17** (WCAG relative luminance): light theme: text on surface 15.65, muted on surface 6.29, muted on background 5.76, white on accent 6.09, success 5.86, danger 5.80; dark theme: text on surface 13.70, muted on surface 7.57, on-accent on accent 7.67, success 9.50, danger 8.28. All at least 4.5:1 (AA). Disabled buttons use reduced opacity (WCAG exempts disabled controls). |
| UI in a real browser against the Compose API (step 6, before the plan 006b format) | **Verified 2026-11-17** with headless Chrome 157, driven through the DevTools protocol by a script (not clicked by a person), through `npm run dev` and the Compose API with the real time API. Text and screenshots checked: login as `anna.keller` showed "Signed in as Anna Keller" and the history. Clock in: while pending, "Contacting the time service…" with Clock in and Log out disabled; then "Clocked in since 2026-11-17 13:14:04 (UTC+01:00), Zurich time." and an "In progress" row. A second tab, logged in separately and still showing "You are not clocked in.", clicked Clock in: `409`, then one status `GET`, and "You are already clocked in. The status has been refreshed." with the active shift. Clock out: "Clocked out at 2026-11-17 13:14:09 (UTC+01:00). Shift duration: 0 h 00 min 04 s." After `docker compose restart api` (new Development key), Clock in gave `401`, the login screen with "Your session has ended. Please log in again.", and an empty `sessionStorage`. The token (308 characters) was not in the URL or the page HTML; the console showed only Vite and React DevTools messages; the API log contained neither the token nor the password. |
| Clean-clone run-through (plan 008) | **Verified 2026-11-18** in Windows PowerShell 5.1 by following the README literally in a fresh `git clone` (no `node_modules`, `bin`, `dist` or `.env`).<br>**Stack and frontend:** after `docker compose down -v`, `copy .env.example .env` and `docker compose up -d --build` gave `/health` `Healthy` about 21 s after start on an empty volume. `docker compose build --no-cache api` succeeded in 116 s. `npm ci` on Node 22.23.5 gave 0 `EBADENGINE` warnings. `npm run dev` served the page titled "Time Clock" (on 5174, because 5173 was busy), and the proxy returned `401 UNAUTHENTICATED` without a token.<br>**README script:** extracted from the README and run unchanged, it gave `200`, `409 SHIFT_ALREADY_ACTIVE`, `200`, `401 UNAUTHENTICATED`, then `503 TIME_SERVICE_UNAVAILABLE` with the shift count 1 before and 1 after, then the real API again.<br>**Tests on the clone:** backend 3 of 3 runs passed (151 passed, 1 skipped, 0 failed); frontend 10 of 10 runs passed (150 tests); lint and build passed. The explicit live smoke test passed (`2026-11-17T22:35:21.499Z`), and the time tests alone passed (67 of 68, 1 explicit). `git status` stayed clean after build and tests.<br>**README gaps found and fixed:** the Compose project name, the Vite port, and the real port-conflict message. |
| Time API URL hook (Decision 6) | **Verified 2026-11-18:** `docker compose config` shows `TimeApi__BaseUrl: https://timeapi.io/` by default and the override when `TIME_API_BASE_URL` is set. With `http://timeapi.io/` the API exits at startup with `OptionsValidationException: TimeApi:BaseUrl must be an absolute HTTPS URL.` With `https://timeapi.invalid/`, clock-in gave `503 TIME_SERVICE_UNAVAILABLE` with no row written (README script, twice). |
| `.claude/settings.json` (Decision 16) | **Checked 2026-11-18:** valid JSON, tracked, not ignored (`git check-ignore`), while `.claude/settings.local.json` stays ignored. The deny rule is active: during the run-through, a command that tested a path to `.env` in the project folder was blocked ("test-path targeting ….env was blocked"). |
| Final screenshots (plan 008) | **Verified 2026-11-18:** after `docker compose down -v`, a demo session was made only through the app in headless Chrome 157 (scripted clicks on Clock in and Clock out against the real time API; no rows inserted directly). It produced four closed shifts of `anna.keller` (9, 2, 2 and 2 min) and the screens: login, empty history (`lea.meier`, no punches), pending (the real request held briefly in the browser), clocked in, a real `409` from a stale second tab, and clocked out, at 1280 px light and 360 px dark. Each of the 12 images was viewed: no hover state on the main button, no password text or token, no horizontal overflow, and every image the README references exists (`docs/images/`). |
| Repository hygiene (plan 008) | **Checked 2026-11-18:** 131 tracked files. Passwords appear only in `.env.example`, `DevelopmentSeed.cs` and the README (after removing one from `CLAUDE.md`, see the log). No tracked text file contains Hebrew characters, and no file name is non-ASCII. In the full history (`git log -p --all`): no JWT-like string, `.env` and `settings.local.json` never committed, and no mutation in any commit (the only `MUTATION` match is the plan 008 sentence that describes this check). 66 commits at the time of the check, in the order of the plans. |

### Evidence: red-green run for the active-shift index (2026-11-16)

Both runs were made after confirming that `docker info` worked. An earlier "red" run failed because the Docker engine was unavailable (`DockerUnavailableException` before any database access). It was discarded and is not evidence.

**Red:** migration `InitialCreate` generated without `IX_Shifts_EmployeeId_Active`. Command: `dotnet test --solution TimeClock.sln --no-build --filter-method "*.Second_active_shift_for_same_employee_is_rejected_by_database"`. The SQL Server container started, migrations were applied, and the assertion failed: the database accepted a second active shift.

```
failed TimeClock.Api.Tests.ShiftConstraintTests.Second_active_shift_for_same_employee_is_rejected_by_database (713ms)
  Assert.Throws() Failure: No exception was thrown
  Expected: typeof(Microsoft.EntityFrameworkCore.DbUpdateException)
Test run summary: Failed!
  total: 1
  failed: 1
  succeeded: 0
  skipped: 0
  duration: 16s 862ms
```

**Green:** filtered unique index added to `ShiftConfiguration`, `InitialCreate` regenerated (it now contains `IX_Shifts_EmployeeId_Active`, `unique: true`, `filter: "[ClockOutUtc] IS NULL"`), same command:

```
Test run summary: Passed!
  total: 1
  failed: 0
  succeeded: 1
  skipped: 0
  duration: 14s 682ms
```

The red state existed only in the working tree; no commit contains the migration without the index.

### Evidence: red-green runs for the step 5 guards (2026-11-17)

Each guard was removed temporarily, the guarding test was run (red), the file was restored (verified byte-identical to the original), and the test was run again (green). `docker info` was checked before every run. Command: `dotnet test --solution TimeClock.sln --no-build --filter-method "*.<Test>"`.

| # | Guard removed | Test | Red output | Green |
|---|---|---|---|---|
| 1 | Fallback authorization policy | `Unmarked_endpoint_requires_authentication` | `Expected 401, got 200: {"reached":true}` | `succeeded: 1` |
| 2 | `ClockOutUtc IS NULL` in the clock-out update | `Concurrent_clock_outs_close_the_shift_exactly_once` | `Assert.Equal() Failure: Values differ` / `Expected: 1` / `Actual: 10` | `succeeded: 1` |
| 3 | Mapping of SQL errors 2601/2627 to `409` | `Concurrent_clock_ins_create_exactly_one_shift` | `Expected 409, got 500: {… "title":"Internal error","status":500, … "code":"INTERNAL_ERROR"}` | `succeeded: 1` |
| 4 | Plausibility check on clock-in | `Clock_in_earlier_than_the_latest_clock_out_is_503_time_not_plausible` | `Expected 503, got 200: {"id":2,"clockInUtc":"2026-06-04T14:59:59.999Z", …}` | `succeeded: 1` |
| 5 | Time before write (a row inserted before the time call) | `Time_service_failure_is_503_and_writes_nothing` | `Assert.Empty() Failure: Collection was not empty` | `succeeded: 1` |

No commit contains a mutated state.

### Evidence: red-green runs for the step 6 guards (2026-11-17)

Each guard was removed temporarily in the working tree, the guarding test or lint was run (red), the file was restored (verified byte-identical with `cmp`, or `git diff` empty), and the run was repeated (green). Command for tests: `npx vitest run <file> -t "<test>"` in `src/Frontend`.

| # | Guard removed | Test | Red output | Green |
|---|---|---|---|---|
| 1 | ESLint clock ban (mutation: `Date.now()`, `new Date()`, `Date()`, `performance.now()`, `globalThis.Date`, `new Intl.DateTimeFormat().format()` and an alias `const D = Date` added to `App.tsx`) | `npm run lint` | `✖ 7 problems (7 errors, 0 warnings)`: `Unexpected use of 'Date'` (4), `'performance.now' is restricted`, `'globalThis.Date' is restricted`, `'Intl.DateTimeFormat' is restricted` | lint exit 0 |
| 2 | Zurich display (mutation: `formatZurich` converts with `new Date(value)` to the browser's zone) | `format.test.ts` | `Tests 6 failed`; for example `Asia/Jerusalem`: `Received: "2026-11-17 12:05:13 (UTC+01:00)"`, `America/New_York`: `"2026-11-17 05:05:13 …"`, `UTC`: `"2026-11-17 10:05:13 …"` (expected `11:05:13`) | `Tests 20 passed` |
| 3 | Logout clears storage (mutation: no `clearSession()`) | `logs out: removes the session from sessionStorage …` | `AssertionError: expected '{"accessToken":"token-abc","displayNa…' to be null` | `1 passed` |
| 4 | Punch without a body (mutation: client adds `{ "clockInUtc": … }` to POSTs) | `Clock in/Clock out sends a POST with no body …` | `2 failed`: `expected true to be false` (the request had a body) | `2 passed` |
| 5 | In-flight guard (mutation: guard removed) | `sends exactly one request for a double click …` | `AssertionError: expected 2 to be 1` | `1 passed` |
| 6 | Session end on `401` (mutation: `onUnauthorized()` not called) | `a 401 while loading the status / clocking in …` | `2 failed`: `Unable to find role="status"` (the page still showed "Signed in as …") | `2 passed` |

`token-abc` is a fixed fake value in the tests. No commit contains a mutated state.

### Evidence: Zurich display red-green for the plan 006b format (2026-11-17)

Mutation: `zurichParts` builds the parts from `new Date(value)` with local getters (the browser's zone). Command: `npx vitest run src/display/format.test.ts -t "Zurich display in time zone"` in `src/Frontend`, Node 22.23.5.

- **Red:** `Tests 3 failed | 41 skipped`. `Asia/Jerusalem`: `- "time": "11:05"`, `+ "time": "12:05"`. `America/New_York`: `+ "time": "05:05"`. `UTC`: `+ "time": "10:05"`.
- **Green:** file restored (byte-identical, `cmp`): `3 passed`; full suite 144 passed at that commit.

### Evidence: red-green runs for the step 7 guards (2026-11-17)

Same procedure: mutation in the working tree, red run, restore (verified with `cmp` and an empty `git diff`), green run. `docker info` was checked before every backend run.

| # | Guard removed | Test | Red output | Green |
|---|---|---|---|---|
| 1 | Plausibility in UTC (mutation: the clock-in check compares Zurich wall times with `TimeZoneInfo.ConvertTimeFromUtc`) | `DstPunchTests` | `Punches_in_the_repeated_fall_back_hour_follow_utc_not_wall_time`: `clock-in at 2026-10-25T01:05:00Z: expected 200, got 503: {… "code":"TIME_NOT_PLAUSIBLE"}`; `total: 3, failed: 1` | `succeeded: 3` |
| 2 | Upper bound on `page` (mutation: `Range(1, int.MaxValue)`) | `Invalid_paging_is_400_validation_failed` | `page=1000001`: `Expected 400, got 200: {"items":[],"page":1000001,…}`; `page=2147483647&pageSize=100`: `Expected 400, got 500: {… "code":"INTERNAL_ERROR"}`; `total: 6, failed: 2` | `succeeded: 6` |
| 3 | HTML injection ban (mutation: `dangerouslySetInnerHTML`, `innerHTML =` and `insertAdjacentHTML` added to `App.tsx`) | `npm run lint` | three `no-restricted-syntax` errors (lines 42, 68, 69), plus one `react-refresh/only-export-components` error caused by the mutation's own `export` | lint exit 0 |

No commit contains a mutated state.

## Change log

| Date | Change |
|---|---|
| 2026-11-16 | Initial version: Decisions 1-3, assumptions, open items, out-of-scope list. No code written. |
| 2026-11-16 | Time provider spike. Chose TimeAPI.io v1 (Decision 3), added response validation including offset check against Zurich rules, mocked HTTP testing approach, Future improvements section, single-provider limitation. Resolved open item 1. No code written. |
| 2026-11-16 | Decision 4 (.NET 10, Controllers, single project, split as the natural next step) and assumption A8 (HTTP only locally). Backend skeleton created. |
| 2026-11-16 | Decision 5 (React + TypeScript + Vite). Frontend skeleton created. |
| 2026-11-16 | Decision 6 (Docker Compose for SQL Server and API, dev-only password in `.env.example`, Ubuntu `noble` image with `tzdata`, base image findings with sources). `CLAUDE.md` rule 2 updated for the dev-only password. |
| 2026-11-16 | Scaffold verification results added to the verification table. |
| 2026-11-16 | Decision 7 (Testcontainers for database tests) and Decision 8 (migrations automatic in Development only). Resolved open item 9. No code written. |
| 2026-11-16 | Decision 3: provider instant floored to milliseconds. Resolved open item 4 (no `IsActive`), added the matching known limitation and out-of-scope entry. Plan 003 approved. |
| 2026-11-16 | Step 3 implemented: data model, migration, Development-only migration and seed, test project. Decision 7 updated (Microsoft.Testing.Platform). Verification table and red-green evidence added. |
| 2026-11-16 | Plan 004 approved. Decision 3: resilience library, and the distinction between duration measurement and recorded timestamps. A3: total budget of 10 s. Decision 9 (enforcement, option C) and Decision 10 (ProblemDetails with `code`). |
| 2026-11-16 | Step 4 implemented: time provider, validation, resilience pipeline, 503 mapping, analyzer enforcement. Verification table updated, including the live smoke test and the mutation evidence. |
| 2026-11-17 | Plan 005 approved. Decision 10 error code set; Decision 11 (JWT details, approximate timing equalization, clock-use notes); Decision 12 (shift endpoints, plausibility, active-shift duration alternatives); future improvement for on-demand elapsed time. Resolved open items 3, 5 and 10 to 15. No code written. |
| 2026-11-17 | Step 5 implemented. Decision 11: failed logins do not log the submitted username. Decision 10: unknown routes without a token give `401`. Known limitations extended. Verification table and red-green evidence for five guards added. |
| 2026-11-17 | Stale statements corrected (docs only): header status, Decision 1 signing key edge case, Decision 2 edge cases aligned with Decisions 10 to 12, Decision 3 edge cases with exact codes, Decision 4 folder list, Decision 6 `/health` and signing key notes, Decision 10 code introduction, A5, and the TimeAPI.io format verification row now points to its tests. No verification status changed. |
| 2026-11-17 | Plan 006 approved. Decision 13 (session in `sessionStorage`), Decision 14 (frontend design), Decision 9 frontend rules, CSP future improvement. Resolved open items 2, 16 to 19 and the frontend part of 8. No code written. |
| 2026-11-17 | Step 6 implemented: ESLint clock ban, proxy target `127.0.0.1`, UI and tests. Verification table and red-green evidence for six guards added. End-of-step consistency scan: header status, Decision 5 proxy target, Decision 9 alternatives row; known limitations extended. |
| 2026-11-17 | Plan 007 approved. Resolved open items 6 (Future improvements), 7, 8 and 20 (Node minimum). Known limitation for a far-future provider time with manual recovery. |
| 2026-11-17 | Plan 006b approved (UI polish). Decision 14: new display and duration formats, new pending text. Decision 15 (CSS approach). Future improvement: daily totals computed by the server. |
| 2026-11-17 | Step 7 implemented: endpoint DST tests, paging and header edge tests, username whitespace pinned, HTML injection ban, Node `engines`, empty `Controllers` folder removed. Decision 10 (`431` exception), Decision 12 (paging bounds; failure cases documented by code reading, not tested), Decision 13 (lint-enforced mitigations), Decision 14 (Node). Verification table and red-green evidence added. End-of-step consistency scan: header status, the step 5 test count row, the step 6 rows now name their Node version. |
| 2026-11-17 | Plan 006b implemented (UI polish): readable Zurich date and time parts, status card, login form, history layout, CSS variables and dark mode. Zurich display red-green rerun for the new format. Verification rows for the tests, the browser check (16 screens) and contrast; step 6 rows marked as step 6. Screenshots in `docs/images/`. |
| 2026-11-17 | Flaky frontend run investigated: 30 repeated runs found an app bug (a "session ended" message after a deliberate logout) and a test race; both fixed, then 30 of 30 runs passed. Backend: 5 of 5 runs passed. Verification table updated. |
| 2026-11-18 | Plan 008 approved. Resolved open items 21 (Decision 16, `.claude` settings), 22 (Decision 6, time API URL hook), 23 (screenshots from a demo session) and 24 (test-only throwaway values; `CLAUDE.md` rule 2 amended, Decision 1). |
| 2026-11-18 | Step 8 implemented: `.claude/settings.json`, the Compose time API URL hook, the final README, a clean-clone run-through, screenshots retaken from a demo session, the demo password removed from `CLAUDE.md`, Decision 5 audit note (`picomatch`), Known limitations extended, verification rows for the clean clone, the hook, the `.claude` settings and hygiene. End-of-step consistency scan: status header, the step 7 row of plan 001, and the `CLAUDE.md` stage and Commands. |
