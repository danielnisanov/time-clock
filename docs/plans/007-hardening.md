# Plan 007: Hardening and closing open decisions

**Date:** 2026-11-17
**Status:** Approved on 2026-11-17, including no username trimming and no client-disconnect test. Additions from the developer:
- The disconnect, database-failure-after-time-call and deleted-employee cases are documented as "by design / by code reading, not covered by a test", never as "verified".
- The far-future time scenario is a Known limitation with the manual database recovery.
- Open item 20: the developer updated Node with winget (`OpenJS.NodeJS.22`) to v22.23.5 and checked it: `npm ci` without `EBADENGINE`, `npm test` 120 of 120, `npm audit` unchanged (7 moderate, `minimatch`). The range is declared in `engines` and the README.
**Covers:** Plan 001 step 7.

**Outcome (2026-11-17):** Implemented in the commit sequence of section 10 and verified (see the `DECISIONS.md` verification table and the red-green evidence for three guards). Backend: 151 passed, 1 explicit (152 total). Frontend on Node 22.23.5: 120 of 120. Deviations from this plan:
- The ESLint rule bans not only `dangerouslySetInnerHTML` but also assignments to `innerHTML`/`outerHTML` and `insertAdjacentHTML`, because Decision 13 listed `innerHTML` as a mitigation too.
- The expected `500` for the overflow red run happened as predicted (`page=2147483647`). The red run also showed `page=1000001` returning `200`.
- The trailing-space assumption was confirmed by the test: trailing spaces log in; a leading space or tab does not.
- `npm install --package-lock-only` added the `engines` field to the root entry of `package-lock.json`. No package versions changed.
- The 431 check needed `curl -H @file`, because Windows limits the command line to about 32 KB.
**Related:** `CLAUDE.md` (all hard rules, the end-of-step consistency rule); `DECISIONS.md` Decisions 1 to 3 and 9 to 14, open items 6 to 8, Known limitations, Out of scope; plans 001 to 006.

## 1. Goal

Close the remaining open decisions, check the documented and undocumented edge cases against the code and the tests, add tests only where a gap matters, and fix the Node version question. No new features.

## 2. Scope

In scope:

- Closing open items 6, 7 and 8 (part A).
- The edge-case review (section 4) and the few tests it justifies (section 5).
- Dependency audits (NuGet and npm), reported; no version changes without approval.
- Two cleanups: the empty `Controllers` folder, and the minimum Node version.
- Docs, the consistency scan and the log.

Out of scope: any new feature (no elapsed-time action, no long-shift warning, no clock comparison); rate limiting or lockout; a CSP; refresh tokens; dependency upgrades; changes to the API contract or the UI behavior. Final README and the clean-machine run-through are step 8.

## 3. Part A: open items (decisions made by the developer)

| # | Decision | Recorded as |
|---|---|---|
| 6 | Do not compare the API time with the server clock, not even as a log-only signal. | Moved to Future improvements with the reason: it puts a local clock read next to the most important rule for little benefit. |
| 7 | No warning for very long open shifts. | Closed. The UI has no clock, and the server cannot know the elapsed time without a fresh authoritative time. Linked to the "on-demand elapsed time" future improvement, which would make such a warning possible. |
| 8 | Testing scope. | Backend part closed, with pointers to the existing tests (sequence: `ClockInTests`/`ClockOutTests`; concurrency: `Concurrent_clock_*`; DST: `ShiftReadTests.Zurich_display_and_duration_are_derived_from_utc` plus the new endpoint tests in section 5; time API failure modes: `TimeProviderResilienceTests`, `TimeApiResponseParserTests`, `TimeApiIoTimeProviderTests`). The frontend part is already decided in Decision 14 (2026-11-17), and `DECISIONS.md` will say so in the item itself. |

**A challenge to item 6, for the record (the decision stands):** the review found one case where a clock comparison would have helped. If the provider ever returns a time far in the **future** that still passes validation, that value is recorded. Every later punch of that employee is then rejected with `503 TIME_NOT_PLAUSIBLE` until real time passes it, and recovery needs a manual database correction. A log-only comparison would only have *detected* this. It would not have prevented it, and preventing it would mean letting the local clock influence the stored value, which rule 1 forbids. So I agree with not implementing item 6. I propose recording this failure mode as a known limitation and mentioning it in the Future improvements entry.

