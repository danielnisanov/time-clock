# Claude Code log

Purpose: show how Claude Code was used on this project, where it helped, and where the developer had to correct or redirect it. Entries are added as work happens, not reconstructed afterwards. Corrections are recorded only when they actually occurred.

## Format

Each entry: date, task, what Claude Code did, what the developer decided or corrected, and the outcome.

## Entries

### 2026-11-16: Assignment analysis and decision documentation

- **Task:** Analyze the assignment, identify requirements, hidden requirements and edge cases, then document the key decisions before writing any code.
- **What Claude Code did:** Proposed an analysis of the assignment, including the time-source constraint as the central problem and a list of candidate edge cases. Proposed three questions that shape the architecture: authentication, data model, failure policy. After the decisions were made, drafted `DECISIONS.md`, `CLAUDE.md` and `docs/plans/001-architecture-and-delivery-plan.md` in English.
- **What the developer decided:** Basic JWT with seeded users and no roles; one row per shift in `Shifts` (UTC, active means `ClockOutUtc IS NULL`, DB-enforced single active shift); bounded retries with fail-closed behavior and no local clock fallback. English for all project artifacts, Hebrew for conversation. No implementation until the documentation is reviewed.
- **Corrections needed:** None so far.
- **Notes:** Nothing is implemented or verified yet. The time API provider is still open and requires a spike against the real APIs.

### 2026-11-16: Time provider spike (plan step 1)

- **Task:** Evaluate 2-3 time API providers against the criteria in `DECISIONS.md` and recommend one, without writing code.
- **What Claude Code did:** Called TimeAPI.io (v1 and legacy endpoints), WorldTimeAPI and Time.now with `curl`, about a dozen requests each, and checked status, latency, response fields, offset handling and the error response for an unknown zone. Found that the TimeAPI.io legacy endpoint returns local time without an offset (ambiguous during fall-back), that TimeAPI.io error bodies do not match its OpenAPI document, and that WorldTimeAPI was unreachable from the test network. Recommended TimeAPI.io v1, with validation that `timezone` is `Europe/Zurich` and that the offset in `date_time` matches `utc_offset_seconds`.
- **What the developer decided or added:** Approved TimeAPI.io v1 as the single provider. No secondary provider in the MVP; record it as a future improvement and the single-provider dependency as a known limitation. Added two requirements that the recommendation did not cover: (1) validate the offset against the `Europe/Zurich` time zone rules for the received instant, including DST transitions, because the proposed check only compared two fields of the same response with each other; (2) plan automated tests with mocked HTTP responses for timeout, HTTP errors, invalid JSON and retry exhaustion.
- **Outcome:** `DECISIONS.md` and plan 001 updated. At the developer's suggestion, real TimeAPI.io responses were saved as evidence in `docs/spikes/001-time-provider-responses.md` (Time.now responses excluded because they contain the caller's IP address). Provider response format checked manually only; nothing implemented or tested in code.

### 2026-11-16: Solution scaffold (plan 001 step 2, plan 002)

- **Task:** Check the local toolchain, plan the scaffold, then create the backend, Docker Compose and frontend skeletons, verify them, and stop before step 3.
- **What Claude Code did:** Found that only the .NET 8 SDK was installed and that .NET 8 support had ended on 2026-11-10; recommended .NET 10. Wrote plan 002 with the options for Controllers or Minimal APIs and one or several projects. Scaffolded the backend (removed the template sample that used `DateTime.Now`), pinned EF Core to 10.0.x after the latest version (11.0) failed to install on net10.0, wrote the Compose setup and the frontend, and verified each part (see the `DECISIONS.md` verification table). While the Docker engine was unavailable, committed the frontend first and held back the Compose commit until it was verified. Diagnosed a host connection failure: `localhost` resolved to IPv6 while the container port is bound to IPv4 only; switched host connection strings to `127.0.0.1`.
- **What the developer decided or corrected:**
  - Requested the plan to show alternatives and drawbacks for the API style and project structure instead of a single proposal, to create the test project in step 3 with the first database constraint test, to add `global.json`, and to explain how a reviewer runs the project without `user-secrets`.
  - Chose Controllers, one project (splitting documented as the next step), a marked dev-only password in `.env.example` with a matching update to `CLAUDE.md` rule 2, and the API in Compose with a Debian-based image or explicit `tzdata` plus a fail-fast `Europe/Zurich` check.
  - **Correction:** Claude Code stated that Microsoft publishes .NET 10 images only on Ubuntu and Alpine. The developer asked for the source. A full check of the MCR tag lists and the official dotnet-docker tag listing showed the claim was incomplete: Azure Linux 3.0 images also exist (the original tag filter excluded them), and Debian `trixie` images existed only for .NET 10 previews 1 to 5. The core conclusion (no Debian GA image) held. The reasoning, with sources, is now in `DECISIONS.md` Decision 6, and the Dockerfile comment was corrected (the base image already includes `tzdata`).
