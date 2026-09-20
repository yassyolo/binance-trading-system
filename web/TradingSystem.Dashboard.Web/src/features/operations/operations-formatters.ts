import type { StatusTone } from '@/components/ui/StatusBadge'

export { localInputValue, relativeTime, toUtc, utcDate } from '@/lib/formatters'

export function healthTone(status: string): StatusTone {
  const value = status.toLowerCase()

  if (value === 'healthy') return 'success'
  if (value.includes('degraded') || value.includes('warning') || value.includes('stale')) return 'warning'
  if (value.includes('unhealthy') || value.includes('critical') || value.includes('down')) return 'danger'

  return 'neutral'
}

export function severityTone(severity: string): StatusTone {
  const value = severity.toLowerCase()

  if (value === 'critical' || value === 'fatal' || value === 'error')
    return 'danger'

  if (value === 'warning' || value === 'warn')
    return 'warning'

  if (value === 'info' || value === 'information')
    return 'info'

  if (value === 'resolved' || value === 'healthy')
    return 'success'

  return 'neutral'
}

export function prettyJson(value: string | null) {
  if (!value) return null

  try {
    return JSON.stringify(JSON.parse(value), null, 2)
  } catch {
    return value
  }
}
