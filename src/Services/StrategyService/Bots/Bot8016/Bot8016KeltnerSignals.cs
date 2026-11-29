using StrategyService.Bots.Common.Trailing;
using TradingSystem.Application.MarketData;
using TradingSystem.Application.Time;
using TradingSystem.Domain.Enums;
using TradingSystem.Domain.MarketData;
using TradingSystem.Strategies.Reversion;

namespace StrategyService.Bots.Bot8016;

public sealed class Bot8016KeltnerSignals(IHistoricalCandleSource candles, IClock clock)
    : HourlyTrailingSignals(candles, clock)
{
    public override string BotName => "BOT8016";
    public override string Symbol => "BTCUSDC";
    public override string StrategyVersion => Bot8016KeltnerReversion.Version;
    public override string SignalSource => Bot8016KeltnerReversion.Source;
    public override PositionMode Mode => PositionMode.KeltnerReversion;
    public override int CandleHours => 4;
    public override bool AllowsProduction => true;
    public override decimal? InitialRiskBudget => Bot8015RsiReversion.RiskBudget;
    public override decimal? RewardMultiple => Bot8016KeltnerReversion.RewardMultiple;
    public override TimeSpan MaximumPositionHold => TimeSpan.FromDays(4);
    protected override string EntryReason => "4h close crossed above the Keltner channel in a weak trend.";

    protected override TrailingEntry? FindEntry(MarketCandle[] history, DateTime end, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Bot8016KeltnerReversion.FindShortStopDistance(history) is { } distance
            ? new(end, PositionSide.Short, distance)
            : null;
    }
}
