// Display formatting without any clock and without Date or Intl (DECISIONS.md Decision 14).
// The API already converted every instant to Zurich time on the server, so the browser only
// rearranges the text. The browser's own time zone is never consulted.

// Exactly the format the API sends, for example 2026-11-17T11:05:13.450+01:00.
const zurichPattern = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2}):(\d{2})\.\d{3}([+-]\d{2}:\d{2})$/

const monthNames = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec']

export interface ZurichParts {
  /** "17 Nov 2026" */
  date: string
  /** "11:05" */
  time: string
  /** "UTC+01:00". Always shown: it tells the two passes of the autumn fall-back hour apart. */
  offset: string
  /** "17 Nov 2026 11:05:13 UTC+01:00", the full precision for a tooltip. */
  full: string
}

/** The parts of an API Zurich value, or null if the text is not in the expected shape. */
export function zurichParts(value: string): ZurichParts | null {
  const match = zurichPattern.exec(value)
  if (match === null) {
    return null
  }
  const [, year, month, day, hours, minutes, seconds, offset] = match
  const monthName = monthNames[Number(month) - 1]
  if (monthName === undefined) {
    return null
  }
  const date = `${Number(day)} ${monthName} ${year}`
  return {
    date,
    time: `${hours}:${minutes}`,
    offset: `UTC${offset}`,
    full: `${date} ${hours}:${minutes}:${seconds} UTC${offset}`,
  }
}

/**
 * Plain text for messages: "11:05 (17 Nov 2026, UTC+01:00)". A value in any other shape is
 * shown unchanged: it is still the server's text, never a value computed here.
 */
export function formatZurich(value: string): string {
  const parts = zurichParts(value)
  return parts === null ? value : `${parts.time} (${parts.date}, ${parts.offset})`
}

/**
 * 29103 becomes "8 h 05 min", 42 becomes "42 s". Minutes are floored, never rounded up, so the
 * display never claims more time than was worked. Integer arithmetic on durationSeconds only.
 */
export function formatDuration(seconds: number): string {
  if (!Number.isSafeInteger(seconds) || seconds < 0) {
    return String(seconds)
  }
  if (seconds < 60) {
    return `${seconds} s`
  }
  const hours = Math.floor(seconds / 3600)
  const minutes = Math.floor((seconds % 3600) / 60)
  return `${hours} h ${minutes.toString().padStart(2, '0')} min`
}
