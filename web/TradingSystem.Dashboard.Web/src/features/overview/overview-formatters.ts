import type { BotRuntimeStatus, TradingEnvironment } from '@/types/dashboard-overview'
import type { StatusTone } from '@/components/ui/StatusBadge'

export { money, relativeTime, shortUtc } from '@/lib/formatters'

const runtimeStatuses = ['Stopped', 'Running', 'Paused', 'EmergencyStopped', 'Faulted'] as const
const environments = ['Demo', 'Production', 'Paper'] as const

export function runtimeStatusLabel(status: BotRuntimeStatus) {
  if (typeof status === 'number')
    return runtimeStatuses[status] ?? `Unknown (${status})`

  return status
}

export function environmentLabel(environment: TradingEnvironment) {
  if (typeof environment === 'number')
    return environments[environment] ?? `Unknown (${environment})`

  return environment
}

export function runtimeStatusTone(status: BotRuntimeStatus): StatusTone {
  const value = runtimeStatusLabel(status).toLowerCase()

  if (value === 'running') return 'success'
  if (value === 'paused' || value === 'stopped') return 'warning'
  if (value === 'faulted' || value === 'emergencystopped') return 'danger'
  return 'neutral'
}

export function healthTone(status: string): StatusTone {
  const value = status.toLowerCase()

  if (value.includes('healthy')) return 'success'
  if (value.includes('degraded') || value.includes('warning') || value.includes('stale')) return 'warning'
  if (value.includes('unhealthy') || value.includes('critical') || value.includes('down')) return 'danger'
  return 'neutral'
}
