import { act, fireEvent, render, screen, within } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'
import App from '../App'
import { messages } from '../messages'
import {
  bare,
  deferred,
  installFetch,
  json,
  problem,
  sampleShiftActive,
  sampleShiftClosed,
  type RecordedRequest,
} from '../test/fakeFetch'

const storageKey = 'timeClock.session'
const notActive = { active: false, shift: null }
const active = { active: true, shift: sampleShiftActive }

type Route = (request: RecordedRequest) => Response | Promise<Response>

/** Routes by "METHOD path". The status defaults to the given state; history to an empty page. */
function server(current: object, routes: Record<string, Route> = {}) {
  return installFetch((request) => {
    const key = `${request.method} ${request.url.split('?')[0]}`
    const route = routes[key]
    if (route !== undefined) {
      return route(request)
    }
    if (key === 'GET /api/shifts/current') {
      return json(200, current)
    }
    if (key === 'GET /api/shifts') {
      return json(200, { items: [], page: 1, pageSize: 10, totalCount: 0 })
    }
    throw new Error(`Unexpected request ${key}`)
  })
}

function signedIn() {
  sessionStorage.setItem(storageKey, JSON.stringify({ accessToken: 'token-abc', displayName: 'Anna Keller' }))
  render(<App />)
}

function statusRegion() {
  return within(screen.getByRole('region', { name: 'Current status' }))
}

const count = (requests: RecordedRequest[], method: string, url: string) =>
  requests.filter((r) => r.method === method && r.url === url).length

/** The status card shows the Zurich clock-in time 11:05 of sampleShiftActive, its date and the offset. */
async function expectClockedInSince1105() {
  expect(await screen.findByText('Clocked in since 11:05')).toBeTruthy()
  const detail = statusRegion().getByText('17 Nov 2026 · Zurich time (UTC+01:00)')
  expect(detail.getAttribute('title')).toBe('17 Nov 2026 11:05:13 UTC+01:00, Zurich time')
}

describe('status', () => {
  it('shows "not clocked in" with only the Clock in button', async () => {
    server(notActive)
    signedIn()

    expect(await screen.findByText('You are not clocked in.')).toBeTruthy()
    expect(statusRegion().getByText('Times are recorded in Zurich time (Europe/Zurich) by the time service.')).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Clock in' })).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'Clock out' })).toBeNull()
  })

  it('shows an active shift with only the Zurich clock-in time and no duration', async () => {
    server(active)
    signedIn()

    await expectClockedInSince1105()
    expect(screen.getByRole('button', { name: 'Clock out' })).toBeTruthy()
    const text = screen.getByRole('region', { name: 'Current status' }).textContent ?? ''
    expect(text).not.toMatch(/\d+ h \d{2} min/)
    expect(text).not.toMatch(/duration/i)
  })

  it.each(['Asia/Jerusalem', 'America/New_York'])(
    'shows the Zurich clock-in time when the browser runs in %s',
    async (zone) => {
      vi.stubEnv('TZ', zone)
      expect(Intl.DateTimeFormat().resolvedOptions().timeZone).toBe(zone)
      server(active)
      signedIn()

      await expectClockedInSince1105()
    },
  )

  it('shows a load failure with a Try again button that reloads the status', async () => {
    let failures = 1
    server(notActive, {
      'GET /api/shifts/current': () => (failures-- > 0 ? bare(502) : json(200, notActive)),
    })
    signedIn()

    expect((await statusRegion().findByRole('alert')).textContent).toBe(
      `${messages.statusLoadFailed} ${messages.unreachable}`,
    )
    fireEvent.click(statusRegion().getByRole('button', { name: 'Try again' }))
    expect(await screen.findByText('You are not clocked in.')).toBeTruthy()
  })
})