- **Outcome:** Four scaffold commits. Builds, startup checks, Compose, the database connection, the frontend and the proxy were verified manually. No automated tests exist yet; no schema, authentication or attendance logic.

### 2026-11-16: Data model, migration and first tests (plan 001 step 3, plan 003)

- **Task:** Plan and implement the entities, the migration with the database invariants, the Development-only migration and seed, and the test project, with a red-green run of the first database test.
- **What Claude Code did:** Wrote plan 003 with options for time precision, seeding and `IsActive`. Implemented the model and the migration. Ran the first test red (migration without the filtered index) and then green, and added the remaining constraint and model tests. Verified the Compose flow from an empty volume, the Production path (no migration) and the explicit `dotnet ef database update` path (no seed).
- **What the developer decided or corrected:**
  - Chose `datetime2(3)` with **floor** truncation (not rounding), a narrow second exception in `CLAUDE.md` rule 2 for demo passwords, and no `IsActive`.
  - Required red and green outputs as evidence in `DECISIONS.md`, and a `docker info` check before every test run, with no evidence kept if Docker is unavailable.
- **Invalid evidence, discarded:** the first "red" run did not fail on the assertion. Testcontainers threw `DockerUnavailableException` because the Docker engine was returning `500 Internal Server Error`, so no database was ever reached. The run was not recorded as evidence. The valid red run (assertion `No exception was thrown`) was made after Docker Desktop was restarted and `docker info` worked.
- **Recurring problem:** the Docker Desktop Linux engine stopped responding with `500` twice in one day, once in step 2 and once in step 3, each time after working earlier in the session. Each time the work stopped until the developer restarted Docker Desktop; the second time it was also updated. A Troubleshooting section was added to the README.
- **Other issues found during the step:**
  - The first version of the model test checked `GetDefaultValue()`, which returns `DateTime.MinValue` for non-nullable properties even without a configured default, so the test failed for the wrong reason. It was changed to check the relational annotations, and a temporary `GETUTCDATE()` default confirmed that the test now catches the real problem.
  - The .NET 10 SDK rejected VSTest with xUnit v3; switched to Microsoft.Testing.Platform in `global.json`.
  - A combined shell command was blocked by a Claude Code safety check (a `docker run --rm` in the same command as a `sh -c` script). It was not run, and was split into simple commands.
- **Outcome:** 5 tests pass. The data model, migration, Development-only migration and seed are verified. No authentication, time provider or attendance endpoints yet.

### 2026-11-16: Time provider (plan 001 step 4, plan 004)

- **Task:** Implement `IAuthoritativeTimeProvider` against TimeAPI.io with validation, flooring, retries and timeouts, a 503 mapping, and automatic enforcement of the local-clock ban.
- **What Claude Code did:** Wrote plan 004 with options for the retry library and the enforcement mechanism. Implemented the provider, a pure response parser, the resilience pipeline, the exception handler and the analyzer setup. Wrote stub-based tests through the production registration, an explicit live smoke test, and guard tests. Ran mutation checks for the enforcement.
- **What the developer decided or added:** Enforcement option C (analyzer now, ESLint in step 6); ProblemDetails with `code` for all errors; a 10 s total budget; a transparency note that separates duration measurement from recorded timestamps, with no `CLAUDE.md` exception. Added parse tests (no fraction digits, 7 digits, wrong JSON types), more generous test timings (200 to 300 ms), and an explicit-only live smoke test with its result as evidence.
- **Issues found during the step:**
  - The xUnit v3 assembly fixture from step 3 would have started SQL Server for every test run, including pure unit tests. Changed it to a collection fixture.
  - A large shell heredoc that wrote several source files failed on quoting before anything was written. The files were written individually instead.
  - The first smoke run passed but printed no value (`SendDiagnosticMessage` needs diagnostics enabled). Switched to the test output helper and reran to capture the instant as evidence.
