import {
  isCurrentShift,
  isLoginResponse,
  isShift,
  isShiftPage,
  type CurrentShift,
  type LoginResponse,
  type Shift,
  type ShiftPage,
} from './types'

// The only module that calls fetch (Decision 14). It adds the Authorization header, reads the
// ProblemDetails "code", and never throws for HTTP errors. The token is sent only in the
// Authorization header: never logged, never put in a URL.

export type ApiFailure =
  /** fetch rejected: no response at all. */
  | { kind: 'network' }
  /** 401 on an authenticated call. onUnauthorized has already been called. */
  | { kind: 'unauthorized' }
  /** An error status. code is the ProblemDetails "code", if there was one. */
  | { kind: 'http'; status: number; code: string | undefined }
  /** A success status whose body is not the expected JSON. */
  | { kind: 'malformed'; status: number }

export type ApiResult<T> = { ok: true; data: T } | { ok: false; failure: ApiFailure }

export interface ApiClient {
  login(username: string, password: string): Promise<ApiResult<LoginResponse>>
  getCurrentShift(): Promise<ApiResult<CurrentShift>>
  getShifts(page: number, pageSize: number): Promise<ApiResult<ShiftPage>>
  clockIn(): Promise<ApiResult<Shift>>
  clockOut(): Promise<ApiResult<Shift>>
}

export interface ApiClientOptions {
  getToken: () => string | null
  /** Called for a 401 on any call except login: the session has ended. */
  onUnauthorized: () => void
}

export function createApiClient({ getToken, onUnauthorized }: ApiClientOptions): ApiClient {
  async function authenticated<T>(
    method: 'GET' | 'POST',
    path: string,
    guard: (value: unknown) => value is T,
  ): Promise<ApiResult<T>> {
    const token = getToken()
    if (token === null) {
      onUnauthorized()
      return { ok: false, failure: { kind: 'unauthorized' } }
    }
    // No body and no Content-Type: the server takes the employee from the token and the time
    // from the time API. Nothing time-related or identity-related is ever sent.
    const response = await send(path, { method, headers: { Authorization: `Bearer ${token}` } })
    if (response === null) {
      return { ok: false, failure: { kind: 'network' } }
    }
    if (response.status === 401) {
      onUnauthorized()
      return { ok: false, failure: { kind: 'unauthorized' } }
    }
    return read(response, guard)
  }

  return {
    async login(username, password) {
      const response = await send('/api/auth/login', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ username, password }),
      })
      if (response === null) {
        return { ok: false, failure: { kind: 'network' } }
      }
      // A 401 here means wrong credentials, not an ended session.
      return read(response, isLoginResponse)
    },
    getCurrentShift: () => authenticated('GET', '/api/shifts/current', isCurrentShift),
    getShifts: (page, pageSize) =>
      authenticated(
        'GET',
        `/api/shifts?${new URLSearchParams({ page: String(page), pageSize: String(pageSize) })}`,
        isShiftPage,
      ),
    clockIn: () => authenticated('POST', '/api/shifts/clock-in', isShift),
    clockOut: () => authenticated('POST', '/api/shifts/clock-out', isShift),
  }
}

async function send(path: string, init: RequestInit): Promise<Response | null> {
  try {
    return await fetch(path, init)
  } catch {
    return null
  }
}

async function read<T>(response: Response, guard: (value: unknown) => value is T): Promise<ApiResult<T>> {
  const body = await readJson(response)
  if (response.ok) {
    return guard(body)
      ? { ok: true, data: body }
      : { ok: false, failure: { kind: 'malformed', status: response.status } }
  }
  const code =
    typeof body === 'object' && body !== null && 'code' in body && typeof body.code === 'string'
      ? body.code
      : undefined
  return { ok: false, failure: { kind: 'http', status: response.status, code } }
}

async function readJson(response: Response): Promise<unknown> {
  try {
    return await response.json()
  } catch {
    return undefined
  }
}
