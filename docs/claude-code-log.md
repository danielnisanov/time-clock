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

## Template for future entries

```
### YYYY-MM-DD: Short title

- Task:
- What Claude Code did:
- What the developer decided or corrected:
- Outcome:
```
