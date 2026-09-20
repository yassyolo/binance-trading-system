import { knownBots } from '@/features/bots/bot-options'
import { useBots } from '@/features/bots/bots.queries'

interface BotSelectProps {
  value: string
  onChange: (value: string) => void
  includeAll?: boolean
  allowedBots?: readonly string[]
  className?: string
  allLabel?: string
}

export function BotSelect({
  value,
  onChange,
  includeAll = false,
  allowedBots,
  className = '',
  allLabel = 'All bots',
}: BotSelectProps) {
  const query = useBots()

  const configured = query.data?.map((bot) => bot.botName) ?? []
  const fallback = allowedBots?.length ? [...allowedBots] : [...knownBots]

  const bots = [...new Set(configured.length ? configured : fallback)]
    .filter((bot) => !allowedBots || allowedBots.includes(bot))
    .sort()

  if (value && !bots.includes(value))
    bots.unshift(value)

  return (
    <select
      className={className}
      value={value}
      onChange={(event) => onChange(event.target.value)}
      disabled={query.isPending && bots.length === 0}
    >
      {includeAll && <option value="">{allLabel}</option>}
      {bots.map((bot) => (
        <option key={bot} value={bot}>
          {bot}
        </option>
      ))}
    </select>
  )
}
