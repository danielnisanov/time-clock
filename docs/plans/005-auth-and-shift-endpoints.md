# Plan 005: Authentication and shift endpoints

**Date:** 2026-11-16
**Status:** Approved on 2026-11-17. Answers to section 11: (10) random in-memory key in Development only, with a warning; fail fast elsewhere; (11) OpenAPI stays behind the default policy; (12) `null` duration for an active shift, and the UI shows only the Zurich clock-in time with no timer and no browser clock; (13) `503 TIME_NOT_PLAUSIBLE`, no pre-check; (14) per-request employee check approved; (15) clock-in returns `200`. Open item 2 stays open for step 6.
**Covers:** Plan 001 step 5.
**Related:** `CLAUDE.md` rules 1 to 6; `DECISIONS.md` Decisions 1 to 3 and 8 to 10, open items 2, 3 and 5; plans 003 and 004

**Outcome (2026-11-17):** Implemented in the commit sequence of section 10 and verified (see the `DECISIONS.md` verification table and the red-green evidence for all five guards). Deviations from this plan:

- A failed login logs neither the password nor the submitted username, because a password typed into the username field would otherwise reach the logs. The plan said "username and outcome"; Decision 11 was updated.
- `401` responses from the JwtBearer challenge become ProblemDetails through status code pages, so no custom `OnChallenge` handler was needed.
- Because of the fallback policy, an unknown route without a token gives `401`, not `404` (documented in Decision 10). The `404` and `405` tests send a token.
- Tests generate a random JWT signing key per factory, so no key exists in test code either.
- Red-green 5 used the mutation "insert a row before the time call" (the realistic regression), rather than moving the existing insert.

## 1. Goal

Employees log in and clock in and out through the API. Identity comes only from a validated JWT. Every recorded time comes from `IAuthoritativeTimeProvider`. The database invariants hold under concurrency. Every error is ProblemDetails with a stable `code`.

## 2. Scope

In scope:

- `POST /api/auth/login`, JWT issuance and validation, an authenticated-by-default fallback policy.
- `GET /api/shifts/current`, `POST /api/shifts/clock-in`, `POST /api/shifts/clock-out`, `GET /api/shifts`.
- UTC and Zurich display values in responses, and durations computed from UTC.
- A plausibility check on punch times.
- The complete error code set and ProblemDetails for every error status, including framework-generated ones.
- Integration tests against real SQL Server (Testcontainers) with a fake time provider, including concurrency.

Out of scope (unchanged from `DECISIONS.md`): refresh tokens, roles and admin functions, rate limiting, account lockout, password change or reset, logout and token revocation, registration, HTTPS termination, and any automatic closing of shifts.

## 3. Authentication design

### 3.1 Token

| Aspect | Design |
|---|---|
| Format | JWT, HS256, issued with `JsonWebTokenHandler` (`Microsoft.IdentityModel.JsonWebTokens`), validated by `Microsoft.AspNetCore.Authentication.JwtBearer` 10.0.15 |
| Claims | `sub` = employee id, `name` = display name, `jti`, `iat`, `nbf`, `exp` |
| Issuer / audience | Configuration `Jwt:Issuer` = `time-clock-api`, `Jwt:Audience` = `time-clock-web`; both validated |
| Lifetime | 12 hours (`Jwt:LifetimeHours`, validated range 1 to 24). No refresh token. Resolves open item 3. |
| Clock skew | 1 minute (library default is 5). Small tolerance for clock differences between issuer and validator, both this server. |
| Inbound claim mapping | Off (`MapInboundClaims = false`), so `sub` stays `sub` |
| Error details | `IncludeErrorDetails = false`: the `WWW-Authenticate` header does not reveal why a token was rejected |

**Rule 1 exception, issuance.** Issuing a token needs the current time for `iat`, `nbf` and `exp`. Exactly one line in `Auth/TokenService.cs` reads it, with the mandatory marker:

```
#pragma warning disable RS0030 // CLAUDE.md rule 1 exception: jwt-lifetime - token issue and expiry times (authentication, not attendance)
var issuedAtUtc = DateTime.UtcNow;
#pragma warning restore RS0030
```

`ClockBanEnforcementTests.Every_suppression_is_a_marked_allowed_exception` must keep passing. An alternative would avoid the line: let `JsonWebTokenHandler` fill in the times itself (`SetDefaultTimesOnTokenCreation`). It is rejected because it hides the clock use inside the library; one visible, marked line is easier to audit.

