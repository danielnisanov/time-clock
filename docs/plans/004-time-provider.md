# Plan 004: Authoritative time provider

**Date:** 2026-11-16
**Status:** Approved on 2026-11-16. Decisions on section 8: (1) enforcement option C (analyzer now, ESLint in step 6); (2) ProblemDetails with `code` for all API errors; (3) `TotalTimeoutMs` = 10 s; (4) transparency note about the resilience library's duration measurement in `DECISIONS.md`, with no `CLAUDE.md` exception. Additions requested at approval are marked "(added at approval)" below.
**Covers:** Plan 001 step 4.
**Related:** `DECISIONS.md` Decision 3 (provider, validation, testing approach), assumptions A3 and A4; `docs/spikes/001-time-provider-responses.md`

**Outcome (2026-11-16):** Implemented and verified (see the `DECISIONS.md` verification table). Deviations from this plan:

- An extra first commit records the approval and the decisions, as in step 3, so there are six commits instead of five.
- The SQL Server test fixture changed from an assembly fixture to a collection fixture. xUnit v3 creates assembly fixtures for every run, so the time tests would otherwise have started a container and needed Docker.
- The parser tests call `TimeApiResponseParser` directly for the Zurich, floor and format cases. The provider tests through the stub cover attempt counts with representative invalid bodies.
- Added tests: `429` with `Retry-After: 1 h` does not extend the wait; the attempt count follows `MaxAttempts` (1 and 5).
- The guard test also checks that `BannedSymbols.txt` and the project setup were not weakened.

## 1. Components (folder `src/Backend/TimeClock.Api/Time`)

| File | Responsibility |
|---|---|
| `IAuthoritativeTimeProvider.cs` | `Task<DateTime> GetCurrentUtcAsync(CancellationToken)`. Returns a UTC instant (`DateTimeKind.Utc`), floored to whole milliseconds, or throws `TimeServiceUnavailableException`. Never returns a fallback value. |
| `TimeApiIoTimeProvider.cs` | Typed `HttpClient` implementation: `GET api/v1/time/current/zone?timezone=Europe/Zurich`, then validation and flooring. |
| `TimeApiResponseParser.cs` | Pure function from the response body to a validated `DateTimeOffset`, or a validation failure with a reason. No I/O, so the validation rules are easy to test. |
| `TimeApiOptions.cs` | Configuration (section 2), validated at startup. |
| `TimeServiceUnavailableException.cs` | Single failure type. Carries a reason (`Timeout`, `HttpError`, `InvalidResponse`) for logging only. |
| `TimeServiceUnavailableExceptionHandler.cs` | ASP.NET Core `IExceptionHandler` that maps the exception to `503` (section 4). |
| `TimeServiceCollectionExtensions.cs` | `AddAuthoritativeTime(configuration)`: registers the options, the typed client and the resilience pipeline. `Program.cs` and the tests use the same method, so the tests exercise the real pipeline. |

`ZurichTimeZone` (already present) supplies the rules for check 6. The time zone `Europe/Zurich` is a code constant, not a configuration value, because the validation and the business rules depend on it (assumption A2).

The provider is registered in DI but not called by any endpoint until step 5.

## 2. Retry and timeout policy

**Library: `Microsoft.Extensions.Http.Resilience`** (Polly v8 under the hood), with a custom pipeline added through `AddResilienceHandler("time-api", …)`. This is assumption A4.

| Option | Assessment |
|---|---|
| Hand-written retry loop | Easy to get wrong (timeouts versus cancellation, jitter, disposing responses); more code to test. |
| `Microsoft.Extensions.Http.Polly` | Deprecated in favor of `Microsoft.Extensions.Http.Resilience`. |
| `AddStandardResilienceHandler()` | Adds a circuit breaker, a rate limiter and defaults (for example a 30 s total timeout) that we would mostly have to override or explain. |
| **`AddResilienceHandler` with an explicit pipeline (chosen)** | Microsoft-supported, integrates with `IHttpClientFactory`, and contains only the strategies we need. |

Pipeline, from outer to inner:

1. **Total timeout**: an upper bound on the whole call, including delays.
2. **Retry**: exponential backoff with jitter. It retries only transient failures: `HttpRequestException` (connection failure), an attempt timeout, `5xx`, `408` and `429`. This is Microsoft's standard transient predicate; `408` is in addition to the list in Decision 3 and is a transient timeout by definition. `Retry-After` headers are ignored, so a `429` cannot stretch the wait beyond the configured budget.
3. **Attempt timeout**: for each HTTP attempt.

Any other `4xx` and any validation failure are **not** retried. A validation failure happens after the response is read, outside the retry predicate.

Configuration (`appsettings.json`, section `TimeApi`), with A3 values:

| Key | Default | Validation |
|---|---|---|
| `BaseUrl` | `https://timeapi.io/` | Absolute HTTPS URL |
| `AttemptTimeoutMs` | `3000` | 100 to 10000 |
| `MaxAttempts` | `3` (the first attempt plus 2 retries) | 1 to 5 |
| `BaseDelayMs` | `200` | 0 to 2000 |
| `TotalTimeoutMs` | `10000` | Greater than or equal to `AttemptTimeoutMs` |

`TotalTimeoutMs` is new; A3 does not mention it (see section 8). With the defaults, the worst case is about 9.6 s (3 × 3 s plus delays), so the user waits at most 10 s. Options are validated with `ValidateOnStart`, so invalid configuration stops startup.

**Clock use inside the library.** Polly measures elapsed time for timeouts and delays, using `TimeProvider.System` internally. This produces no timestamp, is not called from our code, and is invisible to the enforcement in section 6. It is stated in `DECISIONS.md` for transparency (section 8).

## 3. Response validation and flooring

The six checks from Decision 3, in `TimeApiResponseParser`:

1. Status `2xx`. Error bodies are never read.
2. Valid JSON containing `date_time`, `timezone` and `utc_offset_seconds`.
3. `timezone` equals `Europe/Zurich` (ordinal comparison).
4. `date_time` is parsed with `DateTimeOffset.TryParseExact` and an invariant format that **requires** an offset (`yyyy-MM-ddTHH:mm:ss.FFFFFFFzzz`). `DateTimeOffset.Parse` is not used, because for input without an offset it silently assumes the server's local time zone.
5. The parsed offset equals `utc_offset_seconds`.
6. The parsed offset equals `ZurichTimeZone.GetUtcOffset(parsed.UtcDateTime)`, the Zurich rules for that instant.

Then: `utc = parsed.UtcDateTime`, floored to whole milliseconds with `ticks - ticks % TimeSpan.TicksPerMillisecond`, returned with `DateTimeKind.Utc`. Example: `14:52:05.853685+01:00` becomes `13:52:05.853Z`, and `…:59.999999` becomes `…:59.999`, never the next second.

Logging: each failure is logged at `Warning` with its reason (timeout, HTTP status, or the failed check). Response bodies are logged only for validation failures, truncated, because they contain no personal data.

## 4. Failure response: `503` with a stable code

`TimeServiceUnavailableExceptionHandler` turns the exception into:

```
HTTP/1.1 503 Service Unavailable
Content-Type: application/problem+json

{ "type": "...", "title": "Time service unavailable", "status": 503,
  "detail": "The official time could not be obtained. Nothing was recorded. Please try again.",
  "code": "TIME_SERVICE_UNAVAILABLE" }
```

ProblemDetails (RFC 9457) with a `code` extension. This settles the error *shape* from open item 5 (section 8). No internal details (reason, URL, HTTP status) reach the client.

## 5. Tests (no real network)

- The stub `HttpMessageHandler` is the **primary** handler under the real resilience pipeline, registered through `AddAuthoritativeTime` and `ConfigurePrimaryHttpMessageHandler`. The stub plays a scripted sequence per attempt (a response, an exception, or "hang until cancelled") and counts attempts.
- Base URL in tests: `https://timeapi.invalid/`. The `.invalid` domain never resolves, so a request that bypassed the stub would fail.
- Short real timings in tests instead of a fake clock: attempt timeout 250 ms, generous enough to avoid flaky tests (added at approval: 200 to 300 ms), and a base delay of 1 ms. A "timeout" is a stub that never answers, so the tests are deterministic without test hooks in production code.
- These are unit tests. They need no Docker and no database.

Scenarios. Each asserts the result or exception and the **attempt count**:

| Area | Cases |
|---|---|
| Success | The real captured response from `docs/spikes/001-time-provider-responses.md` gives `2026-11-16T14:20:18.486Z`, kind `Utc`. |
| Timeout | Every attempt hangs: 3 attempts, then unavailable. One hang and then success: 2 attempts, then success. |
| Transient HTTP | `500`, `502`, `503`, `504`, `408`, `429`, each for every attempt: 3 attempts, then unavailable. Connection failure (`HttpRequestException`): retried. `503` and then success: succeeds. |
| Non-transient HTTP | `400`, `401`, `404`: 1 attempt, then unavailable. |
| Invalid response (1 attempt each) | Malformed JSON; each required field missing; `date_time` unparseable; `date_time` without offset; `timezone` other than `Europe/Zurich`; offset differs from `utc_offset_seconds`. |
| Zurich rules, spring forward 2026-03-29 01:00 UTC | `01:59:59.999+01:00` accepted. The same instant labelled `02:59:59.999+02:00` rejected. `03:00:00+02:00` accepted. The same instant labelled `02:00:00+01:00` rejected. `utc_offset_seconds` always matches the stated offset, so check 6 (not check 5) is what rejects. |
| Zurich rules, fall back 2026-10-25 01:00 UTC | `02:59:59.999+02:00` accepted. The same instant labelled `01:59:59.999+01:00` rejected. `02:00:00+01:00` accepted. The same instant labelled `03:00:00+02:00` rejected. **Ambiguous hour:** `02:30:00+02:00` and `02:30:00+01:00` both accepted and give two different instants (`00:30Z` and `01:30Z`). |
| Floor | `.853685` gives `.853`; `.999999` gives `.999`, same second; `.000` unchanged. |
| Parsing (added at approval) | `date_time` with no fraction digits (`2026-11-16T15:20:18+01:00`) accepted; with 7 fraction digits (`.4865301`) accepted and floored; fields of the wrong JSON type (`date_time` as a number, `timezone` as a number, `utc_offset_seconds` as a string or a non-integer number) rejected with 1 attempt. |
| Live smoke test (added at approval) | One test calls the real TimeAPI.io through the production registration and settings. It is marked `Explicit`, so it runs only on explicit request (`--explicit only`) and never in the normal test run. Its result is recorded in the `DECISIONS.md` verification table. |
| 503 mapping | The handler returns `503`, `application/problem+json`, `code = TIME_SERVICE_UNAVAILABLE`, and no internal details. |
| Total timeout | With a total timeout shorter than the attempts, the call ends unavailable within the budget. |