- **Outcome:** 75 tests pass, plus 1 explicit live smoke test (passed when run explicitly). The build fails on any banned clock API (shown by mutation). No endpoints use the provider yet (step 5).

### 2026-11-16 to 2026-11-17: Authentication and shift endpoints (plan 001 step 5, plan 005)

- **Task:** Plan, then implement JWT authentication, login, and the four shift endpoints with ProblemDetails error codes, concurrency safety and the plausibility check, with tests and red-green evidence for five guards.
- **What Claude Code did:** Wrote plan 005 and raised six open items (10 to 15). Implemented the plan in eight commits. Ran red-green checks for the fallback policy, the clock-out conditional update, the clock-in conflict mapping, the plausibility check and the time-before-write order. Ran the full suite (134 passed, 1 explicit smoke test not run) and a manual end-to-end check in Docker Compose against the real time API.
- **What the developer decided:** Answers to open items 10 to 15 (random in-memory key in Development; OpenAPI stays protected; no running timer and no browser clock, only the Zurich clock-in time, with the alternatives recorded; `503 TIME_NOT_PLAUSIBLE` without a pre-check; per-request employee check; `200` for clock-in). Also required timing equalization to be documented as approximate.
- **Who caught what:**
  - **Caught by Claude Code (developer's assumption):** the step 5 request said the Development signing key would use "the dev-only mechanism already allowed by `CLAUDE.md` rule 2". Rule 2 has no such mechanism; its two exceptions are the SA password and the demo passwords, and it forbids other credentials. Claude Code raised this as open item 10 before implementation. The developer confirmed and chose a random in-memory key, which needs no rule 2 change.
  - **Caught by Claude Code during implementation (its own plan):** plan 005 said failed logins would log the username. While implementing, Claude Code changed this so the submitted username is not logged, because a password typed into the username field would reach the logs. A test covers the case; Decision 11 records the change.
  - **Caught by Claude Code during implementation:** with the fallback policy, unknown routes without a token return `401` instead of `404`. It was reported to the developer and documented as intended behavior.
  - **Not caught by a separate review:** no separate review was run for this step.
- **Interruption:** Docker Desktop was not running at the start of commit 2 (`docker info` failed with "pipe not found"). Work stopped, no output was kept as evidence, and it resumed after the developer started Docker.
- **Outcome:** 134 tests pass. All five guards are shown red without their protection and green with it. The API works end to end in Docker Compose. The frontend is not started (step 6; open item 2, token storage, is still open).

### 2026-11-17: Stale statements in DECISIONS.md after step 5

- **Task:** Update `DECISIONS.md` after step 5.
- **What Claude Code did:** While implementing step 5, Claude Code added the new decisions (10 to 12) and the verification evidence. It did not check the rest of `DECISIONS.md` against them, so stale statements were left behind. For example, the header still said nothing was implemented, and the Decision 2 edge cases contradicted Decisions 10 to 12 ("`409` or `404`" for clock-out without an open shift, and a "running duration" for an open shift).
- **What the developer decided or corrected:** The stale statements were found in a review done in a separate Claude chat, not by Claude Code itself, and the developer sent them to Claude Code as a list. Claude Code fixed every item on the list in commit `62e8126`. The developer also asked for a scan for other contradictions. That scan, by Claude Code, found six more groups of stale statements and fixed them in the same commit: Decision 1 (signing key source), Decision 3 (edge cases without exact error codes, and the "working name" label), Decision 4 (folder list, and `/health` anonymity still described as future), Decision 6 (JWT key note still in the future tense), Decision 10 (code introduction still in the future tense), and assumption A5. No verification status was changed.
- **Outcome:** Lesson recorded: a living document drifts away from the code. From now on, each step ends with a scan of `DECISIONS.md` for statements that the code or later decisions contradict (rule added to the `CLAUDE.md` working agreement).

### 2026-11-17: React UI (plan 001 step 6, plan 006)

- **Task:** Plan, then implement the login, status and history screens with no browser clock, the ESLint clock ban, frontend tests with red-green evidence, a check in a real browser, and the end-of-step consistency scan.
- **What Claude Code did:** Wrote plan 006 and raised open items 16 to 19. Checked the proxy question with evidence: `localhost` resolves to `::1` first, and only Node's IPv4 fallback made it work, so the proxy target became `127.0.0.1`. Implemented the plan in nine commits and ran red-green checks for six guards. Ran `npm ci`, lint, build and 120 frontend tests, and the backend suite (134 passed, 1 explicit). Drove headless Chrome through the DevTools protocol against the Compose API for the browser check.
- **What the developer decided:** sessionStorage for the token, with `try/catch` and logout. No browser clock, and expiry handled only by `401`. Zurich display. Punch rules. Error handling by `code`. The test scope. Approved open items 16 to 18 as proposed, and 19 with an addition: for punches, a `500` and a `502`, `503` or `504` without a code also mean "outcome unknown", with one status refresh and a test for it.
- **Who caught what:**
  - **Raised by Claude Code in the plan (challenges to the request):**
    - The requested ESLint rule (`Date.now()` and `new Date()` without arguments) misses `Date()` called as a function and aliases (open item 16).
    - A network failure on a punch does not mean "nothing was recorded" (open item 19).
    - A `401` on login must not be treated as an ended session.
  - **Added by the developer:** treating `500` and gateway errors without a code as "outcome unknown" on punches, with its own test. Claude Code's proposal had covered only network failures and unexpected responses.
  - **Found by Claude Code during implementation:** Vitest fails on Windows when the shell's directory has a lowercase drive letter (`c:\`, as in this session's shell). Diagnosed by comparing runs from `c:\` and `C:\`, and documented in the README and `CLAUDE.md`. The React hooks lint rule rejected the first status effect, which was restructured.
  - **Consistency scan (Claude Code, the new `CLAUDE.md` rule, first application):**
    - Fixed in `DECISIONS.md`: the header status, the Decision 5 proxy target (`localhost`), and the Decision 9 alternatives row ("arrives in step 6").
    - Fixed outside `DECISIONS.md`: the plan 001 status line ("No implementation started") and its open items line, the README status and "What to expect", and the `CLAUDE.md` stage and test command.
  - **Not caught by a separate review:** no separate review was run for this step.
- **Limits of the evidence:** the browser check was scripted in headless Chrome, not clicked by a person. The history already contained two shifts of `anna.keller` (12:37 and 12:43) that this check did not create.
- **Outcome:** 120 frontend tests and 134 backend tests pass. Six guards are shown red without their protection and green with it. The UI works end to end in a real browser against the real time API.

### 2026-11-17: Hardening and closing open decisions (plan 001 step 7, plan 007)

- **Task:** Close open items 6 to 8, review the documented and undocumented edge cases, add tests only where a gap matters, audit dependencies, settle the Node version, and remove the empty `Controllers` folder.
- **What Claude Code did:**
  - Wrote plan 007 with an edge-case table that maps every documented case to its test or to "no test".
  - Read the code for the undocumented cases and ran both audits (NuGet: none; npm: the known `minimatch` advisory only).
  - Implemented the plan in eight commits: endpoint DST tests, paging and header edge tests, a test that pins the username whitespace behavior, an ESLint HTML-injection ban, and the Node `engines` field.
  - Ran red-green checks for three guards, the full backend suite (151 passed, 1 explicit), and the frontend checks on Node 22.23.5.
  - Checked the `431` by hand against Compose.
- **What the developer decided:**
  - Open item 6: no clock comparison, moved to Future improvements.
  - Open item 7: no long-shift warning.
  - Open item 8: closed with pointers to the existing tests.
  - Accepted Claude Code's two calls: no username trimming and no disconnect test.
  - Required the disconnect, database-failure and deleted-employee cases to be worded as "by design / by code reading, not covered by a test", never "verified".
  - Updated Node personally (winget, 22.23.5) and verified `npm ci`, `npm test` and `npm audit` on it.
- **Who caught what:**
  - **Caught by the developer, with a separate Claude chat (not by Claude Code):** the `EBADENGINE` warnings on Node 22.15.1. The developer ran `npm ci` herself and showed the full output in a separate Claude chat, where the warnings were noticed. Claude Code had looked only at the last lines of its own `npm ci` output in step 6 (piped through `tail`), so it never saw the warnings, and it recorded the run as "passed". The developer raised the warnings in the step 7 request, which led to open item 20.
  - **Found by Claude Code in the review:**
    - The existing DST tests inserted rows straight into the database, so plausibility through the fall-back hour was untested at the endpoints.
    - Without the upper bound, `page=2147483647` overflows to a `500`. Shown by the red run.
    - SQL Server ignores trailing spaces in username comparisons. Confirmed by a test.
    - Kestrel's `431` has no `code`, now recorded as an exception to Decision 10.
    - A far-future provider time would block an employee's later punches. Raised as a limited challenge to open item 6; the developer kept the decision and had it recorded as a known limitation.
  - **Consistency scan (Claude Code):**
    - Fixed in `DECISIONS.md`: the header status, the "Open items (not yet decided)" heading now that all items are resolved, the step 5 test-count row, and the step 6 rows that did not name their Node version.
    - Fixed outside `DECISIONS.md`: the plan 001 status and open-items lines, the README status, and the `CLAUDE.md` stage.
  - **Not caught by a separate review:** no separate review was run for this step.
- **Outcome:** 152 backend tests (151 passed, 1 explicit) and 120 frontend tests pass. All open items are resolved. Step 8 (final README and run-through) remains.

### 2026-11-17: UI polish (plan 006b)

- **Task:** Make the frontend clear and professional: status card, readable times, login form, history layout, dark mode, responsiveness and accessibility. No change to decided behavior.
- **What Claude Code did:** Wrote plan 006b with a before/after table. Implemented it in six code commits:
  - Readable Zurich parts from the API string, with month names from a lookup table and no `Date` or `Intl`.
  - The CSS variables and dark mode.
  - The status card.
  - The login form.
  - The history layout.

  Reran the Zurich display red-green for the new format in three time zones. Checked 16 screens in headless Chrome at two widths and in two color schemes. Calculated the contrast ratios. Saved screenshots in `docs/images/`.
- **What the developer decided:**
  - Approved the plan, including the three points Claude Code raised:
    - Skip the daily grouping, because a day split across pages would give a wrong total.
    - Keep the decided error wording.
    - Use the new duration and minutes-only formats.
  - Added two requirements: update the recorded display decision (Decision 14, open item 17) and look for the old format in all documents; and rerun the Zurich display red-green for the new format.
- **Who caught what:**
  - **Raised by Claude Code in the plan:** grouping a paged history by day in the browser would show wrong daily totals. The developer accepted it, and it is now a future improvement for server-side totals.
  - **Raised by the developer:**
    - The display format was a recorded decision, and the old format appeared in several documents.
    - The step 6 red-green only proved the old format.
  - **A mistake by Claude Code, caught by itself:** commit `d90f3f6` was made after a full test run that showed `1 failed | 143 passed`. The command checked only that a summary line was printed, not that it said "passed", and the failing test name was not captured. 11 further full runs passed, so the failure was not reproduced and its cause is unknown (possibly a timing-sensitive test). From then on, a check script stopped on any failure before a commit.
  - **Found by Claude Code during the browser check:** headless Chrome throttles background tabs. The scripted check was fixed with `Page.bringToFront`. The interrupted run had left a demo account clocked in, and it was clocked out through the API.
  - **Not caught by a separate review:** no separate review was run.
- **Limits of the evidence:** the browser check was scripted, not done by a person, and the pending state was produced by holding the real request in the browser.
- **Outcome:** 149 frontend tests pass, lint and build pass, and the UI is checked at 1280 px and 360 px in light and dark mode.

### 2026-11-17: Investigation of the flaky frontend run

- **Task:** Investigate the one-off `1 failed | 143 passed` before commit `d90f3f6`. Run the frontend suite 30 times and the backend suite 5 times, find and fix the cause, with red-green evidence if it reproduces.
- **What Claude Code did:**
  - Ran the loops, saving every output outside the repository. The frontend failed in 7 of 30 runs; the backend passed 5 of 5.
  - Identified two causes:
    1. An app bug: an effect that ran after a deliberate logout found no token, and the app showed "Your session has ended". A late `401` after logout would do the same.
    2. A test race in the history reload test.
  - Wrote a deterministic test for the bug, which was red, then fixed `onUnauthorized` to end only an active session, which made it green. Made the history test wait for the reload.
  - Reran the suite: 30 of 30 passed.
- **What the developer decided or corrected:** The developer asked for the investigation after Claude Code's report of the unexplained failure, and expected a timing-sensitive wait as the likely cause. That expectation matched only the second cause. The first was a real user-facing bug: a misleading message after logout.
- **Who caught what:**
  - **The original failure:** Claude Code reported it, without a test name.
  - **The decision to investigate systematically:** the developer.
  - **Both causes:** found by Claude Code through the repeated runs.
  - Whether the original one-off failure was one of these two tests cannot be proven, because its output was not kept. These two are the only failures seen in 30 runs.
- **Outcome:** two fix commits (`2f36747`, `c19e193`). 150 frontend tests pass consistently, and the backend is stable over 5 runs. Nothing is recorded under Known limitations, because the cause was found and fixed.

### 2026-11-18: Final delivery (plan 001 step 8, plan 008)

- **Task:** Final README, a clean-clone run-through, retaken screenshots, repository hygiene (including the `.claude` folder), and the final documentation pass.
- **What Claude Code did:**
  - Wrote plan 008 after checks that found the `.claude` folder missing and no way to simulate a time API failure in Compose.
  - Added `.claude/settings.json` and the `TIME_API_BASE_URL` demo hook, and rewrote the README.
  - Ran the clean-clone run-through in PowerShell, following the README literally (including the manual verification script extracted from the README), plus 3 backend and 10 frontend runs on the clone.
  - Retook the screenshots from a demo session made through the app after `docker compose down -v`, and scanned the tree and history.
- **What the developer decided:** Approved open items 21 to 24 with additions:
  - The demo hook is documented as not a production setting.
  - The screenshots are labeled as a demo session.
  - The test-only throwaway values rule is written into `CLAUDE.md` rule 2 (approved by the developer) and into `DECISIONS.md`.
- **Who caught what:**
  - **Found by Claude Code (the developer's plan item "the .claude folder"):** the folder required by the assignment did not exist at all, although the first commit's `.gitignore` comment said to keep it.
  - **Claude Code's own mistake, found by its own hygiene scan:** since step 5, the `CLAUDE.md` Commands section contained the demo password in a `curl` line. Rule 2 allows demo passwords only in the seed and the README. Removed; the line now points to the README script.
  - **Claude Code's near-mistake, caught by itself before committing:**
    - The README first contained a `docker compose -p` command and a "port in use" description that had not been run, and claimed the script worked in PowerShell 7, which is not installed here.
    - The `-p` command and the port conflict were then run and their real output used. "PowerShell 7" was removed.
  - **Found in the clean-clone run-through:** the Compose project name collision, the Vite port fallback, and a new `npm audit` advisory (`picomatch`, high, no fix available, dev tooling only; versions not changed, recorded in Decision 5).
  - **Found while retaking the screenshots:** the first scripted run stopped when the DevTools connection went idle during a wait, which left a shift open. It was closed through the app in the second run. No database rows were inserted directly.
  - **Not caught by a separate review:** no separate review was run.
- **Screenshots:** 12 images from the demo session (four closed shifts of 9, 2, 2 and 2 minutes, plus the pending, clocked-in, error and clocked-out states), each viewed before committing.
- **Outcome:** the README was followed literally on a clean clone and works. All suites pass repeatedly on the clone. The repository holds no credentials beyond the two rule 2 exceptions.

### Summary: how Claude Code was used across the project

- **Helped most with:** turning decisions into small, test-backed commits; red-green evidence for every invariant guard (index, clock ban, fallback policy, concurrency, plausibility, Zurich display, paging overflow); checking claims against reality (the time provider spike, the IPv4 versus IPv6 proxy, the clean clone); and keeping `DECISIONS.md` and the verification table tied to evidence.
- **Corrected by the developer:** an incomplete claim about .NET container images (step 2), the `EBADENGINE` warnings Claude Code missed (step 6, found in a separate Claude chat), stale statements in `DECISIONS.md` after step 5 (found in a separate Claude chat), the display format being a recorded decision (plan 006b), and requests that pushed for more rigor (repeated test runs, red-green for the new format, exact wording of untested cases).
- **Claude Code's own mistakes, found by itself:** a commit made on a failing test run (plan 006b), the demo password in `CLAUDE.md` (step 8), and untested README commands before they were run (step 8).
- **Raised by Claude Code and accepted by the developer:** the rule 2 gap for a JWT key (step 5), the narrow ESLint clock ban, unknown punch outcomes, wrong daily totals on a paged history, and the real logout bug found through repeated runs.

## Template for future entries

```
### YYYY-MM-DD: Short title

- Task:
- What Claude Code did:
- What the developer decided or corrected:
- Outcome:
```
