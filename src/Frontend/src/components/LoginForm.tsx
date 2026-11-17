import { useState, type FormEvent } from 'react'
import type { ApiClient } from '../api/client'
import type { Session } from '../auth/tokenStore'
import { loginFailureMessage } from '../messages'
import { AlertIcon } from './icons'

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
  const [showPassword, setShowPassword] = useState(false)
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
    <form className="card login-card" onSubmit={submit} aria-label="Log in">
      <h2>Log in</h2>
      <p className="muted login-intro">Sign in to clock in and out and to see your shifts.</p>
      {notice !== null && (
        <p className="alert info" role="status">
          <AlertIcon />
          <span>{notice}</span>
        </p>
      )}
      <div className="field">
        <label htmlFor="login-username">Username</label>
        <input
          id="login-username"
          name="username"
          autoComplete="username"
          autoCapitalize="none"
          spellCheck={false}
          autoFocus
          required
          maxLength={64}
          value={username}
          onChange={(event) => setUsername(event.target.value)}
        />
      </div>
      <div className="field">
        <label htmlFor="login-password">Password</label>
        <div className="password-field">
          <input
            id="login-password"
            name="password"
            type={showPassword ? 'text' : 'password'}
            autoComplete="current-password"
            required
            maxLength={256}
            value={password}
            onChange={(event) => setPassword(event.target.value)}
          />
          <button
            type="button"
            className="button toggle"
            aria-controls="login-password"
            aria-label={showPassword ? 'Hide password' : 'Show password'}
            onClick={() => setShowPassword((value) => !value)}
          >
            {showPassword ? 'Hide' : 'Show'}
          </button>
        </div>
      </div>
      <button type="submit" className="button primary large login-submit" disabled={pending}>
        {pending && <span className="spinner" aria-hidden="true" />}
        {pending ? 'Logging in…' : 'Log in'}
      </button>
      {error !== null && (
        <p className="alert error" role="alert">
          <AlertIcon />
          <span>{error}</span>
        </p>
      )}
    </form>
  )
}