describe('punch requests', () => {
  it.each([
    ['Clock in', '/api/shifts/clock-in', notActive, () => json(200, sampleShiftActive)],
    ['Clock out', '/api/shifts/clock-out', active, () => json(200, sampleShiftClosed)],
  ])('%s sends a POST with no body, no time and no employee id', async (button, url, current, answer) => {
    const requests = server(current, { [`POST ${url}`]: answer })
    signedIn()

    fireEvent.click(await screen.findByRole('button', { name: button }))
    await statusRegion().findByRole('status')

    const punches = requests.filter((r) => r.method === 'POST')
    expect(punches).toHaveLength(1)
    const [request] = punches
    expect(request.url).toBe(url)
    expect(request.hasBody).toBe(false)
    expect(request.body).toBeUndefined()
    expect(request.headers.has('Content-Type')).toBe(false)
    expect([...request.headers.keys()]).toEqual(['authorization'])
    expect(request.headers.get('Authorization')).toBe('Bearer token-abc')
  })

  it('clocks in and shows the Zurich time from the response', async () => {
    server(notActive, { 'POST /api/shifts/clock-in': () => json(200, sampleShiftActive) })
    signedIn()

    fireEvent.click(await screen.findByRole('button', { name: 'Clock in' }))

    expect((await statusRegion().findByRole('status')).textContent).toBe('Clocked in at 11:05 (17 Nov 2026, UTC+01:00).')
    await expectClockedInSince1105()
    expect(screen.getByRole('button', { name: 'Clock out' })).toBeTruthy()
  })

  it('clocks out and shows the time and the duration from the response', async () => {
    server(active, { 'POST /api/shifts/clock-out': () => json(200, sampleShiftClosed) })
    signedIn()

    fireEvent.click(await screen.findByRole('button', { name: 'Clock out' }))

    expect((await statusRegion().findByRole('status')).textContent).toBe(
      'Clocked out at 19:10 (17 Nov 2026, UTC+01:00). Shift duration: 8 h 05 min.',
    )
    expect(screen.getByText('You are not clocked in.')).toBeTruthy()
  })

  it('disables the button and Log out and says it is contacting the time service while pending', async () => {
    const pending = deferred()
    server(notActive, { 'POST /api/shifts/clock-in': () => pending.promise })
    signedIn()

    fireEvent.click(await screen.findByRole('button', { name: 'Clock in' }))

    expect((screen.getByRole('button', { name: 'Clock in' }) as HTMLButtonElement).disabled).toBe(true)
    expect((screen.getByRole('button', { name: 'Log out' }) as HTMLButtonElement).disabled).toBe(true)
    expect(screen.getByText('Contacting the time service. This can take a few seconds.')).toBeTruthy()

    pending.release(json(200, sampleShiftActive))
    expect(await screen.findByRole('button', { name: 'Clock out' })).toBeTruthy()
    expect((screen.getByRole('button', { name: 'Log out' }) as HTMLButtonElement).disabled).toBe(false)
  })

  it('sends exactly one request for a double click that arrives before the re-render', async () => {
    const pending = deferred()
    const requests = server(notActive, { 'POST /api/shifts/clock-in': () => pending.promise })
    signedIn()
    const button = await screen.findByRole('button', { name: 'Clock in' })

    // Both clicks inside one act: React has not re-rendered, so the button is still enabled.
    act(() => {
      button.click()
      button.click()
    })

    expect(count(requests, 'POST', '/api/shifts/clock-in')).toBe(1)
    await act(async () => pending.release(json(200, sampleShiftActive)))
    expect(count(requests, 'POST', '/api/shifts/clock-in')).toBe(1)
  })
})

