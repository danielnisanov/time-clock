import { describe, expect, it, vi } from 'vitest'
import { formatDuration, formatZurich, zurichParts } from './format'

describe('zurichParts', () => {
  it('splits an API value into a readable date, time and offset', () => {
    expect(zurichParts('2026-11-17T11:05:13.450+01:00')).toEqual({
      date: '17 Nov 2026',
      time: '11:05',
      offset: 'UTC+01:00',
      full: '17 Nov 2026 11:05:13 UTC+01:00',
    })
  })

  it.each([
    ['01', 'Jan'],
    ['02', 'Feb'],
    ['03', 'Mar'],
    ['04', 'Apr'],
    ['05', 'May'],
    ['06', 'Jun'],
    ['07', 'Jul'],
    ['08', 'Aug'],
    ['09', 'Sep'],
    ['10', 'Oct'],
    ['11', 'Nov'],
    ['12', 'Dec'],
  ])('names month %s %s', (month, name) => {
    expect(zurichParts(`2026-${month}-05T08:00:00.000+01:00`)?.date).toBe(`5 ${name} 2026`)
  })

  it('keeps the two passes of the fall-back hour apart by their offsets', () => {
    expect(zurichParts('2026-10-25T02:30:00.000+02:00')).toMatchObject({ time: '02:30', offset: 'UTC+02:00' })
    expect(zurichParts('2026-10-25T02:30:00.000+01:00')).toMatchObject({ time: '02:30', offset: 'UTC+01:00' })
  })

  it.each(['', 'not a time', '2026-11-17T11:05:13Z', '2026-11-17T11:05:13+01:00', '2026-13-01T08:00:00.000+01:00', '2026-00-01T08:00:00.000+01:00'])(
    'returns null for an unexpected value %j',
    (value) => {
      expect(zurichParts(value)).toBeNull()
    },
  )
})

describe('formatZurich', () => {
  it.each([
    ['2026-11-17T11:05:13.450+01:00', '11:05 (17 Nov 2026, UTC+01:00)'],
    ['2026-06-04T14:59:59.999+02:00', '14:59 (4 Jun 2026, UTC+02:00)'],
    ['2026-10-25T02:30:00.000+02:00', '02:30 (25 Oct 2026, UTC+02:00)'],
    ['2026-10-25T02:30:00.000+01:00', '02:30 (25 Oct 2026, UTC+01:00)'],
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
describe.each(['Asia/Jerusalem', 'America/New_York', 'UTC'])('Zurich display in time zone %s', (zone) => {
  it('shows the Zurich value from the API, not a conversion to the local zone', () => {
    vi.stubEnv('TZ', zone)
    expect(Intl.DateTimeFormat().resolvedOptions().timeZone).toBe(zone)

    expect(zurichParts('2026-11-17T11:05:13.450+01:00')).toMatchObject({ date: '17 Nov 2026', time: '11:05', offset: 'UTC+01:00' })
    expect(zurichParts('2026-11-17T23:30:00.000+01:00')).toMatchObject({ date: '17 Nov 2026', time: '23:30' })
    expect(formatZurich('2026-10-25T02:30:00.000+02:00')).toBe('02:30 (25 Oct 2026, UTC+02:00)')
    expect(formatZurich('2026-10-25T02:30:00.000+01:00')).toBe('02:30 (25 Oct 2026, UTC+01:00)')
  })
})

describe('formatDuration', () => {
  it.each([
    [0, '0 s'],
    [1, '1 s'],
    [42, '42 s'],
    [59, '59 s'],
    [60, '0 h 01 min'],
    [119, '0 h 01 min'],
    [3599, '0 h 59 min'],
    [3600, '1 h 00 min'],
    [29103, '8 h 05 min'],
    [100 * 3600 + 61, '100 h 01 min'],
  ])('shows %i seconds as %s', (seconds, expected) => {
    expect(formatDuration(seconds)).toBe(expected)
  })

  it.each([-1, 1.5, Number.NaN])('shows an invalid value %s unchanged', (seconds) => {
    expect(formatDuration(seconds)).toBe(String(seconds))
  })
})
