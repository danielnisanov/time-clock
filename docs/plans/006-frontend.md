# Plan 006: React UI

**Date:** 2026-11-17
**Status:** Approved on 2026-11-17. Open items 16 to 18 approved as proposed. Open item 19 approved with an addition: for clock-in and clock-out, a `500`, and a `502`, `503` or `504` without a `code`, also mean "outcome unknown" (it may not have been recorded; refresh the status once with a `GET`, never repeat the action). Only `503 TIME_SERVICE_UNAVAILABLE` and `503 TIME_NOT_PLAUSIBLE` keep "Nothing was recorded". For read-only calls, a `502`, `503` or `504` without a `code` still means "server unreachable". Section 6.2 reflects this.
**Covers:** Plan 001 step 6.

**Superseded in part by plan 006b (2026-11-17):** the display format (`2026-11-17 11:05:13 (UTC+01:00)` became `17 Nov 2026`, `11:05` and a muted `UTC+01:00`), the duration format (`8 h 05 min 03 s` became `8 h 05 min`), the pending text and the confirmation texts. The examples below show the format of plan 006 as it was approved.

**Outcome (2026-11-17):** Implemented in the commit sequence of section 14 and verified (see the `DECISIONS.md` verification table and the red-green evidence for six guards). Deviations from this plan:

