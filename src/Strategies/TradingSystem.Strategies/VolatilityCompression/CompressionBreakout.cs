using TradingSystem.Domain.Enums;

namespace TradingSystem.Strategies.VolatilityCompression;

public static class CompressionBreakout
{
    public const string Source = "internal-volatility-compression";
    public const string Version = "compression-v1";
    public const int WarmupHours = 60;
    public static readonly TimeSpan Cooldown = TimeSpan.FromHours(2);
    public static readonly TimeSpan MaximumHold = TimeSpan.FromDays(7);
    private const int BreakoutHours = 12;
    public const decimal DefaultStopAtrMultiple = 4m;

    public static IEnumerable<Entry> Find(IReadOnlyList<Hour> hours, CancellationToken ct, decimal stopAtrMultiple = DefaultStopAtrMultiple)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(stopAtrMultiple);
        if (hours.Count <= WarmupHours)
            yield break;

        var fast = hours[0].Close;
        var slow = fast;
        var atr = hours[0].High - hours[0].Low;
        var normalizedAtr = new decimal[hours.Count];
        normalizedAtr[0] = atr / fast;

        for (var i = 1; i < hours.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var hour = hours[i];
            var previous = hours[i - 1].Close;
            fast += 2 * (hour.Close - fast) / (BreakoutHours + 1);
            slow += 2 * (hour.Close - slow) / (3 * BreakoutHours + 1);
            var range = Math.Max(hour.High - hour.Low, Math.Max(Math.Abs(hour.High - previous), Math.Abs(hour.Low - previous)));
            atr += (range - atr) / 14;
            normalizedAtr[i] = atr / hour.Close;

            if (i < WarmupHours || atr <= 0)
                continue;
            var window = normalizedAtr[(i - WarmupHours)..(i - 1)];
            Array.Sort(window);
            if (normalizedAtr[i - 1] > 0.85m * window[window.Length / 2])
                continue;

            var prior = hours.Skip(i - BreakoutHours).Take(BreakoutHours).ToArray();
            var upper = prior.Max(h => h.High);
            var lower = prior.Min(h => h.Low);
            PositionSide? side = fast > slow && hour.Close > upper ? PositionSide.Long
                : fast < slow && hour.Close < lower ? PositionSide.Short
                : null;
            if (side is { } direction)
                yield return new(hour.End, direction, atr * stopAtrMultiple,
                    direction == PositionSide.Long ? upper : lower, atr);
        }

    }

    public sealed record Hour(DateTime End, decimal High, decimal Low, decimal Close);
    public sealed record Entry(DateTime End, PositionSide Side, decimal StopDistance, decimal BreakoutPrice, decimal Atr);
}
