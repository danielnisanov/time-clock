import { useCallback, useEffect, useRef, useState } from 'react'
import type { ApiClient, ApiResult } from '../api/client'
import type { CurrentShift } from '../api/types'
import { formatDuration, formatZurich, zurichParts } from '../display/format'
import { messages, punchFailure, readFailureMessage } from '../messages'
import { AlertIcon, CheckIcon } from './icons'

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
    <section className="card status-card" aria-label="Current status">
      <h2 className="eyebrow">Your status</h2>
      {status.state === 'loading' && (
        <p className="muted loading-line">
          <span className="spinner" aria-hidden="true" /> Loading your status…
        </p>
      )}
      {status.state === 'failed' && (
        <>
          <p className="alert error" role="alert">
            <AlertIcon />
            <span>
              {messages.statusLoadFailed} {status.message}
            </span>
          </p>
          <button type="button" className="button retry" onClick={retryStatus}>
            Try again
          </button>
        </>
      )}
      {status.state === 'loaded' &&
        (status.current.active && status.current.shift !== null ? (
          <ShiftState
            active
            clockInZurich={status.current.shift.clockInZurich}
            action="Clock out"
            pending={pending}
            onPunch={() => void punch('clockOut')}
          />
        ) : (
          <ShiftState active={false} action="Clock in" pending={pending} onPunch={() => void punch('clockIn')} />
        ))}
      <p className="pending-line muted" aria-live="polite">
        {pending ? 'Contacting the time service. This can take a few seconds.' : ''}
      </p>
      {notice !== null && (
        <p className={`alert ${notice.kind}`} role={notice.kind === 'error' ? 'alert' : 'status'}>
          {notice.kind === 'error' ? <AlertIcon /> : <CheckIcon />}
          <span>{notice.text}</span>
        </p>
      )}
    </section>
  )
}

interface ShiftStateProps {
  active: boolean
  clockInZurich?: string
  action: string
  pending: boolean
  onPunch: () => void
}

/** The large status line and the one primary action. No timer and no duration (Decision 12). */
function ShiftState({ active, clockInZurich, action, pending, onPunch }: ShiftStateProps) {
  const parts = clockInZurich === undefined ? null : zurichParts(clockInZurich)
  return (
    <div className={`shift-state ${active ? 'is-active' : 'is-inactive'}`}>
      <div className="status-headline">
        <span className="indicator" aria-hidden="true" />
        <p>{active ? `Clocked in since ${parts?.time ?? clockInZurich}` : 'You are not clocked in.'}</p>
      </div>
      <p className="status-detail muted" title={parts === null ? undefined : `${parts.full}, Zurich time`}>
        {active
          ? parts === null
            ? 'Zurich time'
            : `${parts.date} · Zurich time (${parts.offset})`
          : 'Times are recorded in Zurich time (Europe/Zurich) by the time service.'}
      </p>
      <button type="button" className="button primary large" disabled={pending} onClick={onPunch}>
        {pending && <span className="spinner" aria-hidden="true" />}
        {action}
      </button>
    </div>
  )
}
