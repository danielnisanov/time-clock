# Plan 006b: UI polish and usability

**Date:** 2026-11-17
**Status:** Approved on 2026-11-17, including: skip the daily grouping (Future improvements, with the paging reasoning), keep the error wording of plan 006, and use the new duration and minutes-only formats. Additions from the developer:
- Update the recorded display decision (Decision 14, open item 17) and scan `DECISIONS.md`, the README and the plans for the old format.
- Rerun the Zurich display red-green with the new format in `Asia/Jerusalem`, `America/New_York` and `UTC`.
- Optionally keep the full-precision value in a `title` attribute.
**Covers:** A follow-up to plan 006 (step 6). Time-box about two hours.

**Outcome (2026-11-17):** Implemented in the commit sequence of section 9. 149 frontend tests pass, lint and build pass (Node 22.23.5), the Zurich display red-green was rerun for the new format, and 16 screens were checked in headless Chrome. Deviations:
- The password toggle uses a changing `aria-label` ("Show password" / "Hide password") instead of `aria-pressed`. With a label that changes, `aria-pressed` would announce the state twice.
- "Enter submits" is covered in jsdom by a form-submit test (jsdom does not perform implicit submission on Enter). The browser check confirmed Enter in Chrome.
- The pending screenshot was made by holding the real clock-in request in the browser with the DevTools `Fetch` domain.
- In some screenshots the primary button shows its hover color, because the scripted mouse stayed over it.
- Headless Chrome throttled the background tab and delayed one run by about two minutes. That run was abandoned midway and left `marco.rossi` clocked in. It was clocked out through the API, and the script was fixed with `Page.bringToFront`.
- The demo account `marco.rossi` now has short test shifts (0 to 9 s and about 2 min) from the scripted checks.
**Related:** `CLAUDE.md` rules 1, 2 and 5; `DECISIONS.md` Decisions 2, 9, 12, 13 and 14.

## 1. Goal

The UI should read as a clear, friendly tool for employees, not a template. The status of the shift is the first thing you see, and times are easy to read. No decided behavior changes: no `Date`, `Intl` or `performance.now`; the offset stays visible; no demo passwords; no client timeout; no automatic retry; no running timer.

## 2. Constraints kept

- No new dependencies. No CSS framework, external fonts, icons or CDN assets. The few icons are inline SVG.
- The error *behavior* stays as decided: `409` refreshes; `503` with a code means "Nothing was recorded"; outcome unknown means "may not have been recorded" plus one refresh; `401` goes back to login.
- All 120 tests keep passing. A test changes only where the markup or text changed legitimately (listed in section 6).

## 3. Screens: before and after (in priority order)

### Priority 1: clarity

| Screen | Before | After |
|---|---|---|
| **Time format** (everywhere) | `2026-11-17 11:05:13 (UTC+01:00)` as one string | Parts built from the API's Zurich string as text: date `17 Nov 2026` (month names from a 12-entry lookup table), time `11:05`, offset `UTC+01:00` shown smaller and muted. If the string does not match the expected pattern, it is shown unchanged, as today. |
| **Status (hero)** | One line of text and a small button | A large card at the top. **Clocked in:** a green indicator, "Clocked in since **11:05**", a second line "17 Nov 2026 · Zurich time (UTC+01:00)", and one large "Clock out" button. **Not clocked in:** a neutral grey indicator, "You are not clocked in", a note "Times are recorded in Zurich time (Europe/Zurich) by the time service.", and one large "Clock in" button. The indicator is decoration only (`aria-hidden`); the text carries the state. |
| **History table** | The offset and the duration wrap onto a second line | Each time cell: date and time on one line, then the offset in a smaller muted line (`white-space: nowrap` for each part). Durations use `nowrap`. On narrow screens (under about 560 px) each row becomes a stacked block with labels, so nothing is squeezed. |
| **Header** | "Signed in as …" and a button above the cards | A header bar: "Time Clock" with a small inline SVG clock icon on the left; "Signed in as **Anna Keller**" and a "Log out" button on the right. It wraps cleanly on phones. |

### Priority 2: feedback and states

| Screen | Before | After |
|---|---|---|
| **Pending punch** | Text "Contacting the time service… This can take up to 10 seconds." | A CSS-only spinner inside the disabled button, and the text "Contacting the time service. This can take a few seconds." (`aria-live="polite"`). The spinner stops under `prefers-reduced-motion`. |
| **Success** | "Clocked in at 2026-11-17 11:05:13 (UTC+01:00)." | A green confirmation box with a check icon: "Clocked in at 11:05 (17 Nov 2026, UTC+01:00)." / "Clocked out at 13:05 (17 Nov 2026, UTC+01:00). Shift duration: 2 h 00 min." |
| **Errors** | Red text | A red-bordered box with an icon. **The wording stays as decided** (plan 006 section 6.2): every message already states what happened and the next step ("Nothing was recorded. Please try again.", "Check the status below before trying again."). Rewriting decided and tested messages would add risk for little gain. |
| **History states** | "Loading your shifts…", "No shifts yet." as plain text | The same texts, styled: a muted loading line with the spinner, and an empty state with an icon: "No shifts yet. Your shifts appear here after you clock in." |
| **Login** | Plain form | `autoFocus` on Username; Enter submits (it already does: it is a `<form>`); `autocomplete="username"` and `"current-password"` (already there); a "Show"/"Hide" password toggle (`type="button"`, `aria-pressed`, `aria-controls`); a spinner in the disabled "Logging in…" button. |