**Rule 1, validation.** Lifetime validation happens inside the JwtBearer and IdentityModel libraries. It is not in our code and does not need a suppression. It is listed in `DECISIONS.md` next to the Polly note: authentication-time checks, never attendance data.

### 3.2 Signing key

- Configuration key `Jwt:SigningKey`, base64, at least 32 bytes after decoding (256 bits, the HS256 minimum).
- **Outside Development:** a missing, non-base64 or short key stops startup (options validation with `ValidateOnStart`). Tested.
- **Development:** see open item 10. Proposal: if no key is configured, generate a random 32-byte key at startup with `RandomNumberGenerator` and log a warning that tokens become invalid on restart. Nothing is committed.
  - **Conflict with the request:** the request says Development uses "the dev-only mechanism already allowed by `CLAUDE.md` rule 2". Rule 2 has no JWT key mechanism. Its two exceptions are the SA password and the demo passwords, and it says no other credentials may be added. The random key needs no rule 2 exception because nothing is committed.
- The key is never logged.

### 3.3 Login

`POST /api/auth/login`, anonymous, body `{ "username": "...", "password": "..." }`.

- Validation: both fields required; username at most 64 characters, password at most 256. The limit also bounds the hashing cost. Invalid input gives `400 VALIDATION_FAILED`.
- The username lookup is case-insensitive, through the column collation (plan 003).
- Verification uses `PasswordHasher<Employee>.VerifyHashedPassword`. Both `Success` and `SuccessRehashNeeded` count as success. Rehashing is not done, because there is no password-change flow.
- **No user enumeration:** an unknown user and a wrong password both return the same `401 INVALID_CREDENTIALS` with an identical body (apart from `traceId`).
- **Timing equalization:** for an unknown user, the password is verified against a dummy hash created once at startup (a random password through the same hasher), so both paths pay the PBKDF2 cost. The database lookup time still differs slightly. This is documented as not fully equal, and timing is not measured in tests because that would be flaky.
- Success: `200 { "accessToken": "...", "tokenType": "Bearer", "expiresAtUtc": "...", "displayName": "..." }`. `expiresAtUtc` is taken from the issued token.
- Logging: the username and the outcome only. Never the password, the token or the `Authorization` header. A test checks the captured logs.

### 3.4 Authenticated by default

- `FallbackPolicy = RequireAuthenticatedUser()`: every endpoint without authorization metadata requires a valid token.
- `[AllowAnonymous]` only on the login action and on `MapHealthChecks("/health")`.
- The development-only OpenAPI document (`/openapi/v1.json`) is affected too; see open item 11.
- **Deleted employee:** `OnTokenValidated` checks that the `sub` employee exists (one primary-key lookup per authenticated request). If not, the request gets `401`, as Decision 1 requires. See open item 14.
- `401` responses are written as ProblemDetails with `UNAUTHENTICATED`, through the JwtBearer `OnChallenge` event.

## 4. Shift endpoints

Every action takes the employee id only from the `sub` claim. No action binds a body, and no route or query parameter carries an employee id or a time. A body that is sent anyway is ignored.

### 4.1 Response shape

```json
{
  "id": 12,
  "clockInUtc": "2026-10-25T00:30:00.000Z",
  "clockOutUtc": "2026-10-25T01:30:00.000Z",
  "clockInZurich": "2026-10-25T02:30:00.000+02:00",
  "clockOutZurich": "2026-10-25T02:30:00.000+01:00",
  "durationSeconds": 3600
}
```

- Zurich values are ISO 8601 with an explicit offset. The offset comes from `ZurichTimeZone` for that UTC instant, using the time zone database, not the clock. The offset keeps the ambiguous fall-back hour unambiguous.
- `durationSeconds = floor((ClockOutUtc - ClockInUtc).TotalSeconds)`, computed from UTC.
- **Active shift:** `clockOutUtc`, `clockOutZurich` and `durationSeconds` are `null`. The server cannot compute a running duration without the current time, and it must neither call the time API on a read nor use the local clock. The UI shows only the Zurich clock-in time (open item 12, resolved).

### 4.2 Endpoints

