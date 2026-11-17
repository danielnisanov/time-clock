import { useCallback, useEffect, useRef, useState } from 'react'
import type { ApiClient, ApiResult } from '../api/client'
import type { CurrentShift } from '../api/types'
import { formatDuration, formatZurich } from '../display/format'
import { messages, punchFailure, readFailureMessage } from '../messages'

type Status =
  | { state: 'loading' }
  | { state: 'loaded'; current: CurrentShift }
  | { state: 'failed'; message: string }

type Notice = { kind: 'success' | 'error'; text: string }

interface StatusPanelProps {
  api: ApiClient
  /** A punch may have changed the history: reload it. */
  onShiftsChanged?: () => void
  onPendingChange?: (pending: boolean) => void
}

export function StatusPanel({ api, onShiftsChanged, onPendingChange }: StatusPanelProps) {
  const [status, setStatus] = useState<Status>({ state: 'loading' })
  const [pending, setPending] = useState(false)
  const [notice, setNotice] = useState<Notice | null>(null)
  // Two clicks can arrive before React re-renders the disabled button. The ref stops the second
  // one synchronously, so a double click can never send a second punch.
  const inFlight = useRef(false)

  const applyStatus = useCallback((result: ApiResult<CurrentShift>) => {
    if (result.ok) {
      setStatus({ state: 'loaded', current: result.data })
    } else if (result.failure.kind !== 'unauthorized') {
      setStatus({ state: 'failed', message: readFailureMessage(result.failure) })
    }
  }, [])

  const loadStatus = useCallback(async () => applyStatus(await api.getCurrentShift()), [api, applyStatus])

  useEffect(() => {
    let current = true
    void api.getCurrentShift().then((result) => {
      if (current) {
        applyStatus(result)
      }
    })
    return () => {
      current = false
    }
  }, [api, applyStatus])

  function retryStatus() {
    setStatus({ state: 'loading' })
    void loadStatus()
  }

  async function punch(action: 'clockIn' | 'clockOut') {
    if (inFlight.current) {
      return
    }
    inFlight.current = true
    setPending(true)
    onPendingChange?.(true)
    setNotice(null)

    // No automatic retry and no client timeout (Decision 14): the user retries by hand.
    const result = action === 'clockIn' ? await api.clockIn() : await api.clockOut()

    inFlight.current = false
    setPending(false)
    onPendingChange?.(false)

    if (result.ok) {
      const shift = result.data
      if (action === 'clockIn') {
        setStatus({ state: 'loaded', current: { active: true, shift } })
        setNotice({ kind: 'success', text: `Clocked in at ${formatZurich(shift.clockInZurich)}.` })
      } else {
        setStatus({ state: 'loaded', current: { active: false, shift: null } })
        const at = shift.clockOutZurich === null ? '' : ` at ${formatZurich(shift.clockOutZurich)}`
        const duration = shift.durationSeconds === null ? '' : ` Shift duration: ${formatDuration(shift.durationSeconds)}.`
        setNotice({ kind: 'success', text: `Clocked out${at}.${duration}` })
      }
      onShiftsChanged?.()
      return
    }

    const failure = punchFailure(result.failure)
    if (failure === null) {
      return // The session has ended; the app shows the login screen.
    }
    setNotice({ kind: 'error', text: failure.message })
    if (failure.refreshStatus) {
      // One GET to show what was actually saved. Never a repeat of the punch.
      await loadStatus()
      onShiftsChanged?.()
    }
  }

  return (
    <section className="card" aria-label="Current status">
      <h2>Status</h2>
      {status.state === 'loading' && <p>Loading your status…</p>}
      {status.state === 'failed' && (
        <>
          <p className="error" role="alert">
            {messages.statusLoadFailed} {status.message}
          </p>
          <button type="button" onClick={retryStatus}>
            Try again
          </button>
        </>
      )}
      {status.state === 'loaded' &&
        (status.current.active && status.current.shift !== null ? (
          <>
            <p>Clocked in since {formatZurich(status.current.shift.clockInZurich)}, Zurich time.</p>
            <button type="button" disabled={pending} onClick={() => void punch('clockOut')}>
              Clock out
            </button>
          </>
        ) : (
          <>
            <p>You are not clocked in.</p>
            <button type="button" disabled={pending} onClick={() => void punch('clockIn')}>
              Clock in
            </button>
          </>
        ))}
      <p aria-live="polite">{pending ? 'Contacting the time service… This can take up to 10 seconds.' : ''}</p>
      {notice !== null && (
        <p className={notice.kind} role={notice.kind === 'error' ? 'alert' : 'status'}>
          {notice.text}
        </p>
      )}
    </section>
  )
}
