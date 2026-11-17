import { fireEvent, render, screen, within } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'
import App from '../App'
import { messages } from '../messages'
import {
  bare,
  installFetch,
  json,
  problem,
  sampleShiftActive,
  sampleShiftClosed,
  type RecordedRequest,
} from '../test/fakeFetch'

const storageKey = 'timeClock.session'

function closedShift(id: number) {
  return { ...sampleShiftClosed, id }
}

type Route = (request: RecordedRequest) => Response | Promise<Response>

function server(history: Route, routes: Record<string, Route> = {}) {
  return installFetch((request) => {
    const key = `${request.method} ${request.url.split('?')[0]}`
    if (routes[key] !== undefined) {
      return routes[key](request)
    }
    if (key === 'GET /api/shifts/current') {
      return json(200, { active: false, shift: null })
    }
    if (key === 'GET /api/shifts') {
      return history(request)
    }
    throw new Error(`Unexpected request ${key}`)
  })
}

function signedIn() {
  sessionStorage.setItem(storageKey, JSON.stringify({ accessToken: 'token-abc', displayName: 'Anna Keller' }))
  render(<App />)
}

function historyRegion() {
  return within(screen.getByRole('region', { name: 'Your shifts' }))
}

const historyRequests = (requests: RecordedRequest[]) =>
  requests.filter((r) => r.method === 'GET' && r.url.startsWith('/api/shifts?')).map((r) => r.url)

describe('history', () => {
  it('shows the empty state', async () => {
    server(() => json(200, { items: [], page: 1, pageSize: 10, totalCount: 0 }))
    signedIn()

    expect(await historyRegion().findByText('No shifts yet.')).toBeTruthy()
    expect(historyRegion().getByText('Your shifts appear here after you clock in.')).toBeTruthy()
    expect(historyRegion().queryByRole('table')).toBeNull()
    expect(historyRegion().queryByRole('navigation')).toBeNull()
  })

  it('shows the UTC offset in every row, with the full value in a tooltip', async () => {
    const fallBack = {
      ...sampleShiftClosed,
      id: 9,
      clockInZurich: '2026-10-25T02:30:00.000+02:00',
      clockOutZurich: '2026-10-25T02:30:00.000+01:00',
      durationSeconds: 3600,
    }
    server(() => json(200, { items: [sampleShiftActive, fallBack], page: 1, pageSize: 10, totalCount: 2 }))
    signedIn()

    const rows = (await historyRegion().findAllByRole('row')).slice(1)
    for (const row of rows) {
      expect(row.querySelector('.offset')?.textContent).toMatch(/^UTC[+-]\d{2}:\d{2}$/)
    }
    // The two passes of the fall-back hour: same wall time, told apart by the offset.
    const times = [...rows[1].querySelectorAll('.zurich-time')]
    expect(times.map((t) => t.textContent)).toEqual(['25 Oct 2026 02:30 UTC+02:00', '25 Oct 2026 02:30 UTC+01:00'])
    expect(times.map((t) => t.getAttribute('title'))).toEqual([
      '25 Oct 2026 02:30:00 UTC+02:00, Zurich time',
      '25 Oct 2026 02:30:00 UTC+01:00, Zurich time',
    ])
    expect(rows[1].lastElementChild?.textContent).toBe('1 h 00 min')
  })

  it('shows Zurich times and durations from the API, and "In progress" for the active shift', async () => {
    server(() => json(200, { items: [sampleShiftActive, closedShift(6)], page: 1, pageSize: 10, totalCount: 2 }))
    signedIn()

    const rows = await historyRegion().findAllByRole('row')
    expect(rows.map((row) => [...row.querySelectorAll('th, td')].map((cell) => cell.textContent))).toEqual([
      ['Clock in (Zurich time)', 'Clock out (Zurich time)', 'Duration'],
      ['17 Nov 2026 11:05 UTC+01:00', '—', 'In progress'],
      ['17 Nov 2026 11:05 UTC+01:00', '17 Nov 2026 19:10 UTC+01:00', '8 h 05 min'],
    ])
  })

  it('pages with Previous and Next, sending only page and pageSize', async () => {
    const requests = server((request) => {
      const page = new URL(request.url, 'http://test').searchParams.get('page')
      return page === '2'
        ? json(200, { items: [closedShift(1)], page: 2, pageSize: 10, totalCount: 11 })
        : json(200, { items: Array.from({ length: 10 }, (_, i) => closedShift(i + 2)), page: 1, pageSize: 10, totalCount: 11 })
    })
    signedIn()

    expect(await historyRegion().findByText('Page 1 of 2')).toBeTruthy()
    const previous = historyRegion().getByRole('button', { name: 'Previous' }) as HTMLButtonElement
    expect(previous.disabled).toBe(true)

    fireEvent.click(historyRegion().getByRole('button', { name: 'Next' }))

    expect(await historyRegion().findByText('Page 2 of 2')).toBeTruthy()
    expect((historyRegion().getByRole('button', { name: 'Next' }) as HTMLButtonElement).disabled).toBe(true)
    expect(historyRequests(requests)).toEqual(['/api/shifts?page=1&pageSize=10', '/api/shifts?page=2&pageSize=10'])

    fireEvent.click(historyRegion().getByRole('button', { name: 'Previous' }))
    expect(await historyRegion().findByText('Page 1 of 2')).toBeTruthy()
  })

  it.each([
    ['502 without a code', () => bare(502), messages.unreachable],
    ['503 without a code', () => bare(503), messages.unreachable],
    ['504 without a code', () => bare(504), messages.unreachable],
    ['no response', () => Promise.reject(new TypeError('Failed to fetch')), messages.unreachable],
    ['500', () => problem(500, 'INTERNAL_ERROR'), messages.unexpected(500)],
  ])('shows a load failure (%s) with a Try again button', async (_, failure, message) => {
    let failures = 1
    server(() => (failures-- > 0 ? failure() : json(200, { items: [], page: 1, pageSize: 10, totalCount: 0 })))
    signedIn()

    expect((await historyRegion().findByRole('alert')).textContent).toBe(`${messages.historyLoadFailed} ${message}`)
    fireEvent.click(historyRegion().getByRole('button', { name: 'Try again' }))
    expect(await historyRegion().findByText('No shifts yet.')).toBeTruthy()
  })

  it('reloads after a clock-in', async () => {
    const requests = server(() => json(200, { items: [], page: 1, pageSize: 10, totalCount: 0 }), {
      'POST /api/shifts/clock-in': () => json(200, sampleShiftActive),
    })
    signedIn()
    await historyRegion().findByText('No shifts yet.')

    fireEvent.click(screen.getByRole('button', { name: 'Clock in' }))

    await screen.findByText('Clocked in at 11:05 (17 Nov 2026, UTC+01:00).')
    // The reload is sent by an effect after the render that shows the confirmation: wait for it.
    await vi.waitFor(() => expect(historyRequests(requests)).toHaveLength(2))
  })

  it('ends the session on a 401', async () => {
    server(() => problem(401, 'UNAUTHENTICATED'))
    signedIn()

    expect(await screen.findByText(messages.sessionEnded)).toBeTruthy()
    expect(sessionStorage.getItem(storageKey)).toBeNull()
  })
})
