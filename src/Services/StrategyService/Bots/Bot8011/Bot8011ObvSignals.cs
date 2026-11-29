using StrategyService.Bots.Common.Trailing;
using TradingSystem.Application.MarketData;
using TradingSystem.Application.Time;
using TradingSystem.Domain.Enums;
using TradingSystem.Domain.MarketData;
using TradingSystem.Strategies.Reversion;

namespace StrategyService.Bots.Bot8011;

public sealed class Bot8011ObvSignals(IHistoricalCandleSource candles, IClock clock)
    : HourlyTrailingSignals(candles, clock)
{
    public override string BotName => "BOT8011";
    public override string Symbol => "BTCUSDC";
    public override string StrategyVersion => Bot8011ObvTrend.Version;
    public override string SignalSource => Bot8011ObvTrend.Source;
    public override PositionMode Mode => PositionMode.ObvTrend;
    public override int CandleHours => 4;
    public override bool AllowsProduction => true;
    public override decimal? InitialRiskBudget => Bot8015RsiReversion.RiskBudget;
    public override decimal? RewardMultiple => Bot8011ObvTrend.RewardMultiple;
    public override TimeSpan MaximumPositionHold => TimeSpan.FromDays(4);
    protected override string EntryReason => "4h OBV crossed its EMA(18) in the price-trend direction.";

    protected override TrailingEntry? FindEntry(MarketCandle[] history, DateTime end, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Bot8011ObvTrend.FindEntry(history) is { } signal ? new(end, signal.Side, signal.Distance) : null;
    }
}
