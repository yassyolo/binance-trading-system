export interface AnalyticsSummaryDto {
  totalPnl: number
  dailyPnl: number
  weeklyPnl: number
  monthlyPnl: number
  winRate: number
  averageWin: number
  averageLoss: number
  maxDrawdownPercent: number
  averageHoldingMinutes: number
  signals: number
  openedSignals: number
  blockedSignals: number
  blockReasons: Record<string, number>
  longPnl: number
  shortPnl: number
}

export interface EquityPointDto {
  timeUtc: string
  equity: number
  drawdownPercent: number
}

export interface AnalyticsFilter {
  botName?: string
  symbol?: string
  fromUtc?: string
  toUtc?: string
}