## 4. Edge-case review

### 4.1 Documented edge cases (Decisions 1 to 3, 11, 12, Known limitations)

| Scenario | Current behavior | Covered by | Proposal |
|---|---|---|---|
| Double clock-in (race) | One `200`, others `409 SHIFT_ALREADY_ACTIVE`, one row | `ClockInTests.Concurrent_clock_ins_create_exactly_one_shift`, `ShiftConstraintTests.Second_active_shift_for_same_employee_is_rejected_by_database` | None |
| Clock-out without an open shift | `409 NO_ACTIVE_SHIFT`, no change | `ClockOutTests.Clock_out_without_an_active_shift_is_409_no_active_shift` | None |
| Double clock-out (race) | One `200`, others `409`, closed once | `ClockOutTests.Concurrent_clock_outs_close_the_shift_exactly_once` | None |
| Shift crossing midnight | One row; duration from UTC | `ShiftReadTests.Zurich_display_and_duration_are_derived_from_utc` (two midnight rows) | Add a row that crosses midnight **and** a DST change (section 5) |
| DST spring forward / fall back (display, duration) | Correct offsets; duration from UTC | Same theory (rows inserted directly into the database) | Add endpoint-level punches through the fall-back hour (section 5) |
| Forgotten clock-out | Stays open; only "Clocked in since …"; no auto-close | `ShiftReadTests.Current_returns_the_active_shift_without_duration`; frontend `StatusPanel` "active shift … no duration" | None |
| Clock-out earlier than clock-in | `503 TIME_NOT_PLAUSIBLE`, shift open; database check as backstop | `ClockOutTests.Clock_out_earlier_than_the_clock_in_is_503_time_not_plausible`, `ShiftConstraintTests.Clock_out_before_clock_in_is_rejected_by_database` | None |
| Clock-in earlier than the latest punch | `503 TIME_NOT_PLAUSIBLE`, nothing written; equal times allowed | `ClockInTests.Clock_in_earlier_than_the_latest_clock_out_is_503_time_not_plausible`, `…_at_exactly_the_latest_clock_out_is_allowed` | Add the fall-back case where the *wall time* goes backwards but UTC does not (section 5) |
| Time API timeout, connection failure, `5xx`, `408`, `429` | Retried within budget, then `503` | `TimeProviderResilienceTests` (all) | None |
| Other `4xx` | Not retried, `503` | `TimeApiIoTimeProviderTests.Non_transient_http_error_is_not_retried`, `TimeProviderResilienceTests.Non_transient_http_error_is_not_retried` | None |
| Invalid body (JSON, fields, zone, offset, offset vs Zurich rules) | Not retried, `503` | `TimeApiResponseParserTests` (all), `TimeApiIoTimeProviderTests.Invalid_response_is_rejected_after_one_attempt` | None |
| Retry budget exhausted | `503 TIME_SERVICE_UNAVAILABLE`, nothing written | `TimeProviderResilienceTests.*exhausts*`, `ClockInTests.Time_service_failure_is_503_and_writes_nothing`, `ClockOutTests.Time_service_failure_is_503_and_leaves_the_shift_open` | None |
| Local time without an offset | Rejected | `TimeApiResponseParserTests.Date_time_without_offset_is_rejected` | None |
| Time obtained, then the database write fails | Exception, `500 INTERNAL_ERROR`, transaction not committed; frontend treats it as "outcome unknown" and refreshes (open item 19) | No backend test (would need fault injection); frontend: `StatusPanel` "outcome unknown" tests | No test; the single-statement write is atomic |
| Expired, malformed, tampered, wrongly signed, `alg: none`, wrong issuer/audience token | `401 UNAUTHENTICATED`, no error details | `AuthenticationTests.Invalid_token_is_rejected_with_401` (8 kinds) | Add a non-Bearer scheme and a very large token (section 5) |
| Token of a deleted employee | `401` | `AuthenticationTests.Token_of_a_deleted_employee_is_rejected_with_401` | None |
| Employee id or time in body or query | Ignored | `ClockInTests.Employee_id_and_timestamp_in_the_body_are_ignored`, `ClockOutTests.Timestamp_in_the_body_is_ignored`, isolation tests | None |
| Unknown user vs wrong password | Identical `401` bodies; timing approximate | `LoginTests.Wrong_password_and_unknown_user_get_identical_responses` | None (timing not measured, documented) |
| Username case | Case-insensitive (SQL Server collation) | `LoginTests.Username_lookup_is_case_insensitive` | See 4.2 for spaces |
| Repeated failed logins | No lockout | No test | Known limitation, unchanged |
| Signing key missing or short outside Development | Startup fails | `SigningKeyTests` | None |
| Passwords and tokens in logs | Never logged | `LoginTests.Passwords_and_tokens_never_reach_the_logs`; manual Compose log checks | None |
| Fallback policy | Only login and `/health` anonymous | `AuthenticationTests.Unmarked_endpoint_requires_authentication`, `Only_allowlisted_endpoints_are_anonymous` | None |
| Paging out of range | `400 VALIDATION_FAILED` for `page=0`, `pageSize=0`, `pageSize=101`, `page=abc` | `ShiftReadTests.Invalid_paging_is_400_validation_failed` | Add the upper bound (section 4.2) |
| Time API unavailable (limitation) | `503`, nothing written | See above | None |
| Development key changes on restart (limitation) | Tokens become invalid, `401`, UI returns to login | `SigningKeyTests.Development_without_a_key_starts_with_a_random_key_and_warns`; step 6 browser check | None |
| Token in `sessionStorage` readable by XSS (limitation) | Mitigations: React escaping, no HTML injection, no third-party scripts | No automated guard for "no `dangerouslySetInnerHTML`" | Add an ESLint ban (section 5), the cheapest guard for a stated mitigation |
| No revocation, no deactivation, no correction flow, no audit (limitations) | As documented | Not testable (no code) | None |