**Duration format (a change, flagged):** today `8 h 05 min 03 s`. Proposed: `8 h 05 min` for 60 s or more, and `42 s` under one minute. This matches the example "0 h 28 min" and is easier to read. Minutes are floored, never rounded up, so the display never claims more time than was worked. Exact seconds stay in the API (`durationSeconds`).

### Priority 3: polish

- A centered column (max about 44 rem), system font stack, a small palette as CSS custom properties (background, surface, text, muted, border, accent, success, danger), consistent spacing steps, hover and `:focus-visible` states.
- Dark mode through `prefers-color-scheme`, redefining the same variables. Colors are chosen for AA contrast (at least 4.5:1 for text). I will check the main pairs by calculation and list them.
- Responsive from 360 px to desktop.
- Accessibility: `aria-live` regions stay (status and alerts), visible keyboard focus, tab order follows the visual order, and the page title is "Time Clock" (already set).

### Optional: history grouped by Zurich date. **Recommendation: do not build it.**

History is paged (10 shifts per page). A day can be split across two pages, so a "total per day" computed in the browser from one page would be **wrong** for that day, with no way to tell. Getting it right needs a server-side per-day total, which is a new API feature and out of scope. A label like "total on this page" would be correct but confusing. I propose leaving it out and listing it as a future improvement ("daily totals computed by the server").

## 4. Structure

- `display/format.ts`: a new `zurichParts(value)` returning `{ date, time, offset }` or `null`. `formatZurich` stays for the plain-text uses (confirmations), built from the parts. `formatDuration` gets the new format.
- `components/ZurichTime.tsx`: renders date, time and the muted offset, or the raw value.
- `components/Spinner.tsx` and a few inline SVG icons in `components/icons.tsx`.
- `index.css`: rewritten around the variables. One file, no CSS modules.
- Behavior, the API client, messages and the token store are not touched, apart from the two texts in section 3: the pending text and the confirmations.

## 5. The CSS decision (recorded in `DECISIONS.md`)

| Alternative | Pros | Cons |
|---|---|---|
| **One global stylesheet with custom properties (chosen)** | No dependency, no build step, dark mode by redefining variables, easy to review | Global class names; relies on a few clear names |
| CSS Modules (built into Vite) | Scoped class names | More files and imports for about 10 components; little gain at this size |
| Tailwind or another framework | Fast styling | A new dependency and build configuration; ruled out by the request |
| CSS-in-JS (styled-components, Emotion) | Colocated styles | A runtime dependency; ruled out |

## 6. Tests

**Changed because the markup or text changed legitimately:**
- `format.test.ts`: duration outputs (new format).
- `StatusPanel.test.tsx`: the "Clocked in since …" text (now split into elements), the pending text, and the confirmation texts.
- `HistoryList.test.tsx`: cell contents (date, time and offset parts; new duration format).

The Zurich-time assertions and the zone tests (Asia/Jerusalem, America/New_York, UTC) stay, adapted to the new parts.

**New tests:**
- `zurichParts`: month table (all 12 months), fall-back pair with both offsets, an invalid month (`13`), and an unexpected string giving `null`.
- `formatDuration`: 0, 42, 59, 60, 3599, 3600 and 29103 seconds.
- Confirmation messages for clock-in and clock-out (exact text).
- Empty history state text.
- Password toggle: type `password`, then `text` after "Show", back after "Hide"; `aria-pressed` follows.
- Username has focus on first render.
- The offset is present in every history row.

Lint (including the clock ban) and build must pass.

## 7. Verification in a real browser

Headless Chrome through the DevTools protocol, as in step 6, against the Compose API and `npm run dev`. Widths: 1280 px and 360 px. Color schemes: light and dark (`Emulation.setEmulatedMedia` with `prefers-color-scheme`).

| State | How it is produced |
|---|---|
| Login | Fresh tab |
| Not clocked in, empty history | Demo account `marco.rossi` (0 shifts, checked) |
| Clocked in, populated history | `anna.keller` after a real clock-in |
| Pending | The real clock-in request held briefly with the DevTools `Fetch` domain, then released (stated in the report) |
| Error | A real `409` from a second tab with a stale screen |

Screenshots go to `docs/images/` (PNG, cropped to the page), and I will describe what each one shows. No passwords or tokens are visible in them: the password field is masked and empty.

## 8. Risks

| Risk | Mitigation |
|---|---|
| Breaking tested behavior while restyling | Behavior files untouched; the full suite runs after every commit |
| A month table bug shows a wrong date | A test for all 12 months; an invalid month falls back to the raw string |
| Contrast below AA in one theme | Calculated contrast ratios for the main pairs, listed in the report |
| Over the time-box | Priority order; priority 3 is trimmed first if needed |

## 9. Commit sequence (after approval)

1. `Approve plan 006b and record the CSS approach`
2. `Add readable Zurich date and time parts`
3. `Restyle the layout with CSS variables and dark mode` (header, cards, palette)
4. `Make the shift status the main element of the screen` (hero, spinner, confirmations, alerts)
5. `Improve the login form` (autofocus, password toggle, spinner)
6. `Fix the history layout on all screen widths`
7. `Add UI screenshots and record verification and log`
