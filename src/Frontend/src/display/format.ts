// Display formatting without any clock and without Date or Intl (DECISIONS.md Decision 14).
// The API already converted every instant to Zurich time on the server, so the browser only
// rearranges the text. The browser's own time zone is never consulted.

// Exactly the format the API sends, for example 2026-11-17T11:05:13.450+01:00.
const zurichPattern = /^(\d{4}-\d{2}-\d{2})T(\d{2}:\d{2}:\d{2})\.\d{3}([+-]\d{2}:\d{2})$/

/**
 * 2026-11-17T11:05:13.450+01:00 becomes "2026-11-17 11:05:13 (UTC+01:00)". The offset is always
 * shown, so the two passes of the autumn fall-back hour stay distinguishable. A value in any
 * other shape is shown unchanged: it is still the server's text, never a value computed here.
 */
export function formatZurich(value: string): string {
  const match = zurichPattern.exec(value)
  if (match === null) {
    return value
  }
  const [, date, time, offset] = match
  return `${date} ${time} (UTC${offset})`
}

/** 29103 becomes "8 h 05 min 03 s". Integer arithmetic on the API's durationSeconds only. */
export function formatDuration(seconds: number): string {
  if (!Number.isSafeInteger(seconds) || seconds < 0) {
    return String(seconds)
  }
  const hours = Math.floor(seconds / 3600)
  const minutes = Math.floor((seconds % 3600) / 60)
  const rest = seconds % 60
  return `${hours} h ${pad(minutes)} min ${pad(rest)} s`
}

function pad(value: number): string {
  return value.toString().padStart(2, '0')
}
