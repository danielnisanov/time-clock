// The session lives in sessionStorage (Decision 13). Every storage access is wrapped in
// try/catch: if storage is unavailable, the session is kept in memory only, so the app still
// works until the page is reloaded. The token is never logged.

export interface Session {
  accessToken: string
  displayName: string
}

const storageKey = 'timeClock.session'

let memory: Session | null = null

export function loadSession(): Session | null {
  if (memory !== null) {
    return memory
  }
  try {
    const raw = sessionStorage.getItem(storageKey)
    const parsed: unknown = raw === null ? null : JSON.parse(raw)
    if (isSession(parsed)) {
      memory = parsed
    }
  } catch {
    // Storage unavailable or unreadable: continue without a stored session.
  }
  return memory
}

export function saveSession(session: Session): void {
  memory = session
  try {
    sessionStorage.setItem(storageKey, JSON.stringify(session))
  } catch {
    // Storage unavailable: the in-memory copy keeps the app working until a reload.
  }
}

export function clearSession(): void {
  memory = null
  try {
    sessionStorage.removeItem(storageKey)
  } catch {
    // Storage unavailable: nothing was stored there.
  }
}

function isSession(value: unknown): value is Session {
  return (
    typeof value === 'object' &&
    value !== null &&
    'accessToken' in value &&
    typeof value.accessToken === 'string' &&
    value.accessToken.length > 0 &&
    'displayName' in value &&
    typeof value.displayName === 'string'
  )
}
