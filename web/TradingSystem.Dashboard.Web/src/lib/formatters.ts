export function decimal(
  value: number | null | undefined,
  maximumFractionDigits = 8,
) {
  if (value === null || value === undefined || !Number.isFinite(value))
    return '—'

  return new Intl.NumberFormat('en-US', {
    minimumFractionDigits: 0,
    maximumFractionDigits,
  }).format(value)
}

export function money(
  value: number | null | undefined,
  quoteAsset = 'USDC',
) {
  if (value === null || value === undefined || !Number.isFinite(value))
    return '—'

  return `${new Intl.NumberFormat('en-US', {
    minimumFractionDigits: 2,
    maximumFractionDigits: 2,
  }).format(value)} ${quoteAsset}`
}

export function marketPrice(
  value: number | null | undefined,
  symbol?: string | null,
  maximumFractionDigits = 4,
) {
  if (value === null || value === undefined || !Number.isFinite(value))
    return '—'

  const quote = quoteAsset(symbol)
  const formatted = decimal(value, maximumFractionDigits)

  return quote ? `${formatted} ${quote}` : formatted
}

export function quoteAsset(symbol?: string | null) {
  const normalized = symbol?.trim().toUpperCase()
  if (!normalized) return null

  for (const quote of ['USDC', 'USDT', 'FDUSD', 'EUR', 'BTC', 'ETH', 'BNB']) {
    if (normalized.endsWith(quote))
      return quote
  }

  return null
}

export function percent(value: number | null | undefined) {
  if (value === null || value === undefined || !Number.isFinite(value))
    return '—'

  return `${value.toFixed(2)}%`
}

export function score(value: number | null | undefined) {
  if (value === null || value === undefined || !Number.isFinite(value))
    return '—'

  return value.toFixed(4)
}

export function utcDate(value: string | null | undefined) {
  if (!value) return '—'

  const date = new Date(value)
  if (Number.isNaN(date.getTime())) return value

  return new Intl.DateTimeFormat('en-GB', {
    day: '2-digit',
    month: 'short',
    year: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
    second: '2-digit',
    hour12: false,
    timeZone: 'UTC',
  }).format(date)
}

export function shortUtc(value: string | null | undefined) {
  if (!value) return 'Never'

  const date = new Date(value)
  if (Number.isNaN(date.getTime())) return value

  return new Intl.DateTimeFormat('en-GB', {
    day: '2-digit',
    month: 'short',
    hour: '2-digit',
    minute: '2-digit',
    second: '2-digit',
    hour12: false,
    timeZone: 'UTC',
  }).format(date)
}

export function relativeTime(value: string | null | undefined) {
  if (!value) return 'Never'

  const timestamp = new Date(value).getTime()
  if (Number.isNaN(timestamp)) return value

  const seconds = Math.max(0, Math.floor((Date.now() - timestamp) / 1000))

  if (seconds < 60) return `${seconds}s ago`
  if (seconds < 3600) return `${Math.floor(seconds / 60)}m ago`
  if (seconds < 86400) return `${Math.floor(seconds / 3600)}h ago`

  return `${Math.floor(seconds / 86400)}d ago`
}

export function localInputValue(date: Date) {
  const offset = date.getTimezoneOffset()
  const local = new Date(date.getTime() - offset * 60_000)
  return local.toISOString().slice(0, 16)
}

export function toUtc(value: string) {
  if (!value) return undefined

  const date = new Date(value)
  return Number.isNaN(date.getTime()) ? undefined : date.toISOString()
}

export function pnlClass(value: number | null | undefined) {
  if (value === null || value === undefined || value === 0) return ''

  return value > 0
    ? 'text-[var(--color-success)]'
    : 'text-[var(--color-danger)]'
}

export function integer(value: number | null | undefined) {
  if (value === null || value === undefined || !Number.isFinite(value))
    return '0'

  return Math.trunc(value).toLocaleString('en-US')
}
