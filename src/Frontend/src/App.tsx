import { useCallback, useMemo, useState } from 'react'
import { createApiClient } from './api/client'
import { clearSession, loadSession, saveSession, type Session } from './auth/tokenStore'
import { HistoryList } from './components/HistoryList'
import { ClockIcon } from './components/icons'
import { LoginForm } from './components/LoginForm'
import { StatusPanel } from './components/StatusPanel'
import { messages } from './messages'

function App() {
  const [session, setSession] = useState<Session | null>(() => loadSession())
  const [notice, setNotice] = useState<string | null>(null)
  const [punchPending, setPunchPending] = useState(false)
  const [historyVersion, setHistoryVersion] = useState(0)

  const endSession = useCallback((message: string | null) => {
    clearSession()
    setSession(null)
    setNotice(message)
    setPunchPending(false)
  }, [])

  // One client for the whole app. A 401 on any authenticated call ends the session; expiry is
  // never computed in the browser (Decision 13).
  const api = useMemo(
    () =>
      createApiClient({
        getToken: () => loadSession()?.accessToken ?? null,
        // Only an active session can end. After a deliberate logout, a late 401 or a call that
        // finds no token (an effect that runs after logout) must not show "session ended".
        onUnauthorized: () => {
          if (loadSession() !== null) {
            endSession(messages.sessionEnded)
          }
        },
      }),
    [endSession],
  )

  function logIn(newSession: Session) {
    saveSession(newSession)
    setSession(newSession)
    setNotice(null)
  }

  return (
    <div className="app">
      <header className="app-header">
        <h1 className="brand">
          <ClockIcon />
          Time Clock
        </h1>
        {session !== null && (
          <div className="user">
            <span>Signed in as {session.displayName}</span>
            <button
              type="button"
              className="button"
              disabled={punchPending}
              onClick={() => endSession(null)}
            >
              Log out
            </button>
          </div>
        )}
      </header>
      <main>
        {session === null ? (
          <LoginForm api={api} notice={notice} onLoggedIn={logIn} />
        ) : (
          <>
            <StatusPanel
              api={api}
              onPendingChange={setPunchPending}
              onShiftsChanged={() => setHistoryVersion((value) => value + 1)}
            />
            <HistoryList api={api} version={historyVersion} />
          </>
        )}
      </main>
    </div>
  )
}

export default App