### 4.2 Scenarios not listed anywhere

| Scenario | Finding (from reading the code) | Proposal |
|---|---|---|
| **Client disconnects during a punch** | `RequestAborted` is passed to the time call and to EF Core. If the client disconnects during the time call, it is cancelled and nothing is written. If it disconnects during the write, the write is one statement (`INSERT`, or one conditional `UPDATE`), so it either commits completely or not at all. The client never sees the answer, and the UI already treats a lost response as "outcome unknown" with one status refresh (open item 19). | Document in Decision 12. **No test:** both outcomes are correct and atomic, so there is no invariant for a red-green to guard, and simulating a disconnect in the middle of the write is not reliable in `TestServer`. |
| **Punches through the autumn fall-back hour at the endpoint level** | Plausibility and the conditional update compare UTC values, so a wall time that goes backwards (for example `02:10+02:00`, then `02:05+01:00`) is allowed. Nothing tests this through the endpoints; the existing DST theory inserts rows directly. | **New test** (invariant: "plausibility uses UTC, not wall time"). Fake times through the endpoints: clock in at `2026-10-25T00:00Z` (`02:00+02:00`), clock out at `00:10Z` (`02:10+02:00`), clock in again at `01:05Z` (`02:05+01:00`, wall time earlier than the previous clock-out), clock out at `01:30Z` (`02:30+01:00`). All return `200` with the correct offsets and durations. **Red-green:** a mutation that compares Zurich wall times in the clock-in plausibility check gives `503`. |
| **Spring-forward gap** | Instants inside the gap do not exist in UTC, and a provider offset for a wall time in the gap fails check 6. Endpoint-level: clock in at `00:59:59Z` (`01:59:59+01:00`), clock out at `01:00:00Z` (`03:00:00+02:00`): duration 1 s. | Add as a case of the same new endpoint test. |
| **Shift crossing a DST change and midnight in one go** | Duration from UTC. | Add a row to the existing theory: `2026-10-24T20:00Z` (`22:00+02:00`) to `2026-10-25T06:00Z` (`07:00+01:00`) = 36000 s, while the wall-clock difference is 9 h. |
| **Very large page number** | `page` is limited to 1 to 1,000,000. With `pageSize` 100 the largest offset is about 10^8, which fits `int`. Without the upper bound, `(page - 1) * pageSize` overflows (for example `page=2147483647`). | **New test:** `page=1000000&pageSize=100` gives `200` with no items; `page=1000001` and `page=2147483647` give `400`. **Red-green:** without the upper bound, `2147483647` is not rejected (I expect a `500` from the overflowed `Skip`; the actual red output will be recorded). |
| **Username with surrounding spaces** | The API compares with SQL `=`, and SQL Server ignores **trailing** spaces in `=` comparisons (ANSI padding) but not leading ones. So `"anna.keller "` probably logs in and `" anna.keller"` does not. The frontend sends the field as typed. | **Pin the behavior with a test** (not an invariant, so no red-green) and document it. No trimming: it would be a behavior change for a cosmetic issue, and it cannot cause enumeration or a wrong identity because usernames are unique under the same collation. |
| **Very large or malformed `Authorization` header** | A non-Bearer scheme or garbage gives `401`. A token up to IdentityModel's limit (250 KB) is parsed and rejected. Kestrel rejects request headers over 32 KB in total with `431` **before** the app runs, so that response has no ProblemDetails `code`. `TestServer` does not apply Kestrel limits. | **New tests:** `Basic …` scheme, `Bearer` with an empty value, and a 20 KB random token all give `401 UNAUTHENTICATED`. **Manual check** against Compose with `curl`: a 40 KB header gives `431`. Document the `431` as an exception to Decision 10 (server-level rejection, no code). |
| **Time API returns a future time** | See section 3: it is recorded and then blocks later punches with `503 TIME_NOT_PLAUSIBLE`. | Known limitation (no code change). |
| **Employee deleted between token validation and the write** | A foreign-key error gives `500`; the UI says "outcome unknown". There is no admin function that deletes employees. | Document only. |

