// Response shapes of the API (backend Shifts/ShiftContracts.cs and Auth/LoginContracts.cs).
// expiresAtUtc is deliberately not read: expiry is detected only by a 401 (Decision 13).

export interface LoginResponse {
  accessToken: string
  displayName: string
}

export interface Shift {
  id: number
  clockInUtc: string
  clockOutUtc: string | null
  clockInZurich: string
  clockOutZurich: string | null
  durationSeconds: number | null
}

export interface CurrentShift {
  active: boolean
  shift: Shift | null
}

export interface ShiftPage {
  items: Shift[]
  page: number
  pageSize: number
  totalCount: number
}

type Guard<T> = (value: unknown) => value is T

function isObject(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
}

function isStringOrNull(value: unknown): value is string | null {
  return value === null || typeof value === 'string'
}

function isNumberOrNull(value: unknown): value is number | null {
  return value === null || typeof value === 'number'
}

export const isLoginResponse: Guard<LoginResponse> = (value): value is LoginResponse =>
  isObject(value) &&
  typeof value.accessToken === 'string' &&
  value.accessToken.length > 0 &&
  typeof value.displayName === 'string'

export const isShift: Guard<Shift> = (value): value is Shift =>
  isObject(value) &&
  typeof value.id === 'number' &&
  typeof value.clockInUtc === 'string' &&
  isStringOrNull(value.clockOutUtc) &&
  typeof value.clockInZurich === 'string' &&
  isStringOrNull(value.clockOutZurich) &&
  isNumberOrNull(value.durationSeconds)

export const isCurrentShift: Guard<CurrentShift> = (value): value is CurrentShift =>
  isObject(value) &&
  typeof value.active === 'boolean' &&
  (value.active ? isShift(value.shift) : value.shift === null)

export const isShiftPage: Guard<ShiftPage> = (value): value is ShiftPage =>
  isObject(value) &&
  Array.isArray(value.items) &&
  value.items.every(isShift) &&
  typeof value.page === 'number' &&
  typeof value.pageSize === 'number' &&
  typeof value.totalCount === 'number'
