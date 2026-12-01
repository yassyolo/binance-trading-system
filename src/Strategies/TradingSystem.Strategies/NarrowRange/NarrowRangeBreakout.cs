using TradingSystem.Domain.Enums;
using TradingSystem.Domain.MarketData;

namespace TradingSystem.Strategies.NarrowRange;

public static class NarrowRangeBreakout
{
    public const int WarmupBars = 72;
    public const string Source = "internal-narrow-range";
    public const string Version = "narrow-range-v1";
    private const int Lookback = 9;
    private const decimal BreakoutBuffer = 0.35m;
    public const decimal DefaultStopAtrMultiple = 3m;

    public static IEnumerable<Entry> Find(IEnumerable<MarketCandle> candles, CancellationToken ct,
        int frameHours = 2, decimal stopAtrMultiple = DefaultStopAtrMultiple)
    {
        if (frameHours is not (1 or 2 or 4))
            throw new ArgumentOutOfRangeException(nameof(frameHours));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(stopAtrMultiple);

        var bars = candles.GroupBy(candle => candle.OpenTimeUtc.Date.AddHours(candle.OpenTimeUtc.Hour / frameHours * frameHours))
            .Where(group => group.Count() == frameHours * (group.First().Interval == "1h" ? 1 : 60))
            .Select(group => new Bar(group.Key.AddHours(frameHours), group.Max(candle => candle.High),
                group.Min(candle => candle.Low), group.Last().Close))
            .ToArray();

        if (bars.Length <= WarmupBars)
            yield break;

        var fast = bars[0].Close;
        var slow = fast;
        var atr = bars[0].Width;

        for (var i = 1; i < bars.Length; i++)
        {
            ct.ThrowIfCancellationRequested();
            var bar = bars[i];
            var previous = bars[i - 1];
            fast += (bar.Close - fast) * 2 / 13;
            slow += (bar.Close - slow) * 2 / 37;
            var range = Math.Max(bar.Width, Math.Max(Math.Abs(bar.High - previous.Close), Math.Abs(bar.Low - previous.Close)));
            atr += (range - atr) / 14;

            if (i < WarmupBars || atr <= 0)
                continue;
            if (previous.Width > bars[(i - Lookback)..(i - 1)].Min(candidate => candidate.Width))
                continue;

            PositionSide? side = fast > slow && bar.Close > previous.High + BreakoutBuffer * atr ? PositionSide.Long
                : fast < slow && bar.Close < previous.Low - BreakoutBuffer * atr ? PositionSide.Short : null;
            if (side is { } direction)
                yield return new(bar.End, direction, stopAtrMultiple * atr);
        }

    }

    public sealed record Entry(DateTime End, PositionSide Side, decimal StopDistance);

    private sealed record Bar(DateTime End, decimal High, decimal Low, decimal Close)
    {
        public decimal Width => High - Low;
    }
}
