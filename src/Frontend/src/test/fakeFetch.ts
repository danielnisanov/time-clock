import { vi } from 'vitest'

// Test helper: replaces fetch with a stub that records every request exactly as the app sent it
// and answers from a scripted handler. No network, no mock server.

export interface RecordedRequest {
  url: string
  method: string
  headers: Headers
  body: RequestInit['body']
  hasBody: boolean
}

export type Handler = (request: RecordedRequest) => Response | Promise<Response>

export function installFetch(handler: Handler): RecordedRequest[] {
  const requests: RecordedRequest[] = []
  vi.stubGlobal(
    'fetch',
    vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const request: RecordedRequest = {
        url: String(input),
        method: init?.method ?? 'GET',
        headers: new Headers(init?.headers),
        body: init?.body,
        hasBody: init !== undefined && 'body' in init,
      }
      requests.push(request)
      return handler(request)
    }),
  )
  return requests
}

export function json(status: number, body: unknown): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  })
}

/** A ProblemDetails response like the API's, with an optional stable code. */
export function problem(status: number, code?: string): Response {
  return new Response(
    JSON.stringify({ title: 'Ignored by the UI', detail: 'Ignored by the UI', status, ...(code ? { code } : {}) }),
    { status, headers: { 'Content-Type': 'application/problem+json' } },
  )
}

/** A gateway error without a ProblemDetails body, like the Vite proxy's 502. */
export function bare(status: number): Response {
  return new Response('', { status })
}

/** A response that never arrives until release() is called. */
export function deferred(): { promise: Promise<Response>; release: (response: Response) => void } {
  let release: (response: Response) => void = () => {}
  const promise = new Promise<Response>((resolve) => {
    release = resolve
  })
  return { promise, release }
}

export const sampleShiftActive = {
  id: 7,
  clockInUtc: '2026-11-17T10:05:13.450Z',
  clockOutUtc: null,
  clockInZurich: '2026-11-17T11:05:13.450+01:00',
  clockOutZurich: null,
  durationSeconds: null,
}

export const sampleShiftClosed = {
  id: 7,
  clockInUtc: '2026-11-17T10:05:13.450Z',
  clockOutUtc: '2026-11-17T18:10:16.450Z',
  clockInZurich: '2026-11-17T11:05:13.450+01:00',
  clockOutZurich: '2026-11-17T19:10:16.450+01:00',
  durationSeconds: 29103,
}
