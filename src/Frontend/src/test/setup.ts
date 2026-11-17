import { cleanup } from '@testing-library/react'
import { afterEach } from 'vitest'
import { clearSession } from '../auth/tokenStore'

// Vitest runs without globals, so Testing Library cannot register its own cleanup.
afterEach(() => {
  cleanup()
  clearSession()
  try {
    sessionStorage.clear()
  } catch {
    // A test replaced sessionStorage with a throwing stub; it is restored by unstubGlobals.
  }
})
