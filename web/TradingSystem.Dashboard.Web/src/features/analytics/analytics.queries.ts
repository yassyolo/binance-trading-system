import { useQuery } from '@tanstack/react-query'
import { getAnalytics, getEquity } from '@/features/analytics/analytics.api'
import type { AnalyticsFilter } from '@/types/analytics'

export function useAnalytics(filter: AnalyticsFilter) {
  return useQuery({
    queryKey: ['dashboard', 'analytics', filter],
    queryFn: ({ signal }) => getAnalytics(filter, signal),
  })
}

export function useEquity(botName?: string) {
  return useQuery({
    queryKey: ['dashboard', 'analytics', 'equity', botName ?? 'all'],
    queryFn: ({ signal }) => getEquity(botName, signal),
  })
}
