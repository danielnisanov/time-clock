import { zurichParts } from '../display/format'

interface ZurichTimeProps {
  /** The API's Zurich value, for example 2026-11-17T11:05:13.450+01:00. */
  value: string
}

/**
 * "17 Nov 2026 11:05" with the offset smaller and muted. The offset is always shown: it keeps
 * the two passes of the autumn fall-back hour apart. The full value with seconds is in the
 * tooltip. Text only, built from the API string; no clock and no Date (Decision 14).
 */
export function ZurichTime({ value }: ZurichTimeProps) {
  const parts = zurichParts(value)
  if (parts === null) {
    return <span>{value}</span>
  }
  return (
    <span className="zurich-time" title={`${parts.full}, Zurich time`}>
      {parts.date} {parts.time} <span className="offset">{parts.offset}</span>
    </span>
  )
}
