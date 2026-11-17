# Plan 008: Final delivery

**Date:** 2026-11-18
**Status:** Approved on 2026-11-18. Open items 21 to 24 approved as proposed, with these additions:
- 22: the `TIME_API_BASE_URL` line is documented as a testing and demo hook, not a production setting; startup validation still requires `https`; the README shows the `503` with real output.
- 23: the README says the screenshots show a short demo session made through the app.
- 24: recorded both in `CLAUDE.md` rule 2 (approved by the developer) and in `DECISIONS.md`.
**Covers:** Plan 001 step 8.

**Outcome (2026-11-18):** Implemented in the commit sequence of section 10 (see the `DECISIONS.md` verification table). Findings and deviations:
- **Compose project name:** the clean clone was in a folder with the same name (`time-clock`), so Compose treated it as the same project. Its first `docker compose up` took over the working copy's containers and database volume, with no port conflict. The run-through was restarted after `docker compose down -v`, and the README now documents `-p <name>`.
- **Port conflict:** the real message (`Bind for 127.0.0.1:1433 failed: port is already allocated`) was captured by starting a second stack, and added to the README.
- **Vite port:** 5173 was taken by an earlier dev server, so Vite used 5174. The README now says to open the address Vite prints.
- **npm audit:** it reported a new `picomatch` advisory (high, no fix available, dev tooling only). Recorded in Decision 5 and in Known limitations; no versions changed.
- **Rule 2 violation:** the final hygiene scan found the demo password in the `CLAUDE.md` Commands section, a `curl` line added in step 5. Rule 2 allows demo passwords only in the seed and the README. The line now points to the README script.
- **Shell:** the manual verification script was run in Windows PowerShell 5.1 only; PowerShell 7 is not installed here. The README says so.
- **Screenshot run:** the first run stopped when the DevTools connection went idle during a 3-minute wait, leaving a shift open. It was closed through the app at the start of the second run, and the script now keeps the connections busy while waiting.
**Related:** `CLAUDE.md` (all rules), `DECISIONS.md`, `README.md`, plans 001 to 007 and 006b, `docs/claude-code-log.md`.

## 1. Goal

Hand over a repository that a reviewer can clone and run by following the README literally, with honest documentation of what is implemented and verified and of how Claude Code was used. No new features.

## 2. Scope

In scope: the final README, a clean-clone run-through, retaken screenshots, repository hygiene (including the `.claude` folder), a final documentation pass, and repeated test runs on the clean clone.

Out of scope: new features or behavior changes (apart from the one Compose setting in open item 22, if approved), dependency upgrades, tagging, pushing.

## 3. Findings before starting (checked on 2026-11-18)

| Check | Result |
|---|---|
| `.claude` folder | **Missing.** It does not exist on disk and nothing under it is tracked, although the assignment names it explicitly. `.gitignore` already ignores only `.claude/settings.local.json` (first commit). See open item 21. |
| Secrets in tracked files | Only the two `CLAUDE.md` rule 2 exceptions: the SA password in `.env.example` (and `docker-compose.yml` reads it from `.env`), and the demo passwords in `DevelopmentSeed.cs` and the README. The tests also contain throwaway values for test-only employees (`"Correct-Horse-Battery-9!"`, `"secret"`) in ephemeral Testcontainers databases and fake API responses. See open item 24. |
| Secrets in history | `git log -p --all`: no JWT-like string (`eyJ….eyJ…`); `.env` never committed. |
| Mutated states in history | No `MUTATION` marker in any commit diff (`git log -p --all`). |
| Hebrew (rule 5) | No tracked text file contains Hebrew characters. The only matches were byte sequences inside the PNG screenshots, which are binary data, not text. No non-ASCII file names. |
| Stray or odd files | `src/Backend/TimeClock.Api/TimeClock.Api.http` (from the template; contains only `GET /health`, harmless, kept). `dotnet-tools.json` at the root (valid for `dotnet tool restore` with `isRoot`, kept). Nothing else unexpected among the 129 tracked files. |
| Simulating a time API failure in Compose | Not possible today without editing files: `docker-compose.yml` does not pass `TimeApi__BaseUrl`. See open item 22. |
| Tool versions on this machine | Docker 29.9.3, Docker Compose v5.7.0, .NET SDK 10.0.404 (`global.json`: 10.0.404, `rollForward: latestFeature`), Node 22.23.5 (`engines`: `^22.22.2 \|\| ^24.15.0 \|\| >=26`), `curl.exe` 8.7.1. |

