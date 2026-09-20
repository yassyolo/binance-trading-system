import type { StatusTone } from '@/components/ui/StatusBadge'
import type { ReplayMode, ReplayStatus } from '@/types/replays'

export { decimal, integer, localInputValue, utcDate } from '@/lib/formatters'

const statusLabels = [
  'Pending',
  'Processing',
  'Paused',
  'Completed',
  'Failed',
  'Cancelled',
] as const

const modeLabels = [
  'Timeline',
  'Projection',
  'StrategyComparison',
] as const

export function replayStatusLabel(status: ReplayStatus) {
  if (typeof status === 'number')
    return statusLabels[status] ?? `Unknown (${status})`

  return status
}

export function replayModeLabel(mode: ReplayMode) {
  if (typeof mode === 'number')
    return modeLabels[mode] ?? `Unknown (${mode})`

  return mode
}

export function replayStatusTone(status: ReplayStatus): StatusTone {
  const normalized = replayStatusLabel(status).toLowerCase()

  if (normalized === 'completed') return 'success'
  if (normalized === 'processing' || normalized === 'pending') return 'info'
  if (normalized === 'failed') return 'danger'
  if (normalized === 'cancelled' || normalized === 'paused') return 'warning'

  return 'neutral'
}