| Endpoint | Behavior | Success |
|---|---|---|
| `GET /api/shifts/current` | The employee's active shift, if any | `200 { "active": true, "shift": {…} }` or `200 { "active": false, "shift": null }`, never `404` |
| `POST /api/shifts/clock-in` | Section 4.3 | `200` with the new shift (see open item 15) |
| `POST /api/shifts/clock-out` | Section 4.4 | `200` with the closed shift |
| `GET /api/shifts?page=1&pageSize=20` | Own shifts, newest first (`ClockInUtc DESC, Id DESC`). `page` at least 1; `pageSize` 1 to 100, default 20 | `200 { "items": […], "page": 1, "pageSize": 20, "totalCount": 57 }` |

### 4.3 Clock in

1. Get `nowUtc` from `IAuthoritativeTimeProvider`. On failure, `TimeServiceUnavailableException` gives `503 TIME_SERVICE_UNAVAILABLE`. Nothing has been written.
2. Plausibility (section 4.5): `latestUtc = MAX(COALESCE(ClockOutUtc, ClockInUtc))` over the employee's shifts. If `nowUtc < latestUtc`, reject with `503 TIME_NOT_PLAUSIBLE`.
3. Insert the shift. A violation of `IX_Shifts_EmployeeId_Active` (SQL Server error 2601 or 2627, matched on the index name) gives `409 SHIFT_ALREADY_ACTIVE`. The database is the authority; there is no "already active?" check in code that could race. See open item 13 about an optional fast pre-check.

### 4.4 Clock out

1. Get `nowUtc` (same `503` rule).
2. A single conditional update with `ExecuteUpdateAsync`:
   `UPDATE Shifts SET ClockOutUtc = @now WHERE EmployeeId = @id AND ClockOutUtc IS NULL AND ClockInUtc <= @now`
3. One row: read back the closed shift and return it.
4. Zero rows: query once whether an active shift exists.
   - None: `409 NO_ACTIVE_SHIFT`. This resolves open item 5 (`409`, not `404`).
   - One exists, so `ClockInUtc > now`: `503 TIME_NOT_PLAUSIBLE`.
   In both cases nothing changed.

The `ClockInUtc <= @now` predicate keeps the plausibility check and the update atomic. The check constraint from plan 003 remains the last line of defense.

### 4.5 Plausibility check: why it is not a local-clock use

The check compares two values that both come from the time API: the new authoritative instant, and instants recorded earlier from the same source. No local clock is read and nothing is extrapolated. A new punch earlier than the latest recorded punch can only mean the provider returned an inconsistent time, for example a different backend node with a wrong clock. Recording it would create a negative or overlapping history.

**Proposed status: `503` with code `TIME_NOT_PLAUSIBLE`, not `409`.** The fault lies with the upstream time source, not with the client's request or the resource state, so the client cannot fix it. It is a fail-closed variant of "time unavailable", but a separate code keeps it distinguishable in logs and support. Equal times are allowed: a clock-in at the exact millisecond of the previous clock-out, and a zero-length shift. See open item 13.

## 5. Error code table

All errors are `application/problem+json` with `status`, `title`, `detail`, `code` and the framework's `traceId`. No exception messages or internals.

| Status | `code` | When |
|---|---|---|
| 400 | `VALIDATION_FAILED` | Invalid login body; invalid `page` or `pageSize`; malformed JSON. `[ApiController]` validation responses get the `code` added. |
| 401 | `INVALID_CREDENTIALS` | Login with an unknown user or a wrong password (identical responses) |
| 401 | `UNAUTHENTICATED` | Missing, malformed, expired, tampered or wrongly signed token; token for an employee that no longer exists |
| 404 | `NOT_FOUND` | Unknown route (status code pages turned into ProblemDetails) |
| 405 | `METHOD_NOT_ALLOWED` | Wrong HTTP method on a known route |
| 409 | `SHIFT_ALREADY_ACTIVE` | Clock in while a shift is active, including the loser of a concurrent clock-in |
| 409 | `NO_ACTIVE_SHIFT` | Clock out without an active shift, including the loser of a concurrent clock-out |
| 415 | `UNSUPPORTED_MEDIA_TYPE` | Login body that is not JSON |
| 500 | `INTERNAL_ERROR` | Any unhandled exception; generic detail only |
| 503 | `TIME_SERVICE_UNAVAILABLE` | Time API failed after retries, or its response was invalid (plan 004) |
| 503 | `TIME_NOT_PLAUSIBLE` | The authoritative time is earlier than the employee's latest recorded punch (proposed; open item 13) |

`403` is not used: there are no roles. One component assigns the default code per status (`CustomizeProblemDetails`), and the specific codes are set where the error arises. The codes live in one `ErrorCodes` class.

