import { useMemo, useState } from 'react'
import type { FormEvent, ReactNode } from 'react'
import { Play, RotateCcw, SlidersHorizontal } from 'lucide-react'

import { ApiError } from '@/api/api-error'
import { Button } from '@/components/ui/Button'
import { Card } from '@/components/ui/Card'
import { ErrorState } from '@/components/ui/ErrorState'
import { BotSelect } from '@/features/bots/BotSelect'
import {
  optimizationBots,
  optimizationRangePresets,
  signalSourceOptions,
} from '@/features/bots/bot-options'
import { RangeEditor, type RangeRow } from '@/features/optimization/RangeEditor'
import {
  combinationsForRange,
  localInputValue,
} from '@/features/optimization/optimization-formatters'
import { useCreateOptimization } from '@/features/optimization/optimization.queries'
import type { JobAcceptedDto, OptimizationRangeDto } from '@/types/optimization'

interface CreateOptimizationFormProps {
  onAccepted: (job: JobAcceptedDto) => void
}

function initialDates() {
  const now = new Date()
  const from = new Date(now)
  from.setDate(from.getDate() - 90)

  return {
    from: localInputValue(from),
    to: localInputValue(now),
  }
}

function defaultRanges(botName: string): RangeRow[] {
  const first = optimizationRangePresets(botName)[0]

  return first
    ? [{
        id: crypto.randomUUID(),
        name: first.name,
        from: first.from,
        to: first.to,
        step: first.step,
      }]
    : []
}

export function CreateOptimizationForm({ onAccepted }: CreateOptimizationFormProps) {
  const dates = initialDates()
  const [botName, setBotName] = useState('BOT8012')
  const [symbol, setSymbol] = useState('BTCUSDC')
  const [fromDate, setFromDate] = useState(dates.from)
  const [toDate, setToDate] = useState(dates.to)
  const [initialBalance, setInitialBalance] = useState('10000')
  const [signalSource, setSignalSource] = useState('Internal')
  const [topResults, setTopResults] = useState('10')
  const [walkForward, setWalkForward] = useState(false)
  const [trainBars, setTrainBars] = useState('1000')
  const [testBars, setTestBars] = useState('250')
  const [stepBars, setStepBars] = useState('250')
  const [ranges, setRanges] = useState<RangeRow[]>(() => defaultRanges('BOT8012'))

  const presets = optimizationRangePresets(botName)
  const mutation = useCreateOptimization()
  const error = mutation.error instanceof ApiError ? mutation.error : null

  const combinationCount = useMemo(() => {
    if (ranges.length === 0) return 0

    return ranges.reduce((total, range) => {
      const count = combinationsForRange(
        Number(range.from),
        Number(range.to),
        Number(range.step),
      )

      if (count <= 0) return 0
      return total * count
    }, 1)
  }, [ranges])

  function changeBot(value: string) {
    setBotName(value)
    setRanges(defaultRanges(value))
  }

  function reset() {
    const resetDates = initialDates()

    setBotName('BOT8012')
    setSymbol('BTCUSDC')
    setFromDate(resetDates.from)
    setToDate(resetDates.to)
    setInitialBalance('10000')
    setSignalSource('Internal')
    setTopResults('10')
    setWalkForward(false)
    setTrainBars('1000')
    setTestBars('250')
    setStepBars('250')
    setRanges(defaultRanges('BOT8012'))
    mutation.reset()
  }

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()

    const fromUtc = new Date(fromDate)
    const toUtc = new Date(toDate)

    if (
      Number.isNaN(fromUtc.getTime()) ||
      Number.isNaN(toUtc.getTime()) ||
      fromUtc >= toUtc
    ) {
      return
    }

    const rangeDtos: OptimizationRangeDto[] = ranges.map((range) => ({
      name: range.name.trim(),
      from: Number(range.from),
      to: Number(range.to),
      step: Number(range.step),
    }))

    mutation.mutate(
      {
        botName,
        symbol: symbol.trim().toUpperCase(),
        fromUtc: fromUtc.toISOString(),
        toUtc: toUtc.toISOString(),
        initialBalance: Number(initialBalance),
        signalSource: signalSource.trim(),
        ranges: rangeDtos,
        topResults: Number(topResults),
        walkForward,
        trainBars: walkForward ? Number(trainBars) : null,
        testBars: walkForward ? Number(testBars) : null,
        stepBars: walkForward ? Number(stepBars) : null,
      },
      { onSuccess: onAccepted },
    )
  }

  return (
    <form onSubmit={submit} className="space-y-5">
      {error && (
        <ErrorState
          title="Optimization request failed"
          description={error.message}
        />
      )}

      <Card className="p-6">
        <div className="flex flex-wrap items-start justify-between gap-6">
          <div>
            <div className="flex items-center gap-2">
              <SlidersHorizontal
                size={17}
                className="text-[var(--color-text-secondary)]"
              />
              <h3 className="text-sm font-semibold">New optimization</h3>
            </div>

            <p className="mt-2 max-w-3xl text-xs leading-5 text-[var(--color-text-muted)]">
              Choose standard parameter optimization or walk-forward validation. Both use the same candidate ranges, but walk-forward evaluates selected parameters on sequential out-of-sample windows.
            </p>
          </div>

          <div className="rounded-xl border border-[var(--color-border)] bg-[var(--color-surface-strong)] px-4 py-3 text-right">
            <p className="text-[10px] uppercase tracking-[0.10em] text-[var(--color-text-muted)]">
              Grid combinations
            </p>
            <p className="mt-1 font-mono text-xl font-semibold">
              {combinationCount.toLocaleString('en-US')}
            </p>
          </div>
        </div>

        <div className="mt-6 grid gap-4 md:grid-cols-2 xl:grid-cols-4">
          <Field label="Bot">
            <BotSelect
              className={inputClass}
              value={botName}
              allowedBots={optimizationBots}
              onChange={changeBot}
            />
          </Field>

          <Field label="Symbol">
            <input
              className={inputClass}
              value={symbol}
              onChange={(event) => setSymbol(event.target.value)}
              required
            />
          </Field>

          <Field label="Signal source">
            <select
              className={inputClass}
              value={signalSource}
              onChange={(event) => setSignalSource(event.target.value)}
              required
            >
              {signalSourceOptions.map((source) => (
                <option key={source} value={source}>
                  {source}
                </option>
              ))}
            </select>
          </Field>

          <Field label="Initial balance (USDC)">
            <input
              className={inputClass}
              type="number"
              min="0.01"
              step="any"
              value={initialBalance}
              onChange={(event) => setInitialBalance(event.target.value)}
              required
            />
          </Field>
        </div>

        <div className="mt-4 grid gap-4 md:grid-cols-2 xl:grid-cols-4">
          <Field label="From">
            <input
              className={inputClass}
              type="datetime-local"
              value={fromDate}
              onChange={(event) => setFromDate(event.target.value)}
              required
            />
          </Field>

          <Field label="To">
            <input
              className={inputClass}
              type="datetime-local"
              value={toDate}
              onChange={(event) => setToDate(event.target.value)}
              required
            />
          </Field>

          <Field label="Top results">
            <input
              className={inputClass}
              type="number"
              min="1"
              value={topResults}
              onChange={(event) => setTopResults(event.target.value)}
              required
            />
          </Field>
        </div>

        <div className="mt-7 border-t border-[var(--color-border)] pt-6">
          <RangeEditor
            rows={ranges}
            presets={presets}
            onChange={setRanges}
          />
        </div>

        <div className="mt-7 border-t border-[var(--color-border)] pt-6">
          <p className="mb-3 text-xs font-medium text-[var(--color-text-secondary)]">
            Evaluation mode
          </p>

          <div className="grid gap-3 md:grid-cols-2">
            <button
              type="button"
              onClick={() => setWalkForward(false)}
              className={`rounded-xl border p-4 text-left transition ${
                !walkForward
                  ? 'border-[var(--color-info)] bg-[rgba(96,165,250,0.08)]'
                  : 'border-[var(--color-border)] bg-[var(--color-app)]'
              }`}
            >
              <p className="text-sm font-semibold">Parameter optimization</p>
              <p className="mt-1 text-xs leading-5 text-[var(--color-text-muted)]">
                Evaluate every parameter combination on the selected historical period and rank the best trials.
              </p>
            </button>

            <button
              type="button"
              onClick={() => setWalkForward(true)}
              className={`rounded-xl border p-4 text-left transition ${
                walkForward
                  ? 'border-[var(--color-info)] bg-[rgba(96,165,250,0.08)]'
                  : 'border-[var(--color-border)] bg-[var(--color-app)]'
              }`}
            >
              <p className="text-sm font-semibold">Walk-forward</p>
              <p className="mt-1 text-xs leading-5 text-[var(--color-text-muted)]">
                Optimize on train windows and validate the selected parameters on later unseen test windows.
              </p>
            </button>
          </div>

          {walkForward && (
            <div className="mt-4 grid gap-4 md:grid-cols-3">
              <Field label="Train bars">
                <input
                  className={inputClass}
                  type="number"
                  min="1"
                  value={trainBars}
                  onChange={(event) => setTrainBars(event.target.value)}
                  required
                />
              </Field>

              <Field label="Test bars">
                <input
                  className={inputClass}
                  type="number"
                  min="1"
                  value={testBars}
                  onChange={(event) => setTestBars(event.target.value)}
                  required
                />
              </Field>

              <Field label="Step bars">
                <input
                  className={inputClass}
                  type="number"
                  min="1"
                  value={stepBars}
                  onChange={(event) => setStepBars(event.target.value)}
                  required
                />
              </Field>
            </div>
          )}
        </div>


        <div className="mt-7 flex flex-wrap justify-end gap-2">
          <Button
            leftIcon={<RotateCcw size={15} />}
            onClick={reset}
            disabled={mutation.isPending}
          >
            Reset
          </Button>

          <Button
            type="submit"
            variant="primary"
            leftIcon={<Play size={15} />}
            disabled={mutation.isPending || combinationCount === 0}
          >
            {mutation.isPending ? 'Queueing…' : walkForward ? 'Run walk-forward' : 'Run optimization'}
          </Button>
        </div>
      </Card>
    </form>
  )
}

const inputClass =
  'h-10 w-full rounded-xl border border-[var(--color-border)] bg-[var(--color-app)] px-3 text-sm text-[var(--color-text-primary)] outline-none transition placeholder:text-[var(--color-text-muted)] focus:border-[#454954]'

function Field({ label, children }: { label: string; children: ReactNode }) {
  return (
    <label>
      <span className="mb-2 block text-xs font-medium text-[var(--color-text-secondary)]">
        {label}
      </span>
      {children}
    </label>
  )
}
