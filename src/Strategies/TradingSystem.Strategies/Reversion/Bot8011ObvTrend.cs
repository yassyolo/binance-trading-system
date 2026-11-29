using TradingSystem.Domain.Enums;
using TradingSystem.Domain.MarketData;

namespace TradingSystem.Strategies.Reversion;

public static class Bot8011ObvTrend
{
    public const string Source = "bot8011-obv-trend";
    public const string Version = "obv-trend-v1";
    public const decimal RewardMultiple = 1.5m;

    public static (PositionSide Side, decimal Distance)? FindEntry(ReadOnlySpan<MarketCandle> bars)
    {
        if (bars.Length <= 60)
            return null;
        bars = bars[^Math.Min(500, bars.Length)..];

        var fast = (double)bars[0].Close;
        var slow = fast;
        var atr = (double)(bars[0].High - bars[0].Low);
        double obv = 0, smoothedObv = 0, previousSpread = 0, spread = 0;
        for (var i = 1; i < bars.Length; i++)
        {
            var close = (double)bars[i].Close;
            var previous = (double)bars[i - 1].Close;
            var high = (double)bars[i].High;
            var low = (double)bars[i].Low;
            obv += Math.Sign(close - previous) * (double)bars[i].Volume;
            smoothedObv += (obv - smoothedObv) * 2 / 19;
            previousSpread = spread;
            spread = obv - smoothedObv;
            fast += (close - fast) * 2 / 19;
            slow += (close - slow) * 2 / 55;
            atr += (Math.Max(high - low, Math.Max(Math.Abs(high - previous), Math.Abs(low - previous))) - atr) / 14;
        }

        if (atr <= 0)
            return null;
        if (spread > 0 && previousSpread <= 0 && fast > slow)
            return (PositionSide.Long, (decimal)(2.5 * atr));
        if (spread < 0 && previousSpread >= 0 && fast < slow)
            return (PositionSide.Short, (decimal)(2.5 * atr));
        return null;
    }
}