## 6. Structure (single project, Decision 4)

| Folder | Content |
|---|---|
| `Auth/` | `AuthController`, `LoginRequest`/`LoginResponse`, `JwtOptions` (validated), `TokenService` (the one marked clock line), `JwtSetup` (bearer events, fallback policy, Development key), `CurrentEmployee` (reads `sub`) |
| `Shifts/` | `ShiftsController` (thin), `ShiftService` (sections 4.3 to 4.5; returns an outcome, never throws for business conflicts), `ShiftResponse` mapping with the Zurich values |
| `Errors/` | `ErrorCodes`, ProblemDetails customization, `ApiProblem` helper for controllers |

`Program.cs` adds authentication and authorization, status code pages and the fallback policy, and gains `public partial class Program;` for `WebApplicationFactory`.

## 7. Tests

**Infrastructure:**

- `Microsoft.AspNetCore.Mvc.Testing` 10.0.15; `ApiFactory : WebApplicationFactory<Program>` in environment `Testing`. No auto-migration or seed; the test JWT key and the Testcontainers connection string come from test configuration.
- The schema comes from the existing `SqlServerFixture` (real migrations). Test employees are created with real `PasswordHasher` hashes.
- `IAuthoritativeTimeProvider` is replaced by `FakeAuthoritativeTimeProvider`: a scripted instant, a failure, or a barrier that releases N waiting callers together for the concurrency tests. This is the "Tests, using a fake provider" exception in rule 1. Tests use fixed literal instants.

**Test list:**

| Area | Tests |
|---|---|
| Sequence | Clock in then clock out: `200`/`200`, duration correct, row closed. Double clock in: `409 SHIFT_ALREADY_ACTIVE`, still one row. Clock out with nothing active: `409 NO_ACTIVE_SHIFT`. A new shift after a closed one is allowed. `current` returns the empty state, then the active state. |
| Concurrency (real SQL Server) | 10 parallel clock-ins for one employee, released together by the barrier: exactly one `200`, nine `409 SHIFT_ALREADY_ACTIVE`, exactly one row. 10 parallel clock-outs on one active shift: exactly one `200`, nine `409 NO_ACTIVE_SHIFT`, `ClockOutUtc` written once. |
| Time API failure | Clock in with the provider failing: `503 TIME_SERVICE_UNAVAILABLE`, row count unchanged. Clock out with the provider failing: `503`, the active shift still open and unchanged. This completes the "Partly verified" row. |
| Plausibility | Clock in earlier than the latest clock-out: `503 TIME_NOT_PLAUSIBLE`, nothing written. Clock out earlier than the clock-in: `503 TIME_NOT_PLAUSIBLE`, shift still open. Equal times allowed. |
| Identity | A body with `employeeId` of another employee and a `clockInUtc` timestamp is ignored: the row belongs to the token's employee and carries the fake provider's time. Employee B cannot see A's shifts (`GET /api/shifts`, `current`). B's clock-out does not close A's shift (`409` for B, A still open). |
| Auth | No token, expired token (signed with the right key, `exp` in 2020), tampered payload, wrong signing key, `alg: none`: all `401 UNAUTHENTICATED`. Wrong password and unknown user: `401 INVALID_CREDENTIALS` with identical bodies. Successful login gives a token that works. A token for a deleted employee: `401`. |
| Fallback policy | A test-only controller without any attribute (added as an application part in the test) returns `401` without a token and `200` with one. Also: every endpoint with `IAllowAnonymous` metadata is in the allowlist (login, `/health`), so a new `[AllowAnonymous]` fails the test. |
| Key handling | Outside Development: missing key and 16-byte key each stop startup. Development without a key starts, and its tokens work. |
| Zurich display and duration | Shift over the fall-back transition (`00:30Z` to `01:30Z` on 2026-10-25): both Zurich values `02:30`, offsets `+02:00` and `+01:00`, duration 3600. Over spring forward (`00:30Z` to `01:30Z` on 2026-03-29): `01:30+01:00` to `03:30+02:00`, duration 3600. Shift crossing midnight. |
| History | Newest first, paging and `totalCount`, `pageSize` out of range gives `400 VALIDATION_FAILED`. |
| Errors | Unknown route `404 NOT_FOUND`, wrong method `405`, non-JSON login `415`: all ProblemDetails with `code`. |
| Logging | Captured logs from a login and an authenticated request contain neither the password nor the token. |
| Guard | `ClockBanEnforcementTests` still passes with the marked JWT line. |

