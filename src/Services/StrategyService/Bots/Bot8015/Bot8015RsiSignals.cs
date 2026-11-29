using TradingSystem.Application.MarketData;
using TradingSystem.Application.Time;
using TradingSystem.Domain.Enums;
using TradingSystem.Domain.MarketData;
using TradingSystem.Strategies.Reversion;
using StrategyService.Bots.Common.Trailing;

namespace StrategyService.Bots.Bot8015;

public sealed class Bot8015RsiSignals(IHistoricalCandleSource candles, IClock clock)
    : HourlyTrailingSignals(candles, clock)
{
    public override string BotName => "BOT8015";
    public override string Symbol => "BTCUSDC";
    public override string StrategyVersion => Bot8015RsiReversion.Version;
    public override string SignalSource => Bot8015RsiReversion.Source;
    public override PositionMode Mode => PositionMode.RsiReversion;
    public override int CandleHours => 4;
    public override bool AllowsProduction => true;
    public override decimal? InitialRiskBudget => Bot8015RsiReversion.RiskBudget;
    public override decimal? RewardMultiple => Bot8015RsiReversion.RewardMultiple;
    public override TimeSpan MaximumPositionHold => Bot8015RsiReversion.MaximumHold;
    protected override string EntryReason => "4h RSI(12) crossed back into range in a weak trend.";

    protected override TrailingEntry? FindEntry(MarketCandle[] history, DateTime end, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var entry = Bot8015RsiReversion.FindEntry(history);
        return entry is null ? null : new(end, entry.Side, entry.StopDistance);
    }
}
