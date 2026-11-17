import { describe, expect, it, vi } from 'vitest'
import { formatDuration, formatZurich } from './format'

describe('formatZurich', () => {
  it.each([
    ['2026-11-17T11:05:13.450+01:00', '2026-11-17 11:05:13 (UTC+01:00)'],
    ['2026-06-04T14:59:59.999+02:00', '2026-06-04 14:59:59 (UTC+02:00)'],
    // The autumn fall-back hour: the same wall time twice, told apart by the offset.
    ['2026-10-25T02:30:00.000+02:00', '2026-10-25 02:30:00 (UTC+02:00)'],
    ['2026-10-25T02:30:00.000+01:00', '2026-10-25 02:30:00 (UTC+01:00)'],
  ])('shows %s as %s', (value, expected) => {
    expect(formatZurich(value)).toBe(expected)
  })

  it.each(['', 'not a time', '2026-11-17T11:05:13Z', '2026-11-17T11:05:13+01:00'])(
    'shows an unexpected value %j unchanged',
    (value) => {
      expect(formatZurich(value)).toBe(value)
    },
  )
})

// The displayed time must be the Zurich value whatever the browser's zone is. Each test first
// proves that the zone change really took effect, so it cannot pass in the wrong zone by accident.
describe.each(['Asia/Jerusalem', 'America/New_York', 'UTC'])('formatZurich in time zone %s', (zone) => {
  it('shows the Zurich value from the API, not a conversion to the local zone', () => {
    vi.stubEnv('TZ', zone)
    expect(Intl.DateTimeFormat().resolvedOptions().timeZone).toBe(zone)

    expect(formatZurich('2026-11-17T11:05:13.450+01:00')).toBe('2026-11-17 11:05:13 (UTC+01:00)')
    expect(formatZurich('2026-10-25T02:30:00.000+02:00')).toBe('2026-10-25 02:30:00 (UTC+02:00)')
    expect(formatZurich('2026-10-25T02:30:00.000+01:00')).toBe('2026-10-25 02:30:00 (UTC+01:00)')
  })
})

describe('formatDuration', () => {
  it.each([
    [0, '0 h 00 min 00 s'],
    [1, '0 h 00 min 01 s'],
    [59, '0 h 00 min 59 s'],
    [3600, '1 h 00 min 00 s'],
    [29103, '8 h 05 min 03 s'],
    [100 * 3600 + 61, '100 h 01 min 01 s'],
  ])('shows %i seconds as %s', (seconds, expected) => {
    expect(formatDuration(seconds)).toBe(expected)
  })

  it.each([-1, 1.5, Number.NaN])('shows an invalid value %s unchanged', (seconds) => {
    expect(formatDuration(seconds)).toBe(String(seconds))
  })
})
