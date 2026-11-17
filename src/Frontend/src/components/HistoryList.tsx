import { useEffect, useState } from 'react'
import type { ApiClient } from '../api/client'
import type { ShiftPage } from '../api/types'
import { formatDuration } from '../display/format'
import { messages, readFailureMessage } from '../messages'
import { AlertIcon, CalendarIcon } from './icons'
import { ZurichTime } from './ZurichTime'

const pageSize = 10

type History =
  | { state: 'loading' }
  | { state: 'loaded'; data: ShiftPage }
  | { state: 'failed'; message: string }

interface HistoryListProps {
  api: ApiClient
  /** Changes whenever a punch may have changed the shifts. */
  version: number
}

export function HistoryList({ api, version }: HistoryListProps) {
  const [page, setPage] = useState(1)
  const [attempt, setAttempt] = useState(0)
  const [history, setHistory] = useState<History>({ state: 'loading' })

  useEffect(() => {
    let current = true
    void api.getShifts(page, pageSize).then((result) => {
      if (!current) {
        return
      }
      if (result.ok) {
        setHistory({ state: 'loaded', data: result.data })
      } else if (result.failure.kind !== 'unauthorized') {
        setHistory({ state: 'failed', message: readFailureMessage(result.failure) })
      }
    })
    return () => {
      current = false
    }
  }, [api, page, version, attempt])

  function goTo(newPage: number) {
    setHistory({ state: 'loading' })
    setPage(newPage)
  }

  function retry() {
    setHistory({ state: 'loading' })
    setAttempt((value) => value + 1)
  }

  const totalPages =
    history.state === 'loaded' ? Math.max(1, Math.ceil(history.data.totalCount / pageSize)) : null

  return (
    <section className="card" aria-label="Your shifts">
      <h2>Your shifts</h2>
      {history.state === 'loading' && (
        <p className="muted loading-line">
          <span className="spinner" aria-hidden="true" /> Loading your shifts…
        </p>
      )}
      {history.state === 'failed' && (
        <>
          <p className="alert error" role="alert">
            <AlertIcon />
            <span>
              {messages.historyLoadFailed} {history.message}
            </span>
          </p>
          <button type="button" className="button retry" onClick={retry}>
            Try again
          </button>
        </>
      )}
      {history.state === 'loaded' && history.data.items.length === 0 && (
        <div className="empty-state">
          <CalendarIcon />
          <p>
            <strong>No shifts yet.</strong>
            <span className="muted"> Your shifts appear here after you clock in.</span>
          </p>
        </div>
      )}
      {history.state === 'loaded' && history.data.items.length > 0 && (
        <table className="history">
          <thead>
            <tr>
              <th scope="col">Clock in (Zurich time)</th>
              <th scope="col">Clock out (Zurich time)</th>
              <th scope="col">Duration</th>
            </tr>
          </thead>
          <tbody>
            {history.data.items.map((shift) => (
              <tr key={shift.id}>
                <td data-label="Clock in">
                  <ZurichTime value={shift.clockInZurich} />
                </td>
                <td data-label="Clock out">
                  {shift.clockOutZurich === null ? '—' : <ZurichTime value={shift.clockOutZurich} />}
                </td>
                <td data-label="Duration" className="nowrap">
                  {shift.durationSeconds === null ? (
                    <span className="badge">In progress</span>
                  ) : (
                    formatDuration(shift.durationSeconds)
                  )}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      {(totalPages ?? 0) > 1 || page > 1 ? (
        <nav className="paging" aria-label="Pages">
          <button
            type="button"
            className="button"
            disabled={history.state !== 'loaded' || page <= 1}
            onClick={() => goTo(page - 1)}
          >
            Previous
          </button>
          <span className="muted">{totalPages === null ? '' : `Page ${page} of ${totalPages}`}</span>
          <button
            type="button"
            className="button"
            disabled={history.state !== 'loaded' || totalPages === null || page >= totalPages}
            onClick={() => goTo(page + 1)}
          >
            Next
          </button>
        </nav>
      ) : null}
    </section>
  )
}
