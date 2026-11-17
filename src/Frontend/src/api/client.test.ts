import { describe, expect, it, vi } from 'vitest'
import { bare, installFetch, json, problem, sampleShiftActive } from '../test/fakeFetch'
import { createApiClient } from './client'

function client(token: string | null = 'token-abc') {
  const onUnauthorized = vi.fn()
  return { api: createApiClient({ getToken: () => token, onUnauthorized }), onUnauthorized }
}

describe('API client', () => {
  it('sends login credentials as JSON with exactly username and password', async () => {
    const requests = installFetch(() => json(200, { accessToken: 'token-abc', displayName: 'Anna Keller' }))
    const { api } = client(null)

    const result = await api.login('anna.keller', 'secret')

    expect(result).toEqual({ ok: true, data: { accessToken: 'token-abc', displayName: 'Anna Keller' } })
    expect(requests).toHaveLength(1)
    expect(requests[0].url).toBe('/api/auth/login')
    expect(requests[0].method).toBe('POST')
    expect(JSON.parse(String(requests[0].body))).toEqual({ username: 'anna.keller', password: 'secret' })
    expect(requests[0].headers.has('Authorization')).toBe(false)
  })

  it('treats a 401 on login as wrong credentials, not as an ended session', async () => {
    installFetch(() => problem(401, 'INVALID_CREDENTIALS'))
    const { api, onUnauthorized } = client(null)

    const result = await api.login('anna.keller', 'wrong')

    expect(result).toEqual({ ok: false, failure: { kind: 'http', status: 401, code: 'INVALID_CREDENTIALS' } })
    expect(onUnauthorized).not.toHaveBeenCalled()
  })

  it('adds the bearer token to authenticated calls, and only in the Authorization header', async () => {
    const requests = installFetch(() => json(200, { active: false, shift: null }))
    const { api } = client('token-abc')

    await api.getCurrentShift()

    expect(requests[0].headers.get('Authorization')).toBe('Bearer token-abc')
    expect(requests[0].url).not.toContain('token-abc')
  })

  it('calls onUnauthorized on a 401 from every authenticated call', async () => {
    installFetch(() => problem(401, 'UNAUTHENTICATED'))
    const { api, onUnauthorized } = client()

    const results = await Promise.all([api.getCurrentShift(), api.getShifts(1, 10), api.clockIn(), api.clockOut()])

    for (const result of results) {
      expect(result).toEqual({ ok: false, failure: { kind: 'unauthorized' } })
    }
    expect(onUnauthorized).toHaveBeenCalledTimes(4)
  })

  it('does not call the API without a token, and reports an ended session', async () => {
    const requests = installFetch(() => json(200, {}))
    const { api, onUnauthorized } = client(null)

    const result = await api.clockIn()

    expect(result).toEqual({ ok: false, failure: { kind: 'unauthorized' } })
    expect(requests).toHaveLength(0)
    expect(onUnauthorized).toHaveBeenCalledOnce()
  })

  it('reads the ProblemDetails code and ignores title and detail', async () => {
    installFetch(() => problem(409, 'SHIFT_ALREADY_ACTIVE'))

    const result = await client().api.clockIn()

    expect(result).toEqual({ ok: false, failure: { kind: 'http', status: 409, code: 'SHIFT_ALREADY_ACTIVE' } })
  })

  it('reports an error without a JSON body as a status without a code', async () => {
    installFetch(() => bare(502))

    const result = await client().api.getCurrentShift()

    expect(result).toEqual({ ok: false, failure: { kind: 'http', status: 502, code: undefined } })
  })

  it('reports a network failure when fetch rejects', async () => {
    installFetch(() => Promise.reject(new TypeError('Failed to fetch')))

    const result = await client().api.clockIn()

    expect(result).toEqual({ ok: false, failure: { kind: 'network' } })
  })

  it.each([
    ['not JSON', new Response('<html>', { status: 200 })],
    ['wrong shape', json(200, { id: 'x' })],
    ['active without a shift', json(200, { active: true, shift: null })],
  ])('reports a success response with an unexpected body (%s) as malformed', async (_, response) => {
    installFetch(() => response)

    const result = await client().api.getCurrentShift()

    expect(result).toEqual({ ok: false, failure: { kind: 'malformed', status: 200 } })
  })

  it('requests the history page with page and pageSize only', async () => {
    const requests = installFetch(() => json(200, { items: [sampleShiftActive], page: 2, pageSize: 10, totalCount: 11 }))

    const result = await client().api.getShifts(2, 10)

    expect(result.ok).toBe(true)
    expect(requests[0].url).toBe('/api/shifts?page=2&pageSize=10')
  })
})
