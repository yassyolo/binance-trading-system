using TradingSystem.Backtesting.Bots.Models;
using TradingSystem.Backtesting.Bots.Models.Enums;
using TradingSystem.Domain.MarketData;

namespace TradingSystem.Backtesting.Bots.Bot8012;

internal static class Bot8012TrendFilter
{
    private const int Period = 14;

    public static IReadOnlyList<HistoricalBotSignal> Apply(
        IReadOnlyList<MarketCandle> candles,
        IReadOnlyList<HistoricalBotSignal> signals,
        decimal minimumAdx,
        CancellationToken ct)
    {
        var history = candles.Where(candle => candle.IsClosed).OrderBy(candle => candle.CloseTimeUtc).ToArray();
        var accepted = new List<HistoricalBotSignal>();
        var next = 1;
        var rangeSum = 0m;
        var risingSum = 0m;
        var fallingSum = 0m;
        var adx = 0m;
        var observations = 0;

        foreach (var signal in signals.OrderBy(signal => signal.TimeUtc))
        {
            ct.ThrowIfCancellationRequested();
            while (next < history.Length && history[next].CloseTimeUtc <= signal.TimeUtc)
            {
                var previous = history[next - 1];
                var current = history[next];
                var range = Math.Max(current.High - current.Low,
                    Math.Max(Math.Abs(current.High - previous.Close), Math.Abs(current.Low - previous.Close)));
                var rise = current.High - previous.High;
                var fall = previous.Low - current.Low;
                var rising = rise > 0 && rise > fall ? rise : 0;
                var falling = fall > 0 && fall > rise ? fall : 0;

                rangeSum = Smooth(rangeSum, range, next);
                risingSum = Smooth(risingSum, rising, next);
                fallingSum = Smooth(fallingSum, falling, next);

                if (next >= Period)
                {
                    var directionalSum = risingSum + fallingSum;
                    var dx = rangeSum > 0 && directionalSum > 0
                        ? 100 * Math.Abs(risingSum - fallingSum) / directionalSum
                        : 0;
                    observations++;
                    adx = observations <= Period
                        ? adx + (dx - adx) / observations
                        : adx + (dx - adx) / Period;
                }
                next++;
            }

            if (observations >= Period && adx >= minimumAdx
                && (signal.Side == TradeSide.Long ? risingSum > fallingSum : fallingSum > risingSum))
                accepted.Add(signal);
        }

        return accepted;
    }

    private static decimal Smooth(decimal sum, decimal value, int index)
        => index <= Period ? sum + value : sum - sum / Period + value;
}