### 4.3 Dependency audits (run on 2026-11-17)

- `dotnet list TimeClock.sln package --vulnerable --include-transitive`: "no vulnerable packages" for `TimeClock.Api` and `TimeClock.Api.Tests` (source: nuget.org).
- `npm audit` (in `src/Frontend`): 7 moderate entries, all the known `minimatch` advisory through `typescript-eslint` (Decision 5). Unchanged since step 6. Nothing new.
- No version changes are proposed. Both commands are run again in phase 2 and the results recorded.

## 5. Tests to add

| Test | Kind | Red-green |
|---|---|---|
| `ClockInTests` or a new `DstPunchTests`: punches through the fall-back hour and across the spring-forward gap at the endpoint level (section 4.2) | Backend, real SQL Server, fake time | Yes: a wall-time plausibility mutation |
| `ShiftReadTests.Zurich_display_and_duration_are_derived_from_utc`: new row crossing DST and midnight | Backend | No (new data for an existing guard) |
| `ShiftReadTests`: page upper bound and overflow | Backend | Yes: upper bound removed |
| `LoginTests`: username with trailing and with leading spaces | Backend, pins behavior | No |
| `AuthenticationTests.Invalid_token_is_rejected_with_401`: `Basic` scheme, empty bearer value, 20 KB token | Backend | No (new cases for an existing guard) |
| ESLint: `dangerouslySetInnerHTML` banned (`no-restricted-syntax` on the JSX attribute) | Lint | Yes: add the attribute, lint fails; revert, lint passes |
| Manual: `curl` with a 40 KB `Authorization` header against Compose gives `431` | Manual | n/a |

`docker info` is checked before every backend test run; if it fails, work stops and no output is kept.

## 6. Part C: cleanups

**`Controllers/.gitkeep`:** the folder contains only `.gitkeep`. No code, project file or Dockerfile refers to the folder (the only match for "Controllers" is `AddControllers`/`MapControllers` in `Program.cs`, which do not depend on it). Removed in its own commit. Decision 4 already describes controllers living in their feature folders.

