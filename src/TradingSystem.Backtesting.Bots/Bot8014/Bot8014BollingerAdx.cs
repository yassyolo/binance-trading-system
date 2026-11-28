
using TradingSystem.Backtesting.Bots.Common;
using TradingSystem.Backtesting.Bots.Models.Enums;
using TradingSystem.Domain.MarketData;
using Entry = TradingSystem.Backtesting.Bots.Common.SinglePositionTrailingBacktest.Entry;

namespace TradingSystem.Backtesting.Bots.Bot8014;

internal static class Bot8014BollingerAdx
{
    private const int BandPeriod = 20;
    private const int TrendPeriod = 48;
    private const int WarmupBars = 72;
    private const int DirectionPeriod = 14;
    private const decimal MinimumAdx = 27m;
    private const decimal StopAtrMultiple = 4m;

    public static Dictionary<DateTime, Entry> FindEntries(MarketCandle[] candles, CancellationToken ct)
    {
        var bars = candles.GroupBy(candle => candle.OpenTimeUtc.Date.AddHours(candle.OpenTimeUtc.Hour / 2 * 2))
            .Where(group => group.Count() == 120)
            .Select(group => new Bar(group.Key.AddHours(2), group.Max(candle => candle.High),
                group.Min(candle => candle.Low), group.Last().Close))
            .ToArray();
        if (bars.Length <= WarmupBars)
            throw new ArgumentException("Bollinger ADX requires at least 73 complete 2h bars.", nameof(candles));

        var entries = new Dictionary<DateTime, Entry>();
        var atr = bars[0].High - bars[0].Low;
        var rising = 0m;
        var falling = 0m;
        var adx = 0m;
        (decimal Lower, decimal Upper)? previousBands = null;

        for (var i = 1; i < bars.Length; i++)
        {
            ct.ThrowIfCancellationRequested();
            var bar = bars[i];
            var previous = bars[i - 1];
            var rise = bar.High - previous.High;
            var fall = previous.Low - bar.Low;
            rising = Smooth(rising, rise > 0 && rise > fall ? rise : 0);
            falling = Smooth(falling, fall > 0 && fall > rise ? fall : 0);
            var range = Math.Max(bar.High - bar.Low,
                Math.Max(Math.Abs(bar.High - previous.Close), Math.Abs(bar.Low - previous.Close)));
            atr = Smooth(atr, range);
            var directionalSum = rising + falling;
            var dx = directionalSum > 0 ? 100m * Math.Abs(rising - falling) / directionalSum : 0;
            adx = Smooth(adx, dx);

            if (i < BandPeriod)
                continue;

            var closes = bars[(i - BandPeriod)..i];
            var center = closes.Average(candidate => candidate.Close);
            var variance = closes.Average(candidate => (candidate.Close - center) * (candidate.Close - center));
            var width = 2m * (decimal)Math.Sqrt((double)variance);
            var bands = (Lower: center - width, Upper: center + width);

            if (i >= WarmupBars && adx >= MinimumAdx && atr > 0
                && previousBands is { } prior && bar.End < candles[^1].CloseTimeUtc)
            {
                var trend = bar.Close - bars[(i - TrendPeriod)..i].Average(candidate => candidate.Close);
                TradeSide? side = previous.Close <= prior.Upper && bar.Close > bands.Upper && trend > 0 && rising > falling
                    ? TradeSide.Long
                    : previous.Close >= prior.Lower && bar.Close < bands.Lower && trend < 0 && falling > rising
                        ? TradeSide.Short
                        : null;
                if (side is { } direction)
                    entries.Add(bar.End, new(new(bar.End.AddMilliseconds(-1), direction, "internal-bollinger-adx"),
                        StopAtrMultiple * atr, "BOLLINGER_ADX_BREAKOUT"));
            }
            previousBands = bands;
        }

        return entries;
    }

    private static decimal Smooth(decimal current, decimal value)
        => current + (value - current) / DirectionPeriod;

    private sealed record Bar(DateTime End, decimal High, decimal Low, decimal Close);
}

