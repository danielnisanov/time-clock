import { useEffect, useState } from 'react'
import type { ApiClient } from '../api/client'
import type { ShiftPage } from '../api/types'
import { formatDuration, formatZurich } from '../display/format'
import { messages, readFailureMessage } from '../messages'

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
      {history.state === 'loading' && <p>Loading your shifts…</p>}
      {history.state === 'failed' && (
        <>
          <p className="error" role="alert">
            {messages.historyLoadFailed} {history.message}
          </p>
          <button type="button" onClick={retry}>
            Try again
          </button>
        </>
      )}
      {history.state === 'loaded' && history.data.items.length === 0 && <p>No shifts yet.</p>}
      {history.state === 'loaded' && history.data.items.length > 0 && (
        <table>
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
                <td>{formatZurich(shift.clockInZurich)}</td>
                <td>{shift.clockOutZurich === null ? '—' : formatZurich(shift.clockOutZurich)}</td>
                <td>{shift.durationSeconds === null ? 'In progress' : formatDuration(shift.durationSeconds)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      {(totalPages ?? 0) > 1 || page > 1 ? (
        <nav className="paging" aria-label="Pages">
          <button type="button" disabled={history.state !== 'loaded' || page <= 1} onClick={() => goTo(page - 1)}>
            Previous
          </button>
          <span>{totalPages === null ? '' : `Page ${page} of ${totalPages}`}</span>
          <button
            type="button"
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
