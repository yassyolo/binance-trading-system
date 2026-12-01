using Microsoft.Extensions.Options;
using StrategyService.Bots.Bot8013.Configuration;
using StrategyService.Bots.Common.Trailing;
using TradingSystem.Application.MarketData;
using TradingSystem.Application.Time;
using TradingSystem.Domain.Enums;
using TradingSystem.Domain.MarketData;
using TradingSystem.Strategies.NarrowRange;

namespace StrategyService.Bots.Bot8013.NarrowRange;

public sealed class Bot8013NarrowRangeSignals(
    IHistoricalCandleSource candles, IClock clock, IOptions<Bot8013Options> options)
    : HourlyTrailingSignals(candles, clock)
{
    public override string BotName => options.Value.BotName;
    public override string Symbol => options.Value.Symbol;
    public override string StrategyVersion => NarrowRangeBreakout.Version;
    public override string SignalSource => NarrowRangeBreakout.Source;
    public override PositionMode Mode => PositionMode.NarrowRange;
    public override bool AllowsProduction => options.Value.EnableNarrowRangeProduction;
    public override decimal? InitialRiskBudget => AllowsProduction ? options.Value.NarrowRangeProductionRiskUsdc : null;
    private int FrameHours => AllowsProduction ? options.Value.NarrowRangeProductionFrameHours : 2;
    protected override string EntryReason => $"Breakout after a narrow {FrameHours}h range.";

    protected override TrailingEntry? FindEntry(MarketCandle[] history, DateTime end, CancellationToken ct)
    {
        if (end.Hour % FrameHours != 0)
            return null;

        var stopAtr = AllowsProduction ? options.Value.NarrowRangeProductionStopAtrMultiple : NarrowRangeBreakout.DefaultStopAtrMultiple;
        var entry = NarrowRangeBreakout.Find(history, ct, FrameHours, stopAtr).LastOrDefault(candidate => candidate.End == end);
        return entry is null ? null : new(entry.End, entry.Side, entry.StopDistance);
    }
}