**Node version.** Checked on 2026-11-17 from the installed packages' `engines` fields:

| Needs | Packages |
|---|---|
| `^22.22.2 \|\| ^24.15.0 \|\| >=26` | `jsdom` 31.0.1, `w3c-xmlserializer` 6.0.0 (tests only) |
| `>=22.19` | `undici` 8.12.4 (through jsdom, tests only) |
| `^22.12`–`^22.14` or `>=24` | `vite`, `vitest`, `eslint`, `data-urls`, `whatwg-url` and others |

The developer's machine has Node 22.15.1: `npm ci` printed 15 `EBADENGINE` warnings, and `npm test` (120/120), `npm run lint` and `npm run build` passed anyway.

**Proposal:** declare `"engines": { "node": "^22.22.2 || ^24.15.0 || >=26" }` in `package.json`. That is the strictest range in the lockfile, so `npm ci` gives no warnings on a supported version. Put "Node.js 22.22.2 or later (22.x), or 24.15 or later" in the README prerequisites and record the decision in `DECISIONS.md`. Do not set `engine-strict`, so an older Node still installs with warnings, as it does today.

- **Alternative:** pin `jsdom` to an older major with a lower Node requirement. This changes versions, saves nothing for anyone running it (other packages still need 22.12 or later), and needs approval. Not recommended.
- **What will be verified on which version:** everything so far ran on 22.15.1, below the proposed minimum. To verify on a supported version, Node on this machine has to be updated (open item 20). After the update I will rerun `npm ci` (expecting no `EBADENGINE`), lint, build and tests, and record both versions honestly. Without the update, `DECISIONS.md` will say: "declared minimum 22.22.2; verified only on 22.15.1, with warnings".

## 7. Documentation in the same change

- `DECISIONS.md`:
  - Open items 6 and 7 closed (6 moved to Future improvements with the reason and the future-time note), 8 closed with pointers, 20 resolved.
  - Decision 10: the `431` exception.
  - Decision 12: the client-disconnect behavior.
  - Decision 5 or 14: the Node minimum.
  - Known limitations: a future-dated provider time; trailing-space usernames.
  - Verification table only with evidence; the red-green table for step 7.
- `CLAUDE.md` Commands: only commands that were run (the two audit commands are already run).
- `README.md`: Node prerequisite.
- End-of-step consistency scan of `DECISIONS.md`, with the fixes listed in the report.
- `docs/claude-code-log.md`: entry stating who caught what.

## 8. Risks

| Risk | Mitigation |
|---|---|
| The trailing-space assumption is wrong | The test records what SQL Server actually does; the docs follow the test, not the assumption |
| The overflow red run does not give `500` | The actual output is recorded, whatever it is |
| The Node update on the developer's machine breaks something | Rerun the full frontend checks on the new version before recording it |
| Scope creep in a hardening step | Only tests and docs, plus one lint rule; no behavior changes |

## 9. Open items (also added to `DECISIONS.md`)

| # | Question | Proposal |
|---|---|---|
| 20 | Node on the developer's machine is 22.15.1, below what the lockfile needs (22.22.2 or later on the 22 line) | Declare `^22.22.2 \|\| ^24.15.0 \|\| >=26` and update Node on this machine (the developer does it, or approves `winget upgrade OpenJS.NodeJS.LTS`), then rerun the frontend checks. Alternative: keep 22.15.1 and record "verified only below the declared minimum". |

Everything else in this plan follows decisions already made. Two calls are mine, and you can reverse either: no trimming of usernames, and no disconnect test.

## 10. Commit sequence (after approval)

1. `Approve plan 007 and close open items 6 to 8`
2. `Remove empty Controllers folder`
3. `Test punches through the DST transitions at the endpoints` (red-green)
4. `Test paging upper bound and authorization header edge cases` (red-green for the upper bound)
5. `Pin login behavior for usernames with surrounding spaces`
6. `Ban dangerouslySetInnerHTML with ESLint` (red-green)
7. `Declare the minimum Node version`
8. `Record step 7 verification, commands and log`
