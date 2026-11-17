import type { ApiFailure } from './api/client'

// Every user-visible error message, in one place (plan 006 section 6.2). The UI branches on
// status and code only; ProblemDetails title and detail are never read.

export const messages = {
  incorrectCredentials: 'Incorrect username or password.',
  enterCredentials: 'Enter your username and password.',
  sessionEnded: 'Your session has ended. Please log in again.',
  unreachable: 'Cannot reach the server. Check that it is running and try again.',
  alreadyClockedIn: 'You are already clocked in. The status has been refreshed.',
  notClockedIn: 'You are not clocked in. The status has been refreshed.',
  timeServiceUnavailable:
    'The time service is not available right now. Nothing was recorded. Please try again.',
  timeNotPlausible:
    'The time service returned a time that is earlier than your last recorded punch. Nothing was recorded. Please try again in a few minutes.',
  punchNoResponse:
    'Cannot reach the server. Your punch may not have been recorded. Check the status below before trying again.',
  punchNotConfirmed: (status: number) =>
    `The server did not confirm your punch (error ${status}). It may not have been recorded. Check the status below before trying again.`,
  punchUnexpected: (status: number) =>
    `Something went wrong (error ${status}). Your punch may not have been recorded. Check the status below before trying again.`,
  unexpected: (status: number) => `Something went wrong (error ${status}). Please try again.`,
  statusLoadFailed: 'Could not load your status.',
  historyLoadFailed: 'Could not load your shifts.',
} as const

/** 502, 503 or 504 without a code comes from a proxy or gateway, not from the API itself. */
function isGatewayWithoutCode(failure: ApiFailure): boolean {
  return failure.kind === 'http' && failure.code === undefined && [502, 503, 504].includes(failure.status)
}

function statusOf(failure: ApiFailure): number {
  return failure.kind === 'http' || failure.kind === 'malformed' ? failure.status : 0
}

export function loginFailureMessage(failure: ApiFailure): string {
  if (failure.kind === 'http' && failure.status === 401 && failure.code === 'INVALID_CREDENTIALS') {
    return messages.incorrectCredentials
  }
  if (failure.kind === 'http' && failure.status === 400 && failure.code === 'VALIDATION_FAILED') {
    return messages.enterCredentials
  }
  if (failure.kind === 'network' || isGatewayWithoutCode(failure)) {
    return messages.unreachable
  }
  return messages.unexpected(statusOf(failure))
}

/** For read-only calls: a 502, 503 or 504 without a code still means "server unreachable". */
export function readFailureMessage(failure: ApiFailure): string {
  if (failure.kind === 'network' || isGatewayWithoutCode(failure)) {
    return messages.unreachable
  }
  return messages.unexpected(statusOf(failure))
}

export interface PunchFailure {
  message: string
  /** Load the status once with a GET. Never a repeat of the punch. */
  refreshStatus: boolean
}

/**
 * Open item 19: only the two 503 codes guarantee that nothing was written. After a network
 * failure, any 500, or a 502/503/504 without a code, the outcome is unknown.
 */
export function punchFailure(failure: ApiFailure): PunchFailure | null {
  if (failure.kind === 'unauthorized') {
    return null // The session has ended; the app shows the login screen.
  }
  if (failure.kind === 'network') {
    return { message: messages.punchNoResponse, refreshStatus: true }
  }
  if (failure.kind === 'http') {
    const { status, code } = failure
    if (status === 409 && code === 'SHIFT_ALREADY_ACTIVE') {
      return { message: messages.alreadyClockedIn, refreshStatus: true }
    }
    if (status === 409 && code === 'NO_ACTIVE_SHIFT') {
      return { message: messages.notClockedIn, refreshStatus: true }
    }
    if (status === 503 && code === 'TIME_SERVICE_UNAVAILABLE') {
      return { message: messages.timeServiceUnavailable, refreshStatus: false }
    }
    if (status === 503 && code === 'TIME_NOT_PLAUSIBLE') {
      return { message: messages.timeNotPlausible, refreshStatus: false }
    }
    if (status === 500 || isGatewayWithoutCode(failure)) {
      return { message: messages.punchNotConfirmed(status), refreshStatus: true }
    }
  }
  return { message: messages.punchUnexpected(statusOf(failure)), refreshStatus: true }
}
