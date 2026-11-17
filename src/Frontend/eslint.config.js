import js from '@eslint/js'
import globals from 'globals'
import reactHooks from 'eslint-plugin-react-hooks'
import reactRefresh from 'eslint-plugin-react-refresh'
import tseslint from 'typescript-eslint'
import { defineConfig, globalIgnores } from 'eslint/config'

// CLAUDE.md rule 1 and DECISIONS.md Decisions 9 and 14: the browser never reads a clock.
// The whole Date global is banned, not only Date.now() and new Date(): Date() called as a
// function also returns the current time, and an alias (const D = Date) would bypass a
// narrower rule. The frontend needs no Date at all, because it shows the API's Zurich strings.
const clockMessage =
  'CLAUDE.md rule 1: the frontend never reads a clock. Show the time values returned by the API.'

const bannedClockGlobals = [{ name: 'Date', message: clockMessage }]

const bannedClockProperties = [
  { object: 'window', property: 'Date', message: clockMessage },
  { object: 'globalThis', property: 'Date', message: clockMessage },
  { object: 'self', property: 'Date', message: clockMessage },
  { object: 'performance', property: 'now', message: clockMessage },
  { object: 'Temporal', property: 'Now', message: clockMessage },
]

// format() and formatToParts() without an argument format the current time.
const bannedIntlDateTimeFormat = {
  object: 'Intl',
  property: 'DateTimeFormat',
  message: clockMessage,
}

const htmlMessage =
  'DECISIONS.md Decision 13: no HTML injection. Render values as text so React escapes them.'

export default defineConfig([
  globalIgnores(['dist']),
  {
    files: ['**/*.{ts,tsx}'],
    extends: [
      js.configs.recommended,
      tseslint.configs.recommended,
      reactHooks.configs.flat.recommended,
      reactRefresh.configs.vite,
    ],
    languageOptions: {
      globals: globals.browser,
    },
    rules: {
      'no-restricted-globals': ['error', ...bannedClockGlobals],
      'no-restricted-properties': ['error', ...bannedClockProperties, bannedIntlDateTimeFormat],
      // DECISIONS.md Decision 13: the token is in sessionStorage, so HTML injection must not be
      // possible. API values are rendered only as text, which React escapes.
      'no-restricted-syntax': [
        'error',
        {
          selector: "JSXAttribute[name.name='dangerouslySetInnerHTML']",
          message: htmlMessage,
        },
        {
          selector: "AssignmentExpression > MemberExpression.left[property.name=/^(innerHTML|outerHTML)$/]",
          message: htmlMessage,
        },
        {
          selector: "CallExpression[callee.property.name='insertAdjacentHTML']",
          message: htmlMessage,
        },
      ],
    },
  },
  {
    // Tests may read the resolved time zone (Intl.DateTimeFormat().resolvedOptions().timeZone)
    // to prove which zone they run in. That reads no clock. Everything else stays banned.
    files: ['**/*.test.{ts,tsx}'],
    rules: {
      'no-restricted-properties': ['error', ...bannedClockProperties],
    },
  },
])
