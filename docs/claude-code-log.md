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

## Template for future entries

```
### YYYY-MM-DD: Short title

- Task:
- What Claude Code did:
- What the developer decided or corrected:
- Outcome:
```