**Red-green evidence** for tests that guard an invariant. Each is shown red with the guarding code removed, then green, and recorded in `DECISIONS.md` like in step 3:

1. Fallback policy test: red without `FallbackPolicy`.
2. Concurrent clock-out: red without `ClockOutUtc IS NULL` in the update (several requests "succeed").
3. Concurrent clock-in: red without the 2601/2627 mapping (losers get `500`, not `409`).
4. Plausibility: red without the check.
5. Time failure on clock-in: red if the insert happens before the time call (a row is written).

Docker is checked with `docker info` before every test run, and no output is kept as evidence if it fails.

## 8. Documentation in the same change

- `DECISIONS.md`: a new decision for authentication details (token, key handling, timing, fallback policy), a new decision for the shift endpoints (flows, plausibility, response shape), the error code table, the JWT-validation transparency note, resolution of open items 3, 5 and the new 10 to 15, and verification table rows with evidence only.
- `CLAUDE.md` Commands: only commands that were run.
- `README.md`: how to log in with a demo account and call the endpoints (commands verified).
- `docs/claude-code-log.md`: entry stating who caught what.

## 9. Risks

| Risk | Mitigation |
|---|---|
| Concurrency tests pass by luck (requests do not really overlap) | Barrier in the fake provider releases all requests together; the red runs show the test fails without the guard |
| TestServer differs from Kestrel | The race that matters is in SQL Server, which is real; the Compose flow is checked manually with `curl` |
| A 12 h token cannot be revoked | Documented (Decision 1); no deactivation in the MVP |
| Ephemeral Development key logs out users on API restart | Acceptable for demo; documented in the README |
| Timing equalization is incomplete (database lookup) | Documented; no claim of constant time |
| JWT libraries read the clock internally | Transparency note; authentication only, never attendance data |
| Per-request employee lookup | One primary-key lookup; acceptable at this scale (assumption A1) |

## 10. Commit sequence (after approval)

1. `Approve plan 005 and record auth and shift decisions`
2. `Return ProblemDetails with stable codes for all errors`: status pages, validation, 500, with tests.
3. `Add JWT authentication with authenticated-by-default policy`: options, key handling, bearer events, fallback policy, with tests (fallback red-green, key handling, token rejection cases).
4. `Add login endpoint without user enumeration`: login, timing equalization, logging, with tests.
5. `Add shift read endpoints with Zurich display values`: current, history, response mapping, with tests (DST, paging, isolation).
6. `Add clock-in with plausibility check and conflict mapping`: with tests (sequence, concurrency, 503 no-write, plausibility; red-green 3 to 5).
7. `Add clock-out as a single conditional update`: with tests (concurrency red-green 2, 503 no-change, isolation).
8. `Record step 5 verification, commands and log`

## 11. Open items (also added to `DECISIONS.md`)

| # | Question | Proposal |
|---|---|---|
| 10 | Development signing key: the request refers to a rule 2 mechanism that does not exist for JWT keys | A random key generated at startup in Development only, logged as a warning, nothing committed, no rule 2 change. Alternative: a committed dev key, which would need a third rule 2 exception (not recommended). |
| 11 | The fallback policy also protects the Development-only OpenAPI document | Mark `/openapi/v1.json` anonymous in Development only (it is not mapped elsewhere), or keep it protected. |
| 12 | Running duration of an active shift needs "now" | Server returns `null`; the frontend shows the elapsed time with the browser clock, display-only (an ESLint-marked exception in step 6, never sent to the server). |
| 13 | Plausibility status and code; and whether to add a fast pre-check | `503 TIME_NOT_PLAUSIBLE`. Optionally check for an active shift *before* calling the time API, to return `409` without an API call and to answer `409` rather than `503` when the time API is down. The index and the conditional update stay the authority. The request says "time first", so the default is no pre-check. |
| 14 | A deleted employee with a valid token | Check existence in `OnTokenValidated` (one primary-key lookup per request), giving `401` per Decision 1. Alternative: map foreign-key errors only on clock-in. |
| 15 | Status for a successful clock-in | `200` with the shift (as for clock-out). Alternative: `201 Created`; there is no `GET /api/shifts/{id}` to put in `Location`. |

Open item 2 (frontend token storage) stays open for step 6. Open item 3 is resolved by the 12-hour lifetime once this plan is approved.
