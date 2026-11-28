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
    protected override string EntryReason => "Breakout after a narrow 2h range.";

    protected override TrailingEntry? FindEntry(MarketCandle[] history, DateTime end, CancellationToken ct)
    {
        if (end.Hour % 2 != 0)
            return null;

        var entry = NarrowRangeBreakout.Find(history, ct).LastOrDefault(candidate => candidate.End == end);
        return entry is null ? null : new(entry.End, entry.Side, entry.StopDistance);
    }
}
