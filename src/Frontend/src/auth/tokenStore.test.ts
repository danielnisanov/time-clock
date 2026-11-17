import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { clearSession, loadSession, saveSession } from './tokenStore'

const session = { accessToken: 'token-abc', displayName: 'Anna Keller' }
const storageKey = 'timeClock.session'

function throwingStorage(): Storage {
  const fail = () => {
    throw new DOMException('The operation is insecure.', 'SecurityError')
  }
  return {
    length: 0,
    clear: fail,
    getItem: fail,
    key: fail,
    removeItem: fail,
    setItem: fail,
  }
}

describe('tokenStore', () => {
  beforeEach(() => {
    clearSession()
    sessionStorage.clear()
  })

  afterEach(() => {
    clearSession()
  })

  it('stores the session in sessionStorage', () => {
    saveSession(session)

    expect(JSON.parse(sessionStorage.getItem(storageKey) ?? 'null')).toEqual(session)
    expect(loadSession()).toEqual(session)
  })

  it('restores a stored session, as after a page reload', () => {
    sessionStorage.setItem(storageKey, JSON.stringify(session))

    expect(loadSession()).toEqual(session)
  })

  it('removes the session from sessionStorage on clear', () => {
    saveSession(session)

    clearSession()

    expect(sessionStorage.getItem(storageKey)).toBeNull()
    expect(loadSession()).toBeNull()
  })

  it('ignores a stored value with the wrong shape', () => {
    sessionStorage.setItem(storageKey, '{"accessToken":42}')

    expect(loadSession()).toBeNull()
  })

  it('ignores a stored value that is not JSON', () => {
    sessionStorage.setItem(storageKey, '{')

    expect(loadSession()).toBeNull()
  })

  it('keeps the session in memory when storage throws on every access', () => {
    vi.stubGlobal('sessionStorage', throwingStorage())

    expect(() => saveSession(session)).not.toThrow()
    expect(loadSession()).toEqual(session)
    expect(() => clearSession()).not.toThrow()
    expect(loadSession()).toBeNull()
  })
})
