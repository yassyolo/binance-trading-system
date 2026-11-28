import { useState } from 'react'
import type { ReactNode } from 'react'
import { CirclePlay, Square } from 'lucide-react'
import { ApiError } from '@/api/api-error'
import { Button } from '@/components/ui/Button'
import { Card } from '@/components/ui/Card'
import { ConfirmActionDialog } from '@/components/ui/ConfirmActionDialog'
import { ErrorState } from '@/components/ui/ErrorState'
import { botCommandValues } from '@/features/bots/bot-enums'
import { useSendBotCommand } from '@/features/bots/bots.queries'

interface PendingCommand {
  command: number
  label: string
  description: string
}

interface BotCommandPanelProps {
  botName: string
}

const actions: Array<PendingCommand & { icon: ReactNode }> = [
  {
    command: botCommandValues.Start,
    label: 'Start',
    description: 'Start runtime execution.',
    icon: <CirclePlay size={15} />,
  },
  {
    command: botCommandValues.Stop,
    label: 'Stop',
    description: 'Stop new entries. Existing positions remain under strategy management.',
    icon: <Square size={15} />,
  },
]

export function BotCommandPanel({ botName }: BotCommandPanelProps) {
  const [pending, setPending] = useState<PendingCommand | null>(null)
  const [reason, setReason] = useState('')
  const mutation = useSendBotCommand(botName)
  const error = mutation.error instanceof ApiError ? mutation.error : null

  function resetDialog() {
    setPending(null)
    setReason('')
  }

  function execute() {
    if (!pending || !reason.trim()) 
      return

    mutation.mutate(
      {
        command: pending.command,
        reason: reason.trim(),
      },
      {
        onSuccess: resetDialog,
      },
    )
  }

  return (
    <>
      <Card className="p-6">
        <div className="flex items-start justify-between gap-6">
          <div>
            <h3 className="text-sm font-semibold">Runtime commands</h3>
            <p className="mt-1 text-xs leading-5 text-[var(--color-text-muted)]">
              Commands are queued and processed asynchronously in the backend.
            </p>
          </div>

        </div>

        {error && !pending && (
          <div className="mt-5">
            <ErrorState title="Command failed" description={error.message} />
          </div>
        )}

        <div className="mt-6 flex flex-wrap gap-2">
          {actions.map((action) => (
            <Button key={action.label}
              variant="secondary"
              leftIcon={action.icon}
              onClick={() => {
                mutation.reset()
                setReason('')
                setPending(action)
              }}
            >
              {action.label}
            </Button>
          ))}
        </div>
      </Card>

      <ConfirmActionDialog
        open={pending !== null}
        title={`${pending?.label ?? 'Command'} ${botName}?`}
        description={pending?.description ?? ''}
        confirmLabel={pending?.label ?? 'Confirm'}
        busy={mutation.isPending}
        confirmDisabled={!reason.trim()}
        onClose={() => {
          if (!mutation.isPending) resetDialog()
        }}
        onConfirm={execute}
      >
        <div>
          <label className="block">
            <span className="mb-2 block text-xs font-medium text-[var(--color-text-secondary)]">
              Reason
            </span>

            <input autoFocus value={reason} onChange={(event) => setReason(event.target.value)} placeholder="Required command reason" className="h-10 w-full rounded-xl border border-[var(--color-border)] bg-[var(--color-app)] px-3 text-sm outline-none focus:border-[#454954]" />
          </label>

          {error && (<p className="mt-4 text-xs leading-5 text-[var(--color-danger)]"> {error.message} </p>)}
        </div>
      </ConfirmActionDialog>
    </>
  )
}
