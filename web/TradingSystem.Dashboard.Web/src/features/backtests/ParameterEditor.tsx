import { createRequestId } from '@/api/request-id'
import { Plus, Trash2 } from 'lucide-react'

import { Button } from '@/components/ui/Button'
import type { ParameterSuggestion } from '@/features/bots/bot-options'

export interface ParameterRow {
  id: string
  name: string
  value: string
}

interface ParameterEditorProps {
  rows: ParameterRow[]
  suggestions: ParameterSuggestion[]
  onChange: (rows: ParameterRow[]) => void
}

export function ParameterEditor({
  rows,
  suggestions,
  onChange,
}: ParameterEditorProps) {
  function update(id: string, field: 'name' | 'value', value: string) {
    onChange(
      rows.map((row) =>
        row.id === id
          ? {
              ...row,
              [field]: value,
              ...(field === 'name' && !row.value
                ? { value: suggestions.find((item) => item.name === value)?.defaultValue ?? '' }
                : {}),
            }
          : row,
      ),
    )
  }

  function add() {
    const next = suggestions.find(
      (suggestion) => !rows.some((row) => row.name === suggestion.name),
    )

    onChange([
      ...rows,
      {
        id: createRequestId(),
        name: next?.name ?? '',
        value: next?.defaultValue ?? '',
      },
    ])
  }

  function remove(id: string) {
    onChange(rows.filter((row) => row.id !== id))
  }

  return (
    <div>
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h4 className="text-xs font-semibold">Strategy parameters</h4>
          <p className="mt-1 text-[11px] text-[var(--color-text-muted)]">
            Choose a supported option for the selected bot. Unknown names are still accepted by the API,
            but the worker ignores names that do not exist on that bot&apos;s backtest options.
          </p>
        </div>

        <Button size="sm" leftIcon={<Plus size={14} />} onClick={add}>
          Add parameter
        </Button>
      </div>

      {rows.length === 0 ? (
        <div className="mt-4 rounded-xl border border-dashed border-[var(--color-border)] px-4 py-6 text-center text-xs text-[var(--color-text-muted)]">
          {suggestions.length
            ? 'No overrides. Add a parameter to override the selected bot defaults.'
            : 'No verified parameter preset is available for this bot in the Dashboard source export; defaults will be used.'}
        </div>
      ) : (
        <div className="mt-4 space-y-2">
          {rows.map((row) => (
            <div key={row.id} className="grid grid-cols-[minmax(0,1fr)_minmax(0,1fr)_40px] items-center gap-2">
              {suggestions.length ? (
                <select
                  className={inputClass}
                  value={row.name}
                  onChange={(event) => update(row.id, 'name', event.target.value)}
                >
                  <option value="">Select parameter</option>
                  {suggestions.map((suggestion) => (
                    <option key={suggestion.name} value={suggestion.name}>
                      {suggestion.name}
                    </option>
                  ))}
                </select>
              ) : (
                <input
                  className={inputClass}
                  value={row.name}
                  onChange={(event) => update(row.id, 'name', event.target.value)}
                  placeholder="Parameter name"
                />
              )}

              <input
                className={inputClass}
                value={row.value}
                onChange={(event) => update(row.id, 'value', event.target.value)}
                placeholder="Value"
              />

              <button
                type="button"
                title="Remove parameter"
                aria-label="Remove parameter"
                onClick={() => remove(row.id)}
                className="grid size-9 place-items-center rounded-lg text-[var(--color-text-muted)] transition hover:bg-[var(--color-surface-hover)] hover:text-[var(--color-danger)]"
              >
                <Trash2 size={14} />
              </button>
            </div>
          ))}
        </div>
      )}
    </div>
  )
}

const inputClass =
  'h-9 w-full rounded-lg border border-[var(--color-border)] bg-[var(--color-app)] px-2.5 text-xs text-[var(--color-text-primary)] outline-none transition placeholder:text-[var(--color-text-muted)] focus:border-[#454954]'