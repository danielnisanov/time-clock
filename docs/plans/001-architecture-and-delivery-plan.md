# Plan 001: Architecture and delivery plan

**Date:** 2026-11-16
**Status:** Draft. Step 1 (time provider spike) completed and its result approved on 2026-11-16. No implementation started.
**Deadline:** Sunday 2026-11-22, 08:00.
**Related:** `DECISIONS.md`, `CLAUDE.md`

## 1. Goal

Deliver a small, well-justified Time Clock system where every recorded timestamp comes from an external Europe/Zurich time API, with a focus on correctness, integrity under concurrency, and transparent documentation.

## 2. Scope of the MVP

In scope:

- Login with JWT (seeded demo employees).
- Clock In and Clock Out for the authenticated employee.
- View current shift status and a list of the employee's own shifts, shown in Zurich time.
- Strict time source handling with retries and fail-closed behavior.
- Database-enforced shift invariants.
- Targeted automated tests for the critical logic.
- README for local setup, including database.

Out of scope: see "Out of scope" in `DECISIONS.md`.

## 3. Proposed architecture

Simple layering, no Clean Architecture ceremony:

- **API layer:** controllers or minimal API endpoints, authentication, request/response models, error mapping.
- **Services:** `ShiftService` (clock in/out rules), `IAuthoritativeTimeProvider` (time source), token service.
- **Data layer:** EF Core `DbContext`, entities, migrations.

Reasoning: the domain is small. More layers would add indirection without protecting anything the database constraints do not already protect. To be justified further in `DECISIONS.md` if the structure changes.

### Time provider

- `IAuthoritativeTimeProvider.GetCurrentInstantAsync(CancellationToken)` returns a UTC instant.
- Production implementation: typed `HttpClient` calling TimeAPI.io, `GET https://timeapi.io/api/v1/time/current/zone?timezone=Europe/Zurich`, with timeout and retry policy. Single provider; no secondary provider in the MVP.
- Test implementation for service-level tests: a fake with controllable values and failure modes.
- The HTTP implementation itself is tested with mocked HTTP responses (stub `HttpMessageHandler`); no test calls the real API.
- Response validation, as specified in `DECISIONS.md` (Decision 3, Response validation):
  1. `2xx` status; error bodies are not parsed.
  2. Valid JSON with `date_time`, `timezone`, `utc_offset_seconds`.
  3. `timezone` is `Europe/Zurich`.
  4. `date_time` has an explicit offset.
  5. That offset equals `utc_offset_seconds`.
  6. That offset equals the `Europe/Zurich` offset, from the time zone rules database, for the same UTC instant (covers DST transitions).
- Any validation failure is an invalid response: not retried, `503`, nothing written.
- The accepted UTC instant is floored to whole milliseconds (rounded down, never up) before it is returned, to match the `datetime2(3)` columns (plan 003).

## 4. Data model (draft)

`Employees`

| Column | Notes |
|---|---|
| `Id` | Primary key |
| `Username` | Unique |
| `DisplayName` | Shown in UI |
| `PasswordHash` | Salted hash |
| ~~`IsActive`~~ | Not included: no deactivation in the MVP (open item 4 resolved) |

`Shifts`

| Column | Notes |
|---|---|
| `Id` | Primary key |
| `EmployeeId` | Foreign key to `Employees` |
| `ClockInUtc` | Required, UTC |
| `ClockOutUtc` | Nullable, UTC; `NULL` means active |

Constraints:

- Unique filtered index on `Shifts(EmployeeId)` where `ClockOutUtc IS NULL`.
- Check: `ClockOutUtc IS NULL OR ClockOutUtc >= ClockInUtc`.
- No default value on time columns that would call a database clock.

## 5. API surface (draft)

| Method and path | Purpose | Notes |
|---|---|---|
| `POST /api/auth/login` | Exchange credentials for a JWT | Rate limiting out of scope |
| `GET /api/shifts/current` | Current active shift or none | Identity from JWT |
| `POST /api/shifts/clock-in` | Start a shift | `409` if already active; `503` if time unavailable |
| `POST /api/shifts/clock-out` | End the active shift | `409` or `404` if none; `503` if time unavailable |
| `GET /api/shifts` | The employee's shift history | Simple paging may be added |

