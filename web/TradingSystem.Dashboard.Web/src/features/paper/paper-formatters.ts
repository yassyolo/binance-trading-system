import type { StatusTone } from '@/components/ui/StatusBadge'

export { decimal, marketPrice, money, percent, pnlClass, utcDate } from '@/lib/formatters'

export function sideTone(side: string): StatusTone {
  const value = side.toLowerCase()

  if (value.includes('long') || value.includes('buy'))
    return 'success'

  if (value.includes('short') || value.includes('sell'))
    return 'danger'

  return 'neutral'
}

export function positionStatusTone(status: string): StatusTone {
  const value = status.toLowerCase()

  if (value === 'open' || value === 'active')
    return 'success'

  if (value === 'closed' || value === 'completed')
    return 'neutral'

  if (value.includes('cancel'))
    return 'warning'

  return 'info'
}