describe('punch errors', () => {
  it.each([
    ['Clock in', 'clock-in', notActive, problem(409, 'SHIFT_ALREADY_ACTIVE'), messages.alreadyClockedIn, true],
    ['Clock out', 'clock-out', active, problem(409, 'NO_ACTIVE_SHIFT'), messages.notClockedIn, true],
    ['Clock in', 'clock-in', notActive, problem(503, 'TIME_SERVICE_UNAVAILABLE'), messages.timeServiceUnavailable, false],
    ['Clock out', 'clock-out', active, problem(503, 'TIME_SERVICE_UNAVAILABLE'), messages.timeServiceUnavailable, false],
    ['Clock in', 'clock-in', notActive, problem(503, 'TIME_NOT_PLAUSIBLE'), messages.timeNotPlausible, false],
    ['Clock out', 'clock-out', active, problem(503, 'TIME_NOT_PLAUSIBLE'), messages.timeNotPlausible, false],
    ['Clock in', 'clock-in', notActive, problem(404, 'NOT_FOUND'), messages.punchUnexpected(404), true],
    ['Clock in', 'clock-in', notActive, problem(503, 'SOMETHING_NEW'), messages.punchUnexpected(503), true],
    ['Clock in', 'clock-in', notActive, json(200, { unexpected: true }), messages.punchUnexpected(200), true],
  ])('%s answered %#: shows its message', async (button, path, current, response, message, refreshes) => {
    const requests = server(current, { [`POST /api/shifts/${path}`]: () => response })
    signedIn()

    fireEvent.click(await screen.findByRole('button', { name: button }))

    expect((await statusRegion().findByRole('alert')).textContent).toBe(message)
    expect(count(requests, 'GET', '/api/shifts/current')).toBe(refreshes ? 2 : 1)
    expect(count(requests, 'POST', `/api/shifts/${path}`)).toBe(1)
  })

  // Open item 19: the outcome is unknown, so the status is refreshed exactly once and the punch
  // is never repeated. Only the two 503 codes say "Nothing was recorded".
  const unknownOutcomes: Array<[string, () => Response | Promise<Response>, string]> = [
    ['500 INTERNAL_ERROR', () => problem(500, 'INTERNAL_ERROR'), messages.punchNotConfirmed(500)],
    ['500 without a code', () => bare(500), messages.punchNotConfirmed(500)],
    ['502 without a code', () => bare(502), messages.punchNotConfirmed(502)],
    ['503 without a code', () => bare(503), messages.punchNotConfirmed(503)],
    ['504 without a code', () => bare(504), messages.punchNotConfirmed(504)],
    ['no response', () => Promise.reject(new TypeError('Failed to fetch')), messages.punchNoResponse],
  ]
  const punches: Array<[string, string, object]> = [
    ['clock-in', 'Clock in', notActive],
    ['clock-out', 'Clock out', active],
  ]

  it.each(punches.flatMap(([path, button, current]) => unknownOutcomes.map(([name, answer, message]) => ({ path, button, current, name, answer, message }))))(
    '$path answered $name: outcome unknown, one status refresh, never a repeat',
    async ({ path, button, current, answer, message }) => {
      const requests = server(current, { [`POST /api/shifts/${path}`]: answer })
      signedIn()

      fireEvent.click(await screen.findByRole('button', { name: button }))

      const alert = await statusRegion().findByRole('alert')
      expect(alert.textContent).toBe(message)
      expect(alert.textContent).toContain('may not have been recorded')
      expect(alert.textContent).not.toContain('Nothing was recorded')
      await vi.waitFor(() => expect(count(requests, 'GET', '/api/shifts/current')).toBe(2))
      expect(requests.filter((r) => r.method === 'POST')).toHaveLength(1)
    },
  )
})

describe('session end', () => {
  it.each([
    ['loading the status', {}],
    ['clocking in', { 'GET /api/shifts/current': () => json(200, notActive) }],
  ])('a 401 while %s clears the session and shows the login screen', async (_, routes) => {
    const unauthorized = () => problem(401, 'UNAUTHENTICATED')
    server(notActive, {
      'GET /api/shifts/current': unauthorized,
      'POST /api/shifts/clock-in': unauthorized,
      ...routes,
    })
    signedIn()

    if ('GET /api/shifts/current' in routes) {
      fireEvent.click(await screen.findByRole('button', { name: 'Clock in' }))
    }

    expect((await screen.findByRole('status')).textContent).toBe(messages.sessionEnded)
    expect(screen.getByRole('button', { name: 'Log in' })).toBeTruthy()
    expect(sessionStorage.getItem(storageKey)).toBeNull()
  })
})
