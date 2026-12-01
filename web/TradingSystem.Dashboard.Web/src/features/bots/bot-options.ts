export const knownBots = [
  'BOT8011',
  'BOT8012',
  'BOT8013',
  'BOT8014',
  'BOT8015',
  'BOT8016',
] as const

export function requiredBacktestSymbol(botName: string) {
  return ['BOT8012', 'BOT8013'].includes(botName.trim().toUpperCase()) ? 'BTCUSDC' : undefined
}

export const signalSourceOptions = [
  'Internal',
  'TradingView',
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
      return [
        { name: 'EntryMode', defaultValue: 'VolatilityCompression' },
        { name: 'CompressionStopAtrMultiple', defaultValue: '2' },
        { name: 'CompressionInitialRiskUsdc', defaultValue: '0.50' },
        { name: 'CompressionMinimumNotional', defaultValue: '50' },
        { name: 'CompressionMaximumBreakoutAtr' },
        { name: 'CompressionEnableFastTrailing' },
        ...tpOnlyGridParameters,
        { name: 'StopLossDistance' },
        { name: 'MinimumAdx' },
      ]
    case 'BOT8013':
      return [
        { name: 'EntryMode', defaultValue: 'NarrowRange' },
        { name: 'NarrowRangeFrameHours', defaultValue: '1' },
        { name: 'NarrowRangeStopAtrMultiple', defaultValue: '1.5' },
        { name: 'NarrowRangeInitialRiskUsdc', defaultValue: '0.50' },
        { name: 'NarrowRangeMinimumNotional', defaultValue: '50' },
        ...tpOnlyGridParameters,
      ]
    case 'BOT8014':
      return [{ name: 'EntryMode', defaultValue: 'BollingerAdx' }, { name: 'MaxInitialRiskUsdc', defaultValue: '5' }, ...tpOnlyGridParameters]
    default:
      return []
  }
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
