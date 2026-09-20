export const knownBots = [
  'BOT8011',
  'BOT8012',
  'BOT8013',
  'BOT8014',
  'BOT8015',
  'BOT8016',
] as const

export const strategyTypeOptions = [
  'ProtectedStop3',
  'TpOnlyGrid',
  'AlligatorMultiTimeframe',
] as const

export const signalSourceOptions = [
  'Internal',
  'TradingView',
] as const

export const optimizationBots = [
  'BOT8012',
  'BOT8013',
  'BOT8014',
] as const

export interface ParameterSuggestion {
  name: string
  defaultValue?: string
}

const tpOnlyGridParameters: ParameterSuggestion[] = [
  { name: 'PriceDistance', defaultValue: '400' },
  { name: 'ProfitDistance', defaultValue: '200' },
  { name: 'CooldownSeconds', defaultValue: '180' },
  { name: 'OrderSideLimit', defaultValue: '2' },
]

export function backtestParameterSuggestions(botName: string): ParameterSuggestion[] {
  switch (botName.trim().toUpperCase()) {
    case 'BOT8012':
    case 'BOT8013':
    case 'BOT8014':
      return tpOnlyGridParameters
    default:
      return []
  }
}

export interface OptimizationRangePreset {
  name: string
  from: string
  to: string
  step: string
}

const tpOnlyGridRanges: OptimizationRangePreset[] = [
  { name: 'PriceDistance', from: '200', to: '600', step: '100' },
  { name: 'ProfitDistance', from: '100', to: '300', step: '50' },
  { name: 'CooldownSeconds', from: '60', to: '300', step: '60' },
  { name: 'OrderSideLimit', from: '1', to: '4', step: '1' },
]

export function optimizationRangePresets(botName: string): OptimizationRangePreset[] {
  return optimizationBots.includes(botName.trim().toUpperCase() as typeof optimizationBots[number])
    ? tpOnlyGridRanges
    : []
}

export function signalSourceDescription(source: string) {
  switch (source.trim().toLowerCase()) {
    case 'internal':
      return 'Generated inside the trading system from market/indicator state.'
    case 'tradingview':
      return 'Received from the TradingView webhook integration.'
    default:
      return 'Persisted signal source reported by the backend.'
  }
}
