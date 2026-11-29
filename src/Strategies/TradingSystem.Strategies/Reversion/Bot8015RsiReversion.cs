using TradingSystem.Domain.Enums;
using TradingSystem.Domain.MarketData;

namespace TradingSystem.Strategies.Reversion;

public static class Bot8015RsiReversion
{
    public const string Version = "rsi-reversion-v1";
    public const string Source = "bot8015-rsi-reversion";
    public const decimal MaximumQuantity = 0.002m;
    public const decimal RiskBudget = 5m;
    public const decimal CostRate = 0.0016m;
    public const decimal RewardMultiple = 1.5m;
    public static readonly TimeSpan MaximumHold = TimeSpan.FromDays(4);
    public const int HistoryLength = 500;
    public const int Warmup = 36;

    public static Entry? FindEntry(ReadOnlySpan<MarketCandle> bars)
    {
        if (bars.Length <= Warmup)
            return null;

        bars = bars[^Math.Min(HistoryLength, bars.Length)..];
        double gain = 0, loss = 0, atr = (double)(bars[0].High - bars[0].Low);
        var ema = new double[bars.Length];
        ema[0] = (double)bars[0].Close;
        double previousRsi = double.NaN, rsi = double.NaN;

        for (var i = 1; i < bars.Length; i++)
        {
            var previous = (double)bars[i - 1].Close;
            var price = (double)bars[i].Close;
            var change = price - previous;
            var up = Math.Max(change, 0);
            var down = Math.Max(-change, 0);
            gain = i == 1 ? up : gain + (up - gain) / 12;
            loss = i == 1 ? down : loss + (down - loss) / 12;
            previousRsi = rsi;
            rsi = gain + loss > 0 ? 100 * gain / (gain + loss) : double.NaN;
            var high = (double)bars[i].High;
            var low = (double)bars[i].Low;
            var range = Math.Max(high - low, Math.Max(Math.Abs(high - previous), Math.Abs(low - previous)));
            atr += (range - atr) / 14;
            ema[i] = ema[i - 1] + (price - ema[i - 1]) * 2 / 37;
        }

        if (atr <= 0 || Math.Abs(ema[^1] - ema[^13]) >= 2 * atr)
            return null;

        if (previousRsi < 32 && rsi >= 32)
            return new(PositionSide.Long, (decimal)(3.5 * atr));
        if (previousRsi > 68 && rsi <= 68)
            return new(PositionSide.Short, (decimal)(3.5 * atr));
        return null;
    }

    public sealed record Entry(PositionSide Side, decimal StopDistance);
}
