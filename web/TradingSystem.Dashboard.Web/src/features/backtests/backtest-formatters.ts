import type { StatusTone } from '@/components/ui/StatusBadge'

export {
  localInputValue,
  money,
  percent,
  pnlClass,
  score,
  utcDate,
} from '@/lib/formatters'

export function runStatusTone(status: string): StatusTone {
  const normalized = status.toLowerCase()

  if (normalized === 'completed') return 'success'
  if (normalized === 'running' || normalized === 'processing' || normalized === 'pending') return 'info'
  if (normalized === 'failed') return 'danger'
  if (normalized === 'cancelled') return 'warning'

  return 'neutral'
}