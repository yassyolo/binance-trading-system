import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { CartesianGrid, Line, LineChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import { apiRequest } from '@/api/api-client'
import { Card } from '@/components/ui/Card'
import { ErrorState } from '@/components/ui/ErrorState'
import { LoadingSkeleton } from '@/components/ui/LoadingSkeleton'
import { PageSection } from '@/components/ui/PageSection'

interface MetricSeries {
  key: string
  points: Array<{ timestamp: number; value: number | null }>
}

const metrics = [
  { key: 'equity', label: 'Portfolio equity', suffix: '', description: 'Binance margin balance including unrealized PnL.' },
  { key: 'availableMargin', label: 'Free margin', suffix: '', description: 'Margin Binance reports as available for new orders.' },
  { key: 'openOrderMargin', label: 'Open order margin', suffix: '', description: 'Initial margin Binance is holding for open orders.' },
  { key: 'realizedPnl', label: 'Realized PnL (UTC day)', suffix: '', description: 'Recorded profit or loss on positions closed since 00:00 UTC.' },
  { key: 'unrealizedPnl', label: 'Unrealized PnL', suffix: '', description: 'Current mark-to-market profit or loss reported by Binance.' },
  { key: 'drawdown', label: 'Drawdown (UTC day)', suffix: '%', description: 'Percentage decline from the highest observed equity since 00:00 UTC.' },
  { key: 'openPositions', label: 'Open positions', suffix: '', description: 'Number of tracked positions with remaining quantity.' },
  { key: 'grossNotional', label: 'Gross exposure', suffix: '', description: 'Sum of open long and short position values at mark prices.' },
  { key: 'signals', label: 'Strategy decisions', suffix: ' / min', description: 'Signals that reached a strategy decision, averaged over five minutes.' },
  { key: 'executionFailures', label: 'Execution failures', suffix: ' / min', description: 'Failed trading execution attempts, averaged over five minutes.' },
  { key: 'riskBlocks', label: 'Risk blocks', suffix: ' / min', description: 'Entry attempts blocked by central risk, averaged over five minutes.' },
  { key: 'criticalFindings', label: 'Critical findings', suffix: '', description: 'Critical discrepancies detected in the latest successful reconciliation cycle.' },
  { key: 'autoHealed', label: 'Automatic corrections', suffix: '', description: 'Estimated number of reconciliation corrections in the trailing hour.' },
  { key: 'failures', label: 'Processing failures', suffix: ' / min', description: 'Recorded processing and monitoring errors, averaged over five minutes.' },
] as const

const number = new Intl.NumberFormat(undefined, { maximumFractionDigits: 2 })
const displayTime = (seconds: number) =>
  new Date(seconds * 1000).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })

export function PrometheusMetrics() {
  const [hours, setHours] = useState(6)
  const query = useQuery({
    queryKey: ['operations', 'prometheus', hours],
    queryFn: ({ signal }) => apiRequest<MetricSeries[]>(`/health/metrics?hours=${hours}`, { method: 'GET', signal }),
    refetchInterval: 30_000,
    staleTime: 25_000,
    retry: false,
  })
  const scrape = query.data?.find((series) => series.key === 'scrape')?.points.at(-1)?.value

  return (
    <PageSection title="Prometheus metrics" description="Portfolio, execution and exchange reconciliation history. Missing or stale samples are shown as gaps." actions={
      <select
        aria-label="Metrics time range"
        className="rounded-md border border-[var(--color-border)] bg-[var(--color-surface)] px-3 py-2 text-sm"
        value={hours}
        onChange={(event) => setHours(Number(event.target.value))}
      >
        <option value={1}>Last hour</option>
        <option value={6}>Last 6 hours</option>
        <option value={24}>Last 24 hours</option>
      </select>
    }>
      {query.isPending && <LoadingSkeleton className="h-48" />}
      {query.isError && <ErrorState title="Metrics unavailable" description="The dashboard could not retrieve Prometheus data." />}
      {!query.isError && query.data && (
        <div className="space-y-4">
          <p className="text-sm text-[var(--color-text-muted)]" aria-live="polite">
            Strategy exporter {scrape === 1 ? 'reachable' : scrape === 0 ? 'unreachable' : 'awaiting samples'}
          </p>
          <div className="grid gap-4 md:grid-cols-2 xl:grid-cols-3">
            {metrics.map(({ key, label, suffix, description }) => {
              const points = query.data.find((series) => series.key === key)?.points ?? []
              const latest = points.at(-1)?.value
              return (
                <Card key={key} className="min-w-0 p-4">
                  <h3 className="text-sm font-medium">{label}</h3>
                  <p className="mt-1 min-h-8 text-xs text-[var(--color-text-muted)]">{description}</p>
                  <p className="mb-3 mt-1 text-xl font-semibold">
                    {latest == null ? 'No recent sample' : number.format(latest) + suffix}
                  </p>
                  {points.some((point) => point.value != null) && (
                    <div className="h-36">
                      <ResponsiveContainer width="100%" height="100%">
                        <LineChart data={points}>
                          <CartesianGrid vertical={false} stroke="var(--color-border)" />
                          <XAxis dataKey="timestamp" tickFormatter={displayTime} minTickGap={40} tick={{ fontSize: 11 }} />
                          <YAxis domain={['auto', 'auto']} width={45} tick={{ fontSize: 11 }} />
                          <Tooltip labelFormatter={(time) => new Date(Number(time) * 1000).toLocaleString()} />
                          <Line dataKey="value" name={label} stroke="#38bdf8" strokeWidth={2} connectNulls={false} dot={false} isAnimationActive={false} />
                        </LineChart>
                      </ResponsiveContainer>
                    </div>
                  )}
                </Card>
              )
            })}
          </div>
        </div>
      )}
    </PageSection>
  )
}
