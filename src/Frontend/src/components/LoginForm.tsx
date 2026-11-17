import { useState, type FormEvent } from 'react'
import type { ApiClient } from '../api/client'
import type { Session } from '../auth/tokenStore'
import { loginFailureMessage } from '../messages'

interface LoginFormProps {
  api: ApiClient
  /** A message from the app, for example that the session has ended. */
  notice: string | null
  onLoggedIn: (session: Session) => void
}

// No demo usernames, passwords or hints here: demo accounts stay in the README and the
// Development seed only (CLAUDE.md rule 2).
export function LoginForm({ api, notice, onLoggedIn }: LoginFormProps) {
  const [username, setUsername] = useState('')
  const [password, setPassword] = useState('')
  const [pending, setPending] = useState(false)
  const [error, setError] = useState<string | null>(null)

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (pending) {
      return
    }
    setPending(true)
    setError(null)
    const result = await api.login(username, password)
    setPending(false)
    if (result.ok) {
      onLoggedIn({ accessToken: result.data.accessToken, displayName: result.data.displayName })
      return
    }
    setError(loginFailureMessage(result.failure))
    if (result.failure.kind === 'http' && result.failure.status === 401) {
      setPassword('')
    }
  }

  return (
    <form className="card" onSubmit={submit} aria-label="Log in">
      <h2>Log in</h2>
      {notice !== null && (
        <p className="notice" role="status">
          {notice}
        </p>
      )}
      <label>
        Username
        <input
          name="username"
          autoComplete="username"
          required
          maxLength={64}
          value={username}
          onChange={(event) => setUsername(event.target.value)}
        />
      </label>
      <label>
        Password
        <input
          name="password"
          type="password"
          autoComplete="current-password"
          required
          maxLength={256}
          value={password}
          onChange={(event) => setPassword(event.target.value)}
        />
      </label>
      <button type="submit" disabled={pending}>
        {pending ? 'Logging in…' : 'Log in'}
      </button>
      {error !== null && (
        <p className="error" role="alert">
          {error}
        </p>
      )}
    </form>
  )
}
