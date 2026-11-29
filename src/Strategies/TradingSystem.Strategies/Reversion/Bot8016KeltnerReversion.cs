using TradingSystem.Domain.MarketData;

namespace TradingSystem.Strategies.Reversion;

public static class Bot8016KeltnerReversion
{
    public const string Version = "keltner-reversion-v1";
    public const string Source = "bot8016-keltner-reversion";
    public const decimal RewardMultiple = 2m;

    public static decimal? FindShortStopDistance(ReadOnlySpan<MarketCandle> bars)
    {
        const int length = 10;
        if (bars.Length <= 60)
            return null;
        bars = bars[^Math.Min(500, bars.Length)..];

        var fast = new double[bars.Length];
        var slow = new double[bars.Length];
        var atr = new double[bars.Length];
        fast[0] = slow[0] = (double)bars[0].Close;
        atr[0] = (double)(bars[0].High - bars[0].Low);
        for (var i = 1; i < bars.Length; i++)
        {
            var close = (double)bars[i].Close;
            var previous = (double)bars[i - 1].Close;
            var high = (double)bars[i].High;
            var low = (double)bars[i].Low;
            fast[i] = fast[i - 1] + (close - fast[i - 1]) * 2 / (length + 1);
            slow[i] = slow[i - 1] + (close - slow[i - 1]) * 2 / (3 * length + 1);
            var range = Math.Max(high - low, Math.Max(Math.Abs(high - previous), Math.Abs(low - previous)));
            atr[i] = atr[i - 1] + (range - atr[i - 1]) / 14;
        }

        return atr[^1] > 0 && atr[^2] > 0 && atr[^3] > 0
            && Math.Abs(slow[^1] - slow[^(length + 1)]) < 1.5 * atr[^1]
            && (double)bars[^2].Close - fast[^3] < 1.5 * atr[^3]
            && (double)bars[^1].Close - fast[^2] >= 1.5 * atr[^2]
                ? (decimal)(3.5 * atr[^1])
                : null;
    }
}
