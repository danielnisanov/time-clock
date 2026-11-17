import { describe, expect, it } from 'vitest'
import { loginFailureMessage, messages, punchFailure, readFailureMessage } from './messages'

describe('punchFailure', () => {
  it.each([
    [409, 'SHIFT_ALREADY_ACTIVE', messages.alreadyClockedIn, true],
    [409, 'NO_ACTIVE_SHIFT', messages.notClockedIn, true],
    [503, 'TIME_SERVICE_UNAVAILABLE', messages.timeServiceUnavailable, false],
    [503, 'TIME_NOT_PLAUSIBLE', messages.timeNotPlausible, false],
  ])('%i %s gives its message (refresh: %s)', (status, code, message, refreshStatus) => {
    expect(punchFailure({ kind: 'http', status, code })).toEqual({ message, refreshStatus })
  })

  // Open item 19: the outcome is unknown, so never "Nothing was recorded".
  it.each([
    [500, 'INTERNAL_ERROR'],
    [500, undefined],
    [502, undefined],
    [503, undefined],
    [504, undefined],
  ])('%i with code %s means outcome unknown and refreshes the status', (status, code) => {
    const result = punchFailure({ kind: 'http', status, code })

    expect(result).toEqual({ message: messages.punchNotConfirmed(status), refreshStatus: true })
    expect(result?.message).toContain('may not have been recorded')
    expect(result?.message).not.toContain('Nothing was recorded')
  })

  it('treats a network failure as outcome unknown', () => {
    expect(punchFailure({ kind: 'network' })).toEqual({ message: messages.punchNoResponse, refreshStatus: true })
  })

  it.each([
    [{ kind: 'http', status: 404, code: 'NOT_FOUND' }, 404],
    [{ kind: 'http', status: 503, code: 'SOMETHING_NEW' }, 503],
    [{ kind: 'http', status: 400, code: undefined }, 400],
    [{ kind: 'malformed', status: 200 }, 200],
  ] as const)('treats an unexpected response as outcome unknown (%j)', (failure, status) => {
    expect(punchFailure(failure)).toEqual({ message: messages.punchUnexpected(status), refreshStatus: true })
  })

  it('leaves an ended session to the app', () => {
    expect(punchFailure({ kind: 'unauthorized' })).toBeNull()
  })
})

describe('readFailureMessage', () => {
  it.each([502, 503, 504])('%i without a code means the server is unreachable', (status) => {
    expect(readFailureMessage({ kind: 'http', status, code: undefined })).toBe(messages.unreachable)
  })

  it('treats a network failure as unreachable', () => {
    expect(readFailureMessage({ kind: 'network' })).toBe(messages.unreachable)
  })

  it.each([
    [{ kind: 'http', status: 500, code: 'INTERNAL_ERROR' }, 500],
    [{ kind: 'http', status: 503, code: 'TIME_SERVICE_UNAVAILABLE' }, 503],
    [{ kind: 'malformed', status: 200 }, 200],
  ] as const)('shows other failures as unexpected (%j)', (failure, status) => {
    expect(readFailureMessage(failure)).toBe(messages.unexpected(status))
  })
})

describe('loginFailureMessage', () => {
  it.each([
    [{ kind: 'http', status: 401, code: 'INVALID_CREDENTIALS' }, messages.incorrectCredentials],
    [{ kind: 'http', status: 400, code: 'VALIDATION_FAILED' }, messages.enterCredentials],
    [{ kind: 'network' }, messages.unreachable],
    [{ kind: 'http', status: 502, code: undefined }, messages.unreachable],
    [{ kind: 'http', status: 500, code: 'INTERNAL_ERROR' }, messages.unexpected(500)],
    [{ kind: 'malformed', status: 200 }, messages.unexpected(200)],
  ] as const)('%j gives its message', (failure, message) => {
    expect(loginFailureMessage(failure)).toBe(message)
  })
})