No endpoint accepts a timestamp or an employee ID for attendance actions.

## 6. Flow for a punch

1. Validate JWT and extract employee ID.
2. Obtain time from the time provider (timeout and retries). On failure return `503`, stop.
3. Open a transaction.
4. Clock In: insert a shift with `ClockInUtc`. Catch the unique-index violation and return `409`.
   Clock Out: update the employee's open shift where `ClockOutUtc IS NULL`, check affected rows, return `409` or `404` when zero.
5. Commit and return the resulting shift with times converted to Zurich for display.

## 7. Test plan

Priority scenarios (each to be implemented and run before being claimed in `DECISIONS.md`):

- Clock In then Clock Out succeeds and the duration is correct.
- Second Clock In while active is rejected.
- Clock Out with no active shift is rejected.
- Concurrent Clock In requests: exactly one succeeds (database level).
- Time API timeout leads to retry, then `503`, with no row written.
- Invalid time API response leads to `503`, with no row written.
- Time provider tests with mocked HTTP responses:
  - Timeout on every attempt: retried up to the limit, then `503`.
  - Timeout, then success within the budget: succeeds.
  - `5xx` and `429`: retried; budget exhausted gives `503`.
  - Other `4xx`: not retried, `503`.
  - Invalid JSON, missing fields, unparseable `date_time`, `date_time` without offset, wrong `timezone`: not retried, `503`.
  - Offset in `date_time` differs from `utc_offset_seconds`: rejected.
  - Offset differs from Zurich rules, just before and just after the 2026 spring-forward (2026-03-29 01:00 UTC) and fall-back (2026-10-25 01:00 UTC) transitions: rejected; correct offsets accepted.
  - Retry exhaustion: attempt count equals the configured maximum.
- DST spring forward and fall back: durations computed from UTC are correct; display conversion is correct.
- Shift crossing midnight is stored and displayed correctly.
- Employee ID in the request body is ignored.
- A guard test or analyzer rule that fails when forbidden clock APIs appear in recording code paths (approach to be decided).

## 8. Delivery plan

| Step | Content | Output |
|---|---|---|
| 0 | Documentation and decisions (this stage) | `DECISIONS.md`, `CLAUDE.md`, this plan |
| 1 | Time provider spike: evaluate candidate APIs against the criteria | Done 2026-11-16: TimeAPI.io v1 chosen, recorded in `DECISIONS.md` |
| 2 | Scaffold solution, SQL Server via Docker Compose, EF Core setup | Runnable skeleton, README start |
| 3 | Data model, migrations, constraints; create the test project with the first database constraint test | Schema with invariants, first passing test |
| 4 | Time provider, response validation and failure policy | Provider plus mocked HTTP tests |
| 5 | Auth and shift endpoints | API plus tests |
| 6 | React UI: login, status, clock in/out, history | Working end to end flow |
| 7 | Hardening: error messages, edge case review, DST tests | Updated `DECISIONS.md` |
| 8 | Final README, clean-machine run-through, presentation prep | Submission-ready repo |

Each step ends with a small commit (or a few) and an update to `DECISIONS.md` where decisions changed.

## 9. Risks

| Risk | Mitigation |
|---|---|
| Time API is unreliable or changes its schema | Spike done; provider behind an interface; strict response validation fails closed; single-provider dependency documented as a known limitation, secondary provider listed as a future improvement |
| Provider response is ambiguous or wrong around DST | Chosen endpoint returns an explicit offset; the offset is validated against Zurich time zone rules |
| Accidental use of the local clock by generated code | Rule in `CLAUDE.md`, review, and an automated guard if feasible |
| Time pressure | Fixed MVP scope; unfinished work is listed in `DECISIONS.md` |
| Reviewer cannot run the project | Docker Compose for SQL Server, tested README steps |

## 10. Open items

Tracked in `DECISIONS.md` under "Open items". The time API provider is resolved. The most important ones to resolve next: frontend token storage, error code details.