## 6. Automatic enforcement of the local-clock ban (developer decides)

The goal is that the build or the tests fail when backend code uses `DateTime.Now`, `DateTime.UtcNow`, `DateTime.Today`, `DateTimeOffset.Now`, `DateTimeOffset.UtcNow`, `TimeProvider.System` or `Stopwatch` (all listed in `CLAUDE.md` rule 1).

| Option | How it works | Pros | Cons |
|---|---|---|---|
| **A. `Microsoft.CodeAnalysis.BannedApiAnalyzers`** | `BannedSymbols.txt` in the API project lists the symbols; rule `RS0030` set to `error` in `.editorconfig`. | Compile time; semantic, so it catches `using static`, aliases and `var`; shown in the IDE; no false positives from comments or strings; no runtime cost. | Covers C# symbols only: not SQL text (for example `GETUTCDATE()` in a raw string) and not the frontend. Covers the whole API project, not only "recording code". That is stricter, and the JWT exception (step 5) needs a suppression. Suppressions are easy to add, so they need a guard. |
| **B. Test that scans source files** | A test reads `src/**/*.cs` (and optionally `*.ts`/`*.tsx`) and fails on regex matches. | One mechanism for C#, SQL strings and TypeScript; easy to understand. | Text-based: misses `using static System.DateTime; … Now`, aliases and indirect calls; false positives in comments and strings; runs only with the tests, not in the IDE or at build time. |
| **C. A for C# + ESLint for the frontend (step 6) + existing model test for database defaults** | Each layer is guarded by its own native tool. | Strongest coverage with standard tools; no hand-written parsing. | Three mechanisms to explain; the frontend part only starts in step 6. |

What already exists, regardless of the choice: `Time_columns_are_datetime2_3_without_database_default` guards database defaults (plan 003).

**Marking the allowed exceptions** (JWT lifetime, logging/diagnostics, tests):

- **A or C:** a scoped `#pragma warning disable RS0030` / `restore` around the single line, with a mandatory marker comment: `// CLAUDE.md rule 1 exception: JWT lifetime (authentication, not attendance)`. A small guard test scans for `RS0030` suppressions and fails if any lacks the marker or uses a category outside the allowed list. The test project does not reference the analyzer, because tests are an allowed exception (they use fixed values anyway).
- **B:** an inline marker on the same line, for example `// clock-allowed: jwt-lifetime`. The scanning test skips marked lines whose category is in the allowed list.

**Proof that the guard works:** a mutation check like in step 3. Temporarily add `DateTime.UtcNow` in `Time/`, show that the build (A, C) or the test (B) fails, then revert. The output goes into the verification table.

**Recommendation:** C. For this step only its backend part (A) is implemented; the ESLint rule is added in step 6 with the first frontend time code. A note for step 6: showing the running duration of an active shift in the UI needs the browser clock for display. That will need an explicit, display-only exception there, never sent to the server.

## 7. Planned commits

1. Time provider, parser, options and registration, with the validation, Zurich-rule and floor tests.
2. Resilience pipeline, with the timeout, retry and non-retry tests.
3. `503` mapping, with its test.
4. Local-clock enforcement (the chosen option), with the mutation check.
5. `DECISIONS.md` (verification table, the decisions from section 8), `CLAUDE.md` commands, log entry.

## 8. Decisions needed

1. **Enforcement:** A, B or C (recommended: C, backend part now).
2. **Error shape:** ProblemDetails with a `code` extension for all API errors. This partially resolves open item 5; `404` versus `409` stays open for step 5.
3. **`TotalTimeoutMs` = 10 s** as an addition to A3.
4. **Transparency note in `DECISIONS.md`:** the resilience library measures elapsed time with the system clock for timeouts and delays. This is not a timestamp and is not in our code. Confirm that this is acceptable and needs no `CLAUDE.md` exception.
