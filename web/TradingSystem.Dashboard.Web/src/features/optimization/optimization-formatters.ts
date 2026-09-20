import type { StatusTone } from '@/components/ui/StatusBadge'

export { localInputValue, money, percent, pnlClass, score, utcDate } from '@/lib/formatters'

export function runStatusTone(status: string): StatusTone {
  const normalized = status.toLowerCase()

  if (normalized === 'completed') return 'success'
  if (normalized === 'running' || normalized === 'processing' || normalized === 'pending') return 'info'
  if (normalized === 'failed') return 'danger'
  if (normalized === 'cancelled') return 'warning'

  return 'neutral'
}

export function combinationsForRange(from: number, to: number, step: number) {
  if (!Number.isFinite(from) || !Number.isFinite(to) || !Number.isFinite(step) || step <= 0 || to < from)
    return 0

  return Math.floor((to - from) / step) + 1
}
