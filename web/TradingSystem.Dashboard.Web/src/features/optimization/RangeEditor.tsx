import { Plus, Trash2 } from 'lucide-react'
import { Button } from '@/components/ui/Button'
import type { OptimizationRangePreset } from '@/features/bots/bot-options'
import { combinationsForRange } from '@/features/optimization/optimization-formatters'

export interface RangeRow {
  id: string
  name: string
  from: string
  to: string
  step: string
}

interface RangeEditorProps {
  rows: RangeRow[]
  presets: OptimizationRangePreset[]
  onChange: (rows: RangeRow[]) => void
}

export function RangeEditor({
  rows,
  presets,
  onChange,
}: RangeEditorProps) {
  function add() {
    const preset = presets.find(
      (candidate) => !rows.some((row) => row.name === candidate.name),
    )

    onChange([
      ...rows,
      {
        id: crypto.randomUUID(),
        name: preset?.name ?? '',
        from: preset?.from ?? '',
        to: preset?.to ?? '',
        step: preset?.step ?? '',
      },
    ])
  }

  function update(
    id: string,
    field: keyof Omit<RangeRow, 'id'>,
    value: string,
  ) {
    onChange(
      rows.map((row) => {
        if (row.id !== id)
          return row

        if (field === 'name') {
          const preset = presets.find((item) => item.name === value)
          return preset
            ? { ...row, name: value, from: preset.from, to: preset.to, step: preset.step }
            : { ...row, name: value }
        }

        return { ...row, [field]: value }
      }),
    )
  }

  function remove(id: string) {
    onChange(rows.filter((row) => row.id !== id))
  }

  return (
    <div>
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h4 className="text-xs font-semibold">Parameter ranges</h4>
        </div>

        <Button size="sm" leftIcon={<Plus size={14} />} onClick={add}>
          Add range
        </Button>
      </div>

      <div className="mt-4 overflow-x-auto rounded-xl border border-[var(--color-border)]">
        <div className="min-w-[760px]">
          <div className="grid grid-cols-[1.6fr_1fr_1fr_1fr_100px_40px] gap-2 border-b border-[var(--color-border)] bg-[var(--color-surface-strong)] px-3 py-2 text-[10px] font-medium uppercase tracking-[0.08em] text-[var(--color-text-muted)]">
            <span>Name</span>
            <span>From</span>
            <span>To</span>
            <span>Step</span>
            <span className="text-right">Candidates</span>
            <span />
          </div>

          {rows.length === 0 ? (
            <div className="px-4 py-8 text-center text-xs text-[var(--color-text-muted)]">
              Add at least one parameter range.
            </div>
          ) : (
            rows.map((row) => {
              const count = combinationsForRange(
                Number(row.from),
                Number(row.to),
                Number(row.step),
              )

              return (
                <div
                  key={row.id}
                  className="grid grid-cols-[1.6fr_1fr_1fr_1fr_100px_40px] items-center gap-2 border-b border-[var(--color-border)] px-3 py-2 last:border-b-0"
                >
                  <select
                    className={inputClass}
                    value={row.name}
                    onChange={(event) => update(row.id, 'name', event.target.value)}
                  >
                    <option value="">Select parameter</option>
                    {presets.map((preset) => (
                      <option key={preset.name} value={preset.name}>
                        {preset.name}
                      </option>
                    ))}
                  </select>

                  <input
                    className={inputClass}
                    type="number"
                    step="any"
                    value={row.from}
                    onChange={(event) => update(row.id, 'from', event.target.value)}
                  />

                  <input
                    className={inputClass}
                    type="number"
                    step="any"
                    value={row.to}
                    onChange={(event) => update(row.id, 'to', event.target.value)}
                  />

                  <input
                    className={inputClass}
                    type="number"
                    min="0"
                    step="any"
                    value={row.step}
                    onChange={(event) => update(row.id, 'step', event.target.value)}
                  />

                  <span className="text-right font-mono text-xs text-[var(--color-text-secondary)]">
                    {count || '—'}
                  </span>

                  <button
                    type="button"
                    title="Remove range"
                    aria-label="Remove range"
                    onClick={() => remove(row.id)}
                    className="grid size-8 place-items-center rounded-lg text-[var(--color-text-muted)] transition hover:bg-[var(--color-surface-hover)] hover:text-[var(--color-danger)]"
                  >
                    <Trash2 size={14} />
                  </button>
                </div>
              )
            })
          )}
        </div>
      </div>
    </div>
  )
}

const inputClass =
  'h-9 w-full rounded-lg border border-[var(--color-border)] bg-[var(--color-app)] px-2.5 text-xs text-[var(--color-text-primary)] outline-none transition placeholder:text-[var(--color-text-muted)] focus:border-[#454954]'
