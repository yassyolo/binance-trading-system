using TradingSystem.Backtesting.Bots.Common;
using TradingSystem.Backtesting.Bots.Models.Enums;
using TradingSystem.Domain.Enums;
using TradingSystem.Domain.MarketData;
using TradingSystem.Strategies.NarrowRange;
using Entry = TradingSystem.Backtesting.Bots.Common.SinglePositionTrailingBacktest.Entry;

namespace TradingSystem.Backtesting.Bots.Bot8013;

internal static class Bot8013NarrowRange
{
    public static Dictionary<DateTime, Entry> FindEntries(MarketCandle[] candles, CancellationToken ct)
    {
        var start = candles[0].OpenTimeUtc;
        var first = start.Date.AddHours(start.Hour / 2 * 2);
        if (first < start)
            first = first.AddHours(2);
        if (candles[^1].OpenTimeUtc.AddMinutes(1) - first < TimeSpan.FromHours(2 * (NarrowRangeBreakout.WarmupBars + 1)))
            throw new ArgumentException("Narrow-range breakout requires at least 73 complete 2h bars.", nameof(candles));

        return NarrowRangeBreakout.Find(candles, ct)
            .Where(entry => entry.End < candles[^1].CloseTimeUtc)
            .ToDictionary(entry => entry.End, entry => new Entry(
                new(entry.End.AddMilliseconds(-1), entry.Side == PositionSide.Long ? TradeSide.Long : TradeSide.Short,
                    NarrowRangeBreakout.Source),
                entry.StopDistance, "NARROW_RANGE_BREAKOUT"));
    }
}
