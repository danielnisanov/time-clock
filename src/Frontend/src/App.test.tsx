import { act, fireEvent, render, screen } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'
import App from './App'
import { messages } from './messages'
import { bare, deferred, installFetch, json, problem, type RecordedRequest } from './test/fakeFetch'

const storageKey = 'timeClock.session'
const loginOk = () => json(200, { accessToken: 'token-abc', tokenType: 'Bearer', displayName: 'Anna Keller' })

/** Answers login with the given response, and every other call as "not clocked in". */
function api(login: () => Response | Promise<Response>) {
  return installFetch((request: RecordedRequest) => {
    if (request.url === '/api/auth/login') {
      return login()
    }
    if (request.url === '/api/shifts/current') {
      return json(200, { active: false, shift: null })
    }
    return json(200, { items: [], page: 1, pageSize: 10, totalCount: 0 })
  })
}

function logIn(username = 'anna.keller', password = 'secret') {
  fireEvent.change(screen.getByLabelText('Username'), { target: { value: username } })
  fireEvent.change(screen.getByLabelText('Password'), { target: { value: password } })
  fireEvent.click(screen.getByRole('button', { name: 'Log in' }))
}

describe('login and session', () => {
  it('logs in, shows the display name and stores the session in sessionStorage', async () => {
    api(loginOk)
    render(<App />)

    logIn()

    expect(await screen.findByText('Signed in as Anna Keller')).toBeTruthy()
    expect(JSON.parse(sessionStorage.getItem(storageKey) ?? 'null')).toEqual({
      accessToken: 'token-abc',
      displayName: 'Anna Keller',
    })
  })

  it('shows the credentials message, stores nothing and clears the password on a 401', async () => {
    api(() => problem(401, 'INVALID_CREDENTIALS'))
    render(<App />)

    logIn()

    expect((await screen.findByRole('alert')).textContent).toBe(messages.incorrectCredentials)
    expect(sessionStorage.getItem(storageKey)).toBeNull()
    expect((screen.getByLabelText('Password') as HTMLInputElement).value).toBe('')
    expect((screen.getByLabelText('Username') as HTMLInputElement).value).toBe('anna.keller')
  })

  it.each([
    ['the server is unreachable', () => Promise.reject(new TypeError('Failed to fetch')), messages.unreachable],
    ['the proxy answers 502', () => bare(502), messages.unreachable],
    ['the server fails', () => problem(500, 'INTERNAL_ERROR'), messages.unexpected(500)],
  ])('shows a message when %s', async (_, login, message) => {
    api(login)
    render(<App />)

    logIn()

    expect((await screen.findByRole('alert')).textContent).toBe(message)
  })

  it('disables the button while logging in, so a second click sends nothing', async () => {
    const pending = deferred()
    const requests = api(() => pending.promise)
    render(<App />)

    logIn()
    const button = screen.getByRole('button', { name: 'Logging in…' }) as HTMLButtonElement
    expect(button.disabled).toBe(true)
    fireEvent.submit(button.closest('form')!)

    expect(requests.filter((r) => r.url === '/api/auth/login')).toHaveLength(1)
    pending.release(loginOk())
    expect(await screen.findByText('Signed in as Anna Keller')).toBeTruthy()
  })

  it('logs out: removes the session from sessionStorage and shows the login screen', async () => {
    api(loginOk)
    render(<App />)
    logIn()
    await screen.findByText('Signed in as Anna Keller')

    fireEvent.click(screen.getByRole('button', { name: 'Log out' }))

    expect(screen.getByRole('button', { name: 'Log in' })).toBeTruthy()
    expect(sessionStorage.getItem(storageKey)).toBeNull()
    expect(screen.queryByRole('status')).toBeNull()
  })

  // Found by repeated runs (plan 006b follow-up): a request that ends after a deliberate logout
  // must not show "Your session has ended" on the login screen.
  it('does not report an ended session for a late 401 after logout', async () => {
    const lateStatus = deferred()
    installFetch((request) => {
      if (request.url === '/api/auth/login') {
        return loginOk()
      }
      if (request.url === '/api/shifts/current') {
        return lateStatus.promise
      }
      return json(200, { items: [], page: 1, pageSize: 10, totalCount: 0 })
    })
    render(<App />)
    logIn()
    await screen.findByText('Signed in as Anna Keller')

    fireEvent.click(screen.getByRole('button', { name: 'Log out' }))
    await act(async () => lateStatus.release(problem(401, 'UNAUTHENTICATED')))

    expect(screen.getByRole('button', { name: 'Log in' })).toBeTruthy()
    expect(screen.queryByText(messages.sessionEnded)).toBeNull()
    expect(screen.queryByRole('status')).toBeNull()
  })

  it('restores the session from sessionStorage after a reload', () => {
    api(loginOk)
    sessionStorage.setItem(storageKey, JSON.stringify({ accessToken: 'token-abc', displayName: 'Anna Keller' }))

    render(<App />)

    expect(screen.getByText('Signed in as Anna Keller')).toBeTruthy()
  })

  it('still logs in when sessionStorage is unavailable', async () => {
    const fail = () => {
      throw new DOMException('The operation is insecure.', 'SecurityError')
    }
    vi.stubGlobal('sessionStorage', { getItem: fail, setItem: fail, removeItem: fail, clear: fail })
    api(loginOk)
    render(<App />)

    logIn()

    expect(await screen.findByText('Signed in as Anna Keller')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Log out' }))
    expect(screen.getByRole('button', { name: 'Log in' })).toBeTruthy()
  })

  it('focuses the username field on first render', () => {
    api(loginOk)
    render(<App />)

    expect(document.activeElement).toBe(screen.getByLabelText('Username'))
  })

  it('has the autocomplete attributes that password managers use', () => {
    api(loginOk)
    render(<App />)

    expect(screen.getByLabelText('Username').getAttribute('autocomplete')).toBe('username')
    expect(screen.getByLabelText('Password').getAttribute('autocomplete')).toBe('current-password')
  })

  it('shows and hides the password with the toggle', () => {
    api(loginOk)
    render(<App />)
    const password = screen.getByLabelText('Password') as HTMLInputElement
    expect(password.type).toBe('password')

    fireEvent.click(screen.getByRole('button', { name: 'Show password' }))
    expect(password.type).toBe('text')
    expect(screen.getByRole('button', { name: 'Hide password' }).textContent).toBe('Hide')

    fireEvent.click(screen.getByRole('button', { name: 'Hide password' }))
    expect(password.type).toBe('password')
  })

  it('submits with Enter in the password field (a real form submit)', async () => {
    const requests = api(loginOk)
    render(<App />)
    fireEvent.change(screen.getByLabelText('Username'), { target: { value: 'anna.keller' } })
    fireEvent.change(screen.getByLabelText('Password'), { target: { value: 'secret' } })

    fireEvent.submit(screen.getByRole('form', { name: 'Log in' }))

    expect(await screen.findByText('Signed in as Anna Keller')).toBeTruthy()
    expect(requests.filter((r) => r.url === '/api/auth/login')).toHaveLength(1)
  })

  it('shows no demo account names or passwords on the login screen', () => {
    api(loginOk)
    const { container } = render(<App />)

    const text = container.textContent ?? ''
    for (const forbidden of ['anna', 'marco', 'lea', 'Demo-', 'demo']) {
      expect(text).not.toContain(forbidden)
    }
    expect((screen.getByLabelText('Username') as HTMLInputElement).value).toBe('')
    expect((screen.getByLabelText('Password') as HTMLInputElement).value).toBe('')
  })
})
