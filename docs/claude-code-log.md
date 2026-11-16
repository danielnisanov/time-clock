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

## Template for future entries

```
### YYYY-MM-DD: Short title

- Task:
- What Claude Code did:
- What the developer decided or corrected:
- Outcome:
```
