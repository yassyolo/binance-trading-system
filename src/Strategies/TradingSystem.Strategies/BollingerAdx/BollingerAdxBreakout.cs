using TradingSystem.Domain.Enums;
using TradingSystem.Domain.MarketData;

namespace TradingSystem.Strategies.BollingerAdx;

public static class BollingerAdxBreakout
{
    public const string Source = "internal-bollinger-adx";
    public const string Version = "bollinger-adx-v1";
    public const int WarmupBars = 72;
    private const int BandPeriod = 20;
    private const int TrendPeriod = 48;
    private const int DirectionPeriod = 14;
    private const decimal MinimumAdx = 27m;
    private const decimal StopAtrMultiple = 4m;

    public static IEnumerable<Entry> Find(IEnumerable<MarketCandle> candles, CancellationToken ct)
    {
        var bars = candles.GroupBy(candle => candle.OpenTimeUtc.Date.AddHours(candle.OpenTimeUtc.Hour / 2 * 2))
            .Where(group => group.Count() == (group.First().Interval == "1h" ? 2 : 120))
            .Select(group => new Bar(group.Key.AddHours(2), group.Max(candle => candle.High),
                group.Min(candle => candle.Low), group.Last().Close))
            .ToArray();
        if (bars.Length <= WarmupBars)
            yield break;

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
                && previousBands is { } prior)
            {
                var trend = bar.Close - bars[(i - TrendPeriod)..i].Average(candidate => candidate.Close);
                PositionSide? side = previous.Close <= prior.Upper && bar.Close > bands.Upper && trend > 0 && rising > falling
                    ? PositionSide.Long
                    : previous.Close >= prior.Lower && bar.Close < bands.Lower && trend < 0 && falling > rising
                        ? PositionSide.Short
                        : null;
                if (side is { } direction)
                    yield return new(bar.End, direction, StopAtrMultiple * atr);
            }
            previousBands = bands;
        }

    }

    public sealed record Entry(DateTime End, PositionSide Side, decimal StopDistance);

    private static decimal Smooth(decimal current, decimal value)
        => current + (value - current) / DirectionPeriod;

    private sealed record Bar(DateTime End, decimal High, decimal Low, decimal Close);
}
