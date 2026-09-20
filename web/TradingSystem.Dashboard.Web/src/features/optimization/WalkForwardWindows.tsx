import { DataTable, type DataTableColumn } from '@/components/ui/DataTable'
import { EmptyState } from '@/components/ui/EmptyState'
import { ErrorState } from '@/components/ui/ErrorState'
import { LoadingSkeleton } from '@/components/ui/LoadingSkeleton'
import {
  money,
  percent,
  pnlClass,
  score,
  utcDate,
} from '@/features/optimization/optimization-formatters'
import { useWalkForwardWindows } from '@/features/optimization/optimization.queries'
import type { WalkForwardWindowDto } from '@/types/optimization'

const columns: DataTableColumn<WalkForwardWindowDto>[] = [
  {
    key: 'window',
    header: 'Window',
    render: (row) => (
      <span className="font-mono font-semibold">
        #{row.windowNumber}
      </span>
    ),
  },
  {
    key: 'train',
    header: 'Train period',
    render: (row) => (
      <div className="whitespace-nowrap text-xs">
        <p>{utcDate(row.trainFromUtc)}</p>
        <p className="mt-1 text-[var(--color-text-muted)]">
          → {utcDate(row.trainToUtc)}
        </p>
      </div>
    ),
  },
  {
    key: 'test',
    header: 'Test period',
    render: (row) => (
      <div className="whitespace-nowrap text-xs">
        <p>{utcDate(row.testFromUtc)}</p>
        <p className="mt-1 text-[var(--color-text-muted)]">
          → {utcDate(row.testToUtc)}
        </p>
      </div>
    ),
  },
  {
    key: 'scores',
    header: 'Score train → test',
    align: 'right',
    render: (row) => (
      <span className="font-mono text-xs">
        {score(row.inSampleScore)} → {score(row.outOfSampleScore)}
      </span>
    ),
  },
  {
    key: 'profit',
    header: 'OOS net profit',
    align: 'right',
    render: (row) => (
      <span className={pnlClass(row.outOfSampleNetProfit)}>
        {money(row.outOfSampleNetProfit)}
      </span>
    ),
  },
  {
    key: 'winRate',
    header: 'OOS win rate',
    align: 'right',
    render: (row) => percent(row.outOfSampleWinRatePercent),
  },
  {
    key: 'drawdown',
    header: 'OOS max DD',
    align: 'right',
    render: (row) => percent(row.outOfSampleDrawdownPercent),
  },
  {
    key: 'trades',
    header: 'Trades train → test',
    align: 'right',
    render: (row) => `${row.inSampleTrades} → ${row.outOfSampleTrades}`,
  },
  {
    key: 'parameters',
    header: 'Selected parameters',
    render: (row) => (
      <div className="flex max-w-[420px] flex-wrap gap-1.5">
        {Object.entries(row.selectedParameters).map(([name, value]) => (
          <span
            key={name}
            className="rounded-lg border border-[var(--color-border)] bg-[var(--color-app)] px-2 py-1 font-mono text-[10px] text-[var(--color-text-secondary)]"
          >
            {name}={value}
          </span>
        ))}
      </div>
    ),
  },
]

export function WalkForwardWindows({ runId }: { runId: string | null }) {
  const query = useWalkForwardWindows(runId)

  if (!runId) {
    return (
      <EmptyState
        title="Select a walk-forward run"
        description="Choose a persisted walk-forward run above to inspect every train/test window."
      />
    )
  }

  if (query.isPending) {
    return (
      <div className="space-y-2">
        {Array.from({ length: 5 }, (_, index) => (
          <LoadingSkeleton key={index} className="h-14 w-full" />
        ))}
      </div>
    )
  }

  if (query.isError) {
    return (
      <ErrorState
        title="Walk-forward windows unavailable"
        description={query.error.message}
      />
    )
  }

  if (!query.data?.length) {
    return (
      <EmptyState
        title="No walk-forward windows"
        description="The selected run has no persisted train/test windows."
      />
    )
  }

  return (
    <div className="overflow-x-auto">
      <div className="min-w-[1450px]">
        <DataTable
          columns={columns}
          rows={query.data}
          rowKey={(row) => String(row.windowNumber)}
        />
      </div>
    </div>
  )
}