- The `401` red-green (number 3 in section 10) was run in commit 7, not commit 6, because the first authenticated call (the status) arrives with the status screen.
- The ESLint red run used seven violations, not four: it added an alias (`const D = Date`), `globalThis.Date` and `Intl.DateTimeFormat`.
- `src/test/setup.ts` was added, because Vitest runs without globals and Testing Library's automatic cleanup needs them.
- The rule `react-hooks/set-state-in-effect` rejected the first version of the status effect. The initial load was restructured (no behavior change).
- The zone tests also run with `UTC`, in addition to `Asia/Jerusalem` and `America/New_York`.
- The browser check used headless Chrome 157, driven by a script through the DevTools protocol, with screenshots checked. No person clicked through the UI. The "clock in again" case used a second tab with a stale screen, because the UI shows only the applicable button.
- Found during implementation: on Windows, Vitest fails when the current directory has a lowercase drive letter (`c:\`). This is documented in the README and in `CLAUDE.md`.
**Related:** `CLAUDE.md` rules 1, 2, 5 and 6 and the end-of-step consistency rule; `DECISIONS.md` Decisions 5, 6, 9, 10, 11 and 12, open items 2 and 8, and the new open items 16 to 19 (section 11).

## 1. Goal

An employee logs in, sees whether they are clocked in, clocks in and out, and sees their own shift history. The browser never produces or sends a time, and it never sends an employee id. Every time shown is the Zurich value that the API returned. Every error is handled by `status` and `code`, and each one has a defined message.

## 2. Scope

In scope:

- Login screen.
- Status screen: current shift state and one punch button (Clock in or Clock out, whichever applies), plus Log out.
- History list of the employee's own shifts, with Previous and Next paging.
- One API client module, a token store on `sessionStorage`, and an ESLint ban on browser clock APIs.
- Frontend tests with Vitest and React Testing Library.
- English UI text only.

Out of scope: registration, password reset, roles and admin screens, charts and reports, a running timer, offline mode or queued punches, localization, a routing library, refresh tokens, and server-side logout or token revocation.

## 3. Structure

No routing library, no state management library, no CSS framework. The app has two views (logged out and logged in), so plain React state in `App` is enough. Styling stays in `index.css`.

| File (under `src/Frontend/src/`) | Content |
|---|---|
| `api/client.ts` | The only module that calls `fetch`. Adds `Authorization: Bearer …`. Parses ProblemDetails `code`. Returns a typed result and never throws for HTTP errors. Calls an `onUnauthorized` callback for a `401` on any authenticated call. |
| `api/types.ts` | Response types matching the API contracts (`LoginResponse`, `ShiftResponse`, `CurrentShiftResponse`, `ShiftPageResponse`). |
| `auth/tokenStore.ts` | Reads and writes the session in `sessionStorage`, each access in `try/catch`, with an in-memory fallback. |
| `display/format.ts` | `formatZurich(value)` and `formatDuration(seconds)`. These are string operations only (section 5). |
| `messages.ts` | Every user-visible error message, in one place (section 6). |
| `App.tsx` | Session state; chooses the login view or the main view; holds the "session ended" message. |
| `components/LoginForm.tsx` | Login screen. |
| `components/StatusPanel.tsx` | Current state, punch button, pending state, punch messages. |
| `components/HistoryList.tsx` | History table and paging. |
| `*.test.ts(x)` | Tests next to the code they cover. |

The API contracts are unchanged. The backend is not touched in this step.

## 4. Session and token storage (closes open item 2)

**Decision (made by the developer):** `sessionStorage`.

- **Stored:** the access token and the display name, as one key, `timeClock.session`. `expiresAtUtc` is not stored and never compared with anything. Expiry is detected only by a `401` from the API.
- **Every read and write is in `try/catch`.** If storage throws (blocked storage, some private modes, quota), the session is kept in memory only. The app works until the page is reloaded, and then the user logs in again. Nothing is shown to the user about storage.
- **Logout** removes the key, clears the in-memory copy and shows the login screen. It is client-side only. The token stays valid on the server until it expires (12 h, Decision 11, already a known limitation).
- **`401` on any authenticated call** clears the session the same way and shows the login screen with "Your session has ended. Please log in again."
- **The token is never logged, never put in a URL and never rendered.** The client sends it only in the `Authorization` header. No `console.*` call receives a response object or a header.

**Trade-offs, recorded in `DECISIONS.md`:**

| Alternative | Pros | Cons |
|---|---|---|
| In memory only | Not readable by injected script after a reload; nothing persisted | Every reload logs the user out |
| **`sessionStorage` (chosen)** | Survives a reload; cleared when the tab closes; per tab | Readable by any script running on the page, so not immune to XSS; a new tab needs a new login |
| `localStorage` | Survives closing the browser | Readable by any script, and it persists longest, which is the largest exposure |
| `HttpOnly` cookie | Not readable by script | Needs CSRF protection and backend changes; rejected in Decision 1 |

**XSS mitigations (no claim of immunity):** React escapes all rendered text. There is no `dangerouslySetInnerHTML`, no `eval` or `innerHTML`, and no third-party scripts or CDNs; everything is bundled from `package-lock.json`. API values are rendered only as text. A Content-Security-Policy is not added in this step: the Vite dev server, which reviewers use, injects inline scripts. A CSP for a production build is listed as a future improvement.

## 5. Time display without a browser clock

**Approach: string formatting only, no `Date` and no `Intl`.** The API already returns the Zurich value with its offset, for example `2026-11-17T11:05:13.450+01:00`. `formatZurich` checks it against a strict pattern (`yyyy-MM-ddTHH:mm:ss.fff±hh:mm`) and rearranges the parts:

```
2026-11-17T11:05:13.450+01:00   ->   2026-11-17 11:05:13 (UTC+01:00)
2026-10-25T02:30:00.000+02:00   ->   2026-10-25 02:30:00 (UTC+02:00)
2026-10-25T02:30:00.000+01:00   ->   2026-10-25 02:30:00 (UTC+01:00)
```

- **Why this is Zurich time whatever the browser's zone is:** the browser's zone is never consulted. No `Date` object is created, so there is nothing for the browser to convert.
- **Why the offset is shown:** in the autumn fall-back hour the same wall time occurs twice, and the offset tells the two apart. This matches Decision 2. The format is open item 17.
- **If a value does not match the pattern:** show it unchanged. It is still the server's text and never a value computed in the browser. The tests cover this case.
- **Consistency with rule 1 and the ESLint rule:** nothing in the display path reads a clock, so no exception is needed. The ESLint rule (section 7) bans the `Date` global in application code entirely, so a later change cannot quietly bring in `new Date(...).toLocaleString()`.
- **Alternative rejected:** `new Date(clockInUtc)` plus `Intl.DateTimeFormat` with `timeZone: 'Europe/Zurich'`. It reads no clock, but it uses the browser's time zone database, which can differ from the server's `tzdata`. It would also duplicate a conversion the server already did, and it needs `Date` to be allowed.
- **Duration** comes only from `durationSeconds`: `formatDuration(29103)` gives `8 h 05 min 03 s`, and `formatDuration(42)` gives `0 h 00 min 42 s`. It is integer arithmetic only.
- **Active shift:** "Clocked in since 2026-11-17 11:05:13 (UTC+01:00), Zurich time." No duration and no timer (Decision 12). In the history table the active row shows "—" for clock out and "In progress" for duration.

## 6. Screens, states and messages

### 6.1 Texts that are not errors

| Where | Text |
|---|---|
| Page title and heading | `Time Clock` |
| Login fields and button | `Username`, `Password`, `Log in`; while pending `Logging in…` (button disabled) |
| Header when logged in | `Signed in as <displayName>` and a `Log out` button |
| Status loading | `Loading your status…` |
| Not clocked in | `You are not clocked in.` and the `Clock in` button |
| Clocked in | `Clocked in since <Zurich time>, Zurich time.` and the `Clock out` button |
| Punch pending | Button disabled, text `Contacting the time service… This can take up to 10 seconds.` (`aria-live="polite"`). `Log out` is disabled too. |
| Clock-in success | `Clocked in at <Zurich time>.` |
| Clock-out success | `Clocked out at <Zurich time>. Shift duration: <duration>.` |
| History heading and columns | `Your shifts`; `Clock in (Zurich time)`, `Clock out (Zurich time)`, `Duration` |
| History empty | `No shifts yet.` |
| Paging | `Previous`, `Next`, `Page <n> of <m>`. Page size 10. A button is disabled at either end and while a page is loading. |

The login form has no demo usernames, no passwords and no hints. The demo accounts stay only in the README and the Development seed (rule 2).

Only the applicable punch button is shown. A stale screen, for example after a punch in another tab, still gets a clean `409`, and the status is then refreshed.

### 6.2 Error messages

The UI branches on `status` and `code` only; `title` and `detail` are never read. "Refresh status" means one `GET /api/shifts/current` and a reload of the current history page. It is never a repeat of the punch.

| Situation | Detected by | Message | Action |
|---|---|---|---|
| Login: wrong username or password | `401` with `INVALID_CREDENTIALS` on `POST /api/auth/login` | `Incorrect username or password.` | Stay on login, clear the password field |
| Login: invalid input | `400 VALIDATION_FAILED` (normally prevented by `required` fields) | `Enter your username and password.` | Stay on login |
| Session ended | `401` on any call except login (any code, or none) | `Your session has ended. Please log in again.` (shown on the login screen) | Clear the session, show login |
| Clock in while already clocked in | `409 SHIFT_ALREADY_ACTIVE` | `You are already clocked in. The status has been refreshed.` | Refresh status |
| Clock out while not clocked in | `409 NO_ACTIVE_SHIFT` | `You are not clocked in. The status has been refreshed.` | Refresh status |
| Time service failed | `503 TIME_SERVICE_UNAVAILABLE` | `The time service is not available right now. Nothing was recorded. Please try again.` | None; the user retries |
| Time not plausible | `503 TIME_NOT_PLAUSIBLE` | `The time service returned a time that is earlier than your last recorded punch. Nothing was recorded. Please try again in a few minutes.` | None |
| Punch: no response at all | `fetch` rejects | `Cannot reach the server. Your punch may not have been recorded. Check the status below before trying again.` | Refresh status once (open item 19) |
| Punch: server did not confirm | `500` (any `code`), or `502`, `503` or `504` without a `code` | `The server did not confirm your punch (error <status>). It may not have been recorded. Check the status below before trying again.` | Refresh status once (open item 19) |
| API unreachable during login or a read | `fetch` rejects; or `502`, `503` or `504` without a `code` (the Vite proxy answers `502` when the API is down, see the verification table) | `Cannot reach the server. Check that it is running and try again.` | Login: stay. Reads: show a `Try again` button |
| Unexpected response during a punch | Any other status, an unknown `code`, or a body that is not the expected JSON | `Something went wrong (error <status>). Your punch may not have been recorded. Check the status below before trying again.` | Refresh status once |
| Unexpected response elsewhere | As above | `Something went wrong (error <status>). Please try again.` | Login: stay. Reads: `Try again` button |
| Status could not be loaded | Any failure of `GET current` other than `401` | `Could not load your status.` followed by the network or unexpected message | `Try again` button |
| History could not be loaded | Any failure of `GET /api/shifts` other than `401` | `Could not load your shifts.` followed by the network or unexpected message | `Try again` button |

Where a malformed success body is involved (no HTTP status error), `<status>` is the HTTP status that came back, for example `error 200`.

### 6.3 Punch requests

- `POST /api/shifts/clock-in` and `/clock-out` with no body, no `Content-Type`, no query string, and only the `Authorization` header added.
- **No double punch:** a ref-based in-flight guard returns early if a punch is pending, in addition to `disabled`. The guard is needed because two clicks can arrive before React re-renders the disabled button.
- **No automatic retry**, and **no client-side timeout** (open item 18). Aborting in the browser does not stop the server, which could still record the punch. The server already bounds the time call to 10 s.
- After any punch outcome except success and the two `503` codes, which guarantee that nothing was written, the status is refreshed so the screen shows what was actually saved.

## 7. ESLint clock ban (Decision 9, frontend part)

The request asks for a ban on `Date.now()` and `new Date()` without arguments. I propose a wider ban (open item 16) because those two forms leave gaps:

| Banned in application code | ESLint rule | Why |
|---|---|---|
| The `Date` global, entirely | `no-restricted-globals` | Covers `Date.now()`, `new Date()`, `Date()` called as a function (it returns the current time as a string and is missed by "`new Date()` without arguments"), and aliases such as `const D = Date`. The design needs no `Date` at all (section 5). |
| `window.Date`, `globalThis.Date`, `self.Date` | `no-restricted-properties` | Ways to reach `Date` that the global rule does not see. |
| `performance.now()` | `no-restricted-properties` | A monotonic clock. It is the browser form of "Stopwatch-based extrapolation", which rule 1 bans, and the app has no use for it. |
| `Temporal.Now` | `no-restricted-properties` | The new Temporal API's clock (`Temporal.Now.instant()` and similar). It is already in some browsers and would bypass a `Date`-only ban. |
| `Intl.DateTimeFormat` | `no-restricted-properties` | `format()` and `formatToParts()` without an argument format the current time. The design does not need `Intl` for dates. |

Not banned, with reasons: `setTimeout` and `setInterval` are timers, not timestamps, and the design uses neither. A ban would not prove there is no running timer; code review and the "no duration" test do that. `Event.timeStamp` and `document.timeline` are too obscure to justify rules; review covers them.

- **Test files:** the same rules apply, except that `Intl.DateTimeFormat` is allowed in `*.test.ts(x)`. The time zone tests use `Intl.DateTimeFormat().resolvedOptions().timeZone`, which reads no clock, to prove that the test really runs in the intended zone. That is the "tests" exception in rule 1.
- **Residual gap:** a determined alias, for example a computed property on `globalThis`, is not caught by any lint rule. The same holds on the backend. Review and the rule-1 text cover it.
- **Red-green evidence:** add `const a = Date.now(); const b = new Date(); const c = Date(); const d = performance.now();` to `App.tsx`, run `npm run lint` and show four errors, revert (`git diff` empty), and run lint again to show it passes.

## 8. Vite proxy target: `127.0.0.1` (decided with evidence)

Checked on 2026-11-17 on the developer's machine (Windows 11, Node 22.15.1), with the Compose API running and published on `127.0.0.1:5080`:

```
dns.lookup('localhost', {all: true})            -> [::1 (IPv6), 127.0.0.1 (IPv4)]
net.connect ::1:5080                             -> ECONNREFUSED
net.connect 127.0.0.1:5080                       -> connected
net.connect localhost:5080, autoSelectFamily=true  -> connected to 127.0.0.1
net.connect localhost:5080, autoSelectFamily=false -> ECONNREFUSED
```

So `http://localhost:5080` works today only because Node 22 falls back from IPv6 to IPv4 ("happy eyeballs", `autoSelectFamily`, on by default). That is why the step 2 proxy check passed. **Decision: change the target to `http://127.0.0.1:5080`.** It works for both backends:

- Compose publishes only on `127.0.0.1`.
- `dotnet run` uses `applicationUrl: http://localhost:5080`, which Kestrel binds on both loopback addresses.

This matches the connection-string rule in Decision 6 and removes the dependency on a Node default. It is verified again in the browser check (section 10).

## 9. How the reviewer runs the frontend

**Proposal: keep `npm run dev` with the proxy** (as in the README today).

| Option | Pros | Cons |
|---|---|---|
| **`npm run dev` (chosen)** | No new files; Node 22 is already a prerequisite; one origin through the proxy, so no CORS | Two commands (`docker compose up`, then `npm ci` and `npm run dev`) |
| Frontend in Compose (Node image running the dev server) | One command | A third container, `node_modules` in the image, the proxy target must become the service name (`api:8080`), file watching across the Docker mount on Windows is unreliable |
| Built files served by nginx in Compose | Production-like | nginx configuration for the static files and the `/api` reverse proxy, a second Dockerfile; more to explain than to gain |

## 10. Tests

**Tooling** (devDependencies only; versions as of 2026-11-17; exact versions locked in `package-lock.json`):

| Package | Version | Why |
|---|---|---|
| `vitest` | 5.1.0 | Uses the existing Vite config and TypeScript setup; peer range includes Vite 8 |
| `jsdom` | 31.0.1 | DOM for the component tests |
| `@testing-library/react` | 16.3.3 | Tests through what the user sees (roles, labels, text) |
| `@testing-library/dom` | 10.4.2 | Required peer dependency of `@testing-library/react` 16 |

Not added: `@testing-library/user-event`, because `fireEvent` is enough for clicks and controlled inputs, and `@testing-library/jest-dom`, because plain assertions on `disabled` and text are enough. Fewer dependencies. `fetch` is replaced per test with a `vi.fn()` that records each request and returns scripted responses. There is no network and no mock server library.

- **Scripts:** `npm test` runs `vitest run`.
- **Time zone tests:** a dedicated test file sets `process.env.TZ` before rendering. Node applies a runtime change of `TZ`. The test asserts first, as a control, that `Intl.DateTimeFormat().resolvedOptions().timeZone` really is `Asia/Jerusalem` or `America/New_York`, so it cannot pass in the wrong zone by accident.
- **npm audit** runs before and after the new packages. Baseline today: 7 moderate entries, all one advisory (`minimatch`, through `typescript-eslint`, Decision 5). Anything new is reported.

| Area | Tests |
|---|---|
| Login | Success stores the session in `sessionStorage` and shows the main view with the display name. `INVALID_CREDENTIALS` shows its message and stores nothing. The request body contains exactly `username` and `password`. |
| Token store | Logout removes the key and shows login. `sessionStorage` throwing on `getItem` and `setItem` (replaced by a throwing stub): login still works, the session lives in memory, and nothing is thrown to the UI. |
| Session end | `401` from `current`, from history and from a punch each clear the session and show login with "Your session has ended…". `401` on login is **not** treated as a session end. |
| Error messages | One test per row of section 6.2: the exact message for each `status` and `code`, network failure (`fetch` rejects), `502` without a code, an unknown `code`, and a malformed body. Also: a 409 or a network failure triggers a status refresh, while a `503` with a code does not. Outcome unknown (open item 19): for clock-in and clock-out, each of `500`, and `502`, `503` and `504` without a `code`, shows the "did not confirm" message, sends exactly one `GET /api/shifts/current` and no second punch. For `GET current` and history, `502`, `503` and `504` without a `code` show "Cannot reach the server". |
| Pending and double click | While a punch is pending (the `fetch` promise is held open), the button is disabled and the "Contacting the time service…" text is shown. Two synchronous clicks send exactly one request. |
| Punch request shape | The recorded request for clock-in and for clock-out has method `POST`, the exact URL, no body, no `Content-Type`, no query string, no field or header with an employee id or a time, and an `Authorization` header with the token. |
| Display in other zones | With `TZ=Asia/Jerusalem` and with `TZ=America/New_York` (control assertion first), a shift with `clockInZurich` `2026-11-17T11:05:13.450+01:00` is shown as `2026-11-17 11:05:13 (UTC+01:00)`. The fall-back pair shows both `02:30:00` values with their two offsets. |
| Active shift | Shows "Clocked in since …" and no duration text. History shows "In progress". |
| Format | `formatZurich` for valid values and an unexpected value (shown unchanged); `formatDuration` for 0, 59, 3600 and 29103 seconds. |
| History | Paging buttons send `page=2&pageSize=10`, disabled at the ends; empty list message. |
| Lint | `npm run lint` passes. The red-green run is in section 7. |

**Red-green evidence** for the invariant guards. For each: remove the guard in the working tree, run the test (red), restore the file byte-identical, and run it again (green). The outputs go into `DECISIONS.md`.

1. Punch request carries no body: a mutation that sends `{ "clockInUtc": … }` makes the request shape test fail.
2. Double click: removing the in-flight guard makes the "exactly one request" test fail.
3. Session end: removing the `onUnauthorized` call makes the `401` test fail.
4. Zurich display: replacing `formatZurich` with a browser-zone conversion fails in both zones. The mutation file is never linted or committed.
5. Logout: removing the storage removal makes the logout test fail.

**Manual check in a real browser** (phase 2, after the tests): Compose API and `npm run dev`, then:

1. Log in as a demo account.
2. Clock in.
3. Clock in again from a second tab with a stale screen, expecting `409` and the refresh message.
4. Clock out.
5. Restart the API container (new Development key), then click a button, expecting the session-ended message and the login screen.

I will also check that the token is not in the URL, the console or the page. The report will say exactly what was seen.

## 11. Open items (also added to `DECISIONS.md` as 16 to 19)

| # | Question | Proposal |
|---|---|---|
| 16 | The ESLint ban covers only `Date.now()` and `new Date()` without arguments | Ban the `Date` global entirely in application code, plus `performance.now`, `Temporal.Now` and `Intl.DateTimeFormat` (section 7). Reason: `Date()` called as a function and aliases bypass the narrow rule, and the design needs none of these APIs. |
| 17 | Display format of Zurich times | `2026-11-17 11:05:13 (UTC+01:00)`: ISO date order, seconds, offset always shown (it disambiguates the fall-back hour). Alternatives: Swiss `17.11.2026 11:05`, or show the offset only during the ambiguous hour (which needs extra logic). |
| 18 | Client-side timeout on punch requests | None. An abort in the browser does not stop the server, so the user could see "failed" for a recorded punch. The server bounds the time call to 10 s. Alternative: abort after about 20 s and treat it as "may not have been recorded" with a status refresh. |
| 19 | Message after a network failure or unexpected response on a punch | The request says "network failure (API unreachable)". The outcome is actually unknown, because the response can be lost after the server committed. So the message says the punch "may not have been recorded", and the status is refreshed with one `GET` (not a repeat of the punch). The two `503` codes keep "Nothing was recorded", because the server guarantees it. |

Also resolved by this plan once it is approved: open item 2 (token storage, the developer's decision) and the frontend part of open item 8 (test scope, section 10).

## 12. Documentation in the same change

- `DECISIONS.md`:
  - Decision 13 (token storage, closes open item 2, XSS note and mitigations).
  - Decision 14 (frontend design: no browser clock, string display, error handling by `code`, punch rules, proxy target, run with `npm run dev`, test tooling, all with alternatives).
  - Decision 9 updated with the final ESLint rules.
  - Open item 8 frontend part and open items 16 to 19 resolved.
  - A CSP for production builds added to Future improvements.
  - Verification table rows only with evidence.
- `CLAUDE.md`: Commands (only commands actually run: `npm ci`, `npm run lint`, `npm run build`, `npm test`, `npm run dev`) and the current stage.
- `README.md`: what to expect in the browser now, and the frontend test command.
- End-of-step consistency scan of `DECISIONS.md` (the `CLAUDE.md` rule), with the fixes listed in the report.
- `docs/claude-code-log.md`: entry stating who caught what.

## 13. Risks

| Risk | Mitigation |
|---|---|
| A `TZ` change at runtime does not reach the test worker, so the zone tests pass vacuously | Control assertion on the resolved time zone before each check; if it fails, run the zone tests in a separate Vitest project with `TZ` set before the worker starts |
| The token in `sessionStorage` can be read by an XSS payload | Documented as not immune; mitigations in section 4; no HTML rendering from data |
| Stale screen in two tabs | Server is the authority (`409`); the status is refreshed after any conflict |
| A punch succeeds but the response is lost | "May not have been recorded" message and a status refresh; never an automatic repeat |
| The ESLint ban has gaps (aliases) | Documented residual gap; the display needs no time API, so there is nothing to work around |
| New devDependencies bring advisories | `npm audit` before and after, reported; packages are dev-only and not in the bundle |
| jsdom differs from a real browser | The manual browser check in section 10 |

## 14. Commit sequence (after approval)

1. `Approve plan 006 and record frontend decisions`: plan status, Decisions 13 and 14, open items 2, 8 (frontend part) and 16 to 19.
2. `Ban browser clock APIs with ESLint`: rules and the lint red-green.
3. `Point the Vite proxy at 127.0.0.1`
4. `Add Vitest setup and Zurich display formatting`: tooling, `npm test`, `format.ts` with tests, including the zone tests (red-green 4).
5. `Add API client and session token store`: with tests (storage unavailable, `401` callback, ProblemDetails parsing).
6. `Add login screen and session handling`: with tests (login, logout, session end; red-green 3 and 5).
7. `Add status screen with clock in and clock out`: with tests (messages, pending, double click, request shape; red-green 1 and 2).
8. `Add shift history with paging`: with tests.
9. `Record step 6 verification, commands and log`: verification table, `CLAUDE.md` Commands, README, consistency scan fixes, log entry.