## 4. Part A: README (final)

Sections, in this order:

1. What it is and an honest status: implemented and verified (with links to the verification table), and what is not done (Known limitations, Out of scope).
2. Prerequisites with exact versions (Docker Desktop with Compose v2, .NET SDK per `global.json` (only for tests or running outside Docker), Node per `engines`).
3. Quick start from a clean clone: copy `.env.example` to `.env`, `docker compose up -d --build`, `npm ci`, `npm run dev`, open `http://localhost:5173`. Includes the demo accounts table (the rule 2 exception).
4. Screenshots: two or three embedded, the rest linked.
5. Tests, lint and build: backend (Docker required, `docker info` first), frontend, the explicit live smoke test.
6. **Manual verification:** a copy-paste PowerShell script with `curl.exe`:
   - login;
   - clock in;
   - a second clock in (`409`);
   - clock out;
   - a request without a token (`401`);
   - a simulated time API failure (`503`, with the row count unchanged).
   
   Login JSON goes through a file (`--data-binary "@login.json"`) to avoid quoting problems in Windows PowerShell 5.1. Only commands actually run go in, with their real output shown once.
7. Short architecture overview, the API table with status codes and error codes (from Decision 10), the project layout.
8. Troubleshooting: Docker on Windows (`500` / `wsl --shutdown`), IPv6 `localhost`, the Vitest drive-letter issue, a port 1433 or 5080 conflict, and the random signing key after an API restart.
9. Links: `DECISIONS.md`, `docs/plans/`, `docs/claude-code-log.md`, and a short note on how Claude Code was used: plan first, red-green evidence, and the corrections recorded in the log.

**Screenshots:**
- Retaken at the end, after `docker compose down -v`.
- Shifts are created only through the app, by clicking Clock in and Clock out in the browser. Never by inserting rows.
- The mouse is moved away from the main button before each capture.
- No password text, no tokens.
- Each image is viewed before reporting, and a script checks that every image the README references exists.
- **Limitation:** recorded times always come from the real time API, so realistic eight-hour shifts cannot be created without waiting eight hours. The history will show short shifts spread over the session (see open item 23).

## 5. Part B: clean-clone run-through

1. `docker compose down -v` in the working copy, which frees the ports and the volume.
2. `git clone` of the committed `main` into a new empty directory outside the repository, in the scratchpad. No `node_modules`, `bin`/`obj` or `dist` exist there.
3. Follow the README literally, command by command, recording each command and its output. Every place where the README is wrong, ambiguous or incomplete is fixed in the README (in the working copy) and listed in the report.
4. On the clean clone: the backend suite 3 times (after `docker info` each time) and the frontend suite 10 times. Any flaky test is reported by name.
5. Run the manual verification script from the README against the clean-clone Compose stack, and paste its real output into the README.
6. Tear down (`docker compose down -v` in the clone) and restart the working copy's stack for the screenshots.

## 6. Part C: repository hygiene

### `.claude` folder (open item 21): proposal, nothing is added before your answer

`.claude/settings.json` (shared, secret-free):

```json
{
  "permissions": {
    "allow": [
      "Bash(dotnet build:*)",
      "Bash(dotnet test:*)",
      "Bash(npm ci)",
      "Bash(npm test)",
      "Bash(npm run lint)",
      "Bash(npm run build)",
      "Bash(docker info:*)",
      "Bash(docker compose ps:*)",
      "Bash(git status:*)",
      "Bash(git diff:*)",
      "Bash(git log:*)"
    ],
    "deny": [
      "Bash(git push:*)",
      "Read(./.env)"
    ]
  }
}
```

