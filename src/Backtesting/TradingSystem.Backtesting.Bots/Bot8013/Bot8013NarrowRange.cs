using TradingSystem.Backtesting.Bots.Common;
using TradingSystem.Backtesting.Bots.Models.Enums;
using TradingSystem.Domain.Enums;
using TradingSystem.Domain.MarketData;
using TradingSystem.Strategies.NarrowRange;
using Entry = TradingSystem.Backtesting.Bots.Common.SinglePositionTrailingBacktest.Entry;

namespace TradingSystem.Backtesting.Bots.Bot8013;

internal static class Bot8013NarrowRange
{
    public static Dictionary<DateTime, Entry> FindEntries(MarketCandle[] candles, Bot8013BacktestOptions options, CancellationToken ct)
    {
        var frame = options.NarrowRangeFrameHours;
        if (frame is not (1 or 2 or 4))
            throw new ArgumentOutOfRangeException(nameof(options.NarrowRangeFrameHours));
        ArgumentOutOfRangeException.ThrowIfNegative(options.NarrowRangeMinimumNotional);

        var start = candles[0].OpenTimeUtc;
        var first = start.Date.AddHours(start.Hour / frame * frame);
        if (first < start)
            first = first.AddHours(frame);
        if (candles[^1].OpenTimeUtc.AddMinutes(1) - first < TimeSpan.FromHours(frame * (NarrowRangeBreakout.WarmupBars + 1)))
            throw new ArgumentException($"Narrow-range breakout requires at least 73 complete {frame}h bars.", nameof(candles));

        return NarrowRangeBreakout.Find(candles, ct, frame, options.NarrowRangeStopAtrMultiple)
            .Where(entry => entry.End < candles[^1].CloseTimeUtc)
            .ToDictionary(entry => entry.End, entry => new Entry(
                new(entry.End.AddMilliseconds(-1), entry.Side == PositionSide.Long ? TradeSide.Long : TradeSide.Short,
                    NarrowRangeBreakout.Source),
                entry.StopDistance, "NARROW_RANGE_BREAKOUT"));
    }
}