| Item | Why |
|---|---|
| allow: build, test, lint, `npm ci` | The commands in `CLAUDE.md` Commands that run on every step; no prompt for read-only or local-only work |
| allow: `docker info`, `docker compose ps` | The required Docker check before every test run (`CLAUDE.md` Commands) |
| allow: `git status`, `diff`, `log` | Read-only |
| deny: `git push` | The developer pushes personally; this makes the rule technical, not only a written instruction |
| deny: `Read(./.env)` | `.env` holds the local SA password; the tools never need it (`.env.example` stays readable) |
| Not included | `docker compose up`/`down` (changes local state and can delete the volume with `-v`, so it stays a prompt), `git commit` (asked each time), anything that edits files |

`.claude/settings.local.json` stays ignored (personal). No hooks, no agents, no custom commands: none of them is needed for the reviewer. I would record the choice in `DECISIONS.md` as a small decision.

### Other checks in phase 2

- Repeat the secret, Hebrew and file-name scans on the final tree.
- Check the history: all commit messages, the step progression, and the absence of mutated or secret states.
- Confirm `.gitignore` covers `bin`/`obj`, `node_modules`, `dist`, `.env` and `TestResults`. Already true; checked again on the clean clone, where `git status` must be clean after build and tests.

## 7. Part D: final documentation pass

- `DECISIONS.md`:
  - The status header (all steps done).
  - The verification table with evidence only (including the clean-clone run).
  - Known limitations and Future improvements made complete and consistent.
  - The `.claude` decision.
  - The end-of-step consistency scan.
- `CLAUDE.md`:
  - The stage ("delivered").
  - Commands, with only commands that were run. The manual verification script, if it is run.
- `docs/claude-code-log.md`: a final entry, with an accurate account of who caught what in step 8, and a short summary of the whole project's corrections.
- Plan 008 outcome; plan 001 status (all steps done).

## 8. Risks

| Risk | Mitigation |
|---|---|
| `docker compose down -v` deletes the existing demo shifts | Intended; the screenshots then show only shifts made through the app |
| The clean clone and the working copy fight over ports 1433/5080 | Only one stack runs at a time (section 5) |
| Docker Desktop fails during the run-through | Stop and report, as in earlier steps; no evidence kept from a failed engine |
| The live time API is down during the run-through | The manual check and the screenshots wait; the automated suites do not need it |
| Running out of time | Priority: README correctness and the clean-clone run first, then screenshots, then polish |

## 9. Open items (also added to `DECISIONS.md`)

| # | Question | Proposal |
|---|---|---|
| 21 | The `.claude` folder required by the assignment does not exist | Add `.claude/settings.json` as in section 6 (allow build, test and lint commands and the Docker check; deny `git push` and reading `.env`). Nothing else. |
| 22 | The README must show how to simulate a time API failure in Compose, but Compose has no way to change the time API URL | Add one line to the `api` service: `TimeApi__BaseUrl: ${TIME_API_BASE_URL:-https://timeapi.io/}`. The default is unchanged. The README then shows `$env:TIME_API_BASE_URL = "https://timeapi.invalid/"; docker compose up -d api`, which gives `503 TIME_SERVICE_UNAVAILABLE`, with the row count unchanged, then resets it. The existing startup validation still requires `https`. Alternative: no change, and the README points to the automated `503` tests instead. |
| 23 | "Realistic shifts" for the screenshots | Times come from the real time API, so shifts made through the app are minutes long. Proposal: a few shifts of a few minutes each, spread over the session, plus one active shift. The README states that the screenshots come from a short demo session. |
| 24 | Throwaway passwords in test code (`"Correct-Horse-Battery-9!"`, `"secret"`) | They are not credentials of any environment: they hash passwords of employees created only inside ephemeral Testcontainers databases, or fake API responses. My reading is that they are not covered by rule 2, which is about real secrets and the seed or README. Proposal: keep them, and state this in the rule 2 paragraph of `DECISIONS.md` so a reviewer does not have to wonder. |

## 10. Commit sequence (after approval)

1. `Approve plan 008 and record the final open items`
2. `Add shared Claude Code project settings` (if 21 is approved)
3. `Allow overriding the time API URL in Compose` (if 22 is approved; with the manual `503` check)
4. `Rewrite the README for final delivery`
5. `Fix README steps found in the clean-clone run-through` (one or more commits, as found)
6. `Retake screenshots from the final UI`
7. `Record final verification, documentation pass and log`
