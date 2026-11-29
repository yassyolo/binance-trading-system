using TradingSystem.Backtesting.Bots.Models.Enums;
using TradingSystem.Domain.Enums;
using TradingSystem.Domain.MarketData;
using Entry = TradingSystem.Backtesting.Bots.Common.SinglePositionTrailingBacktest.Entry;

namespace TradingSystem.Backtesting.Bots.Common;

internal static class FourHourBacktestEntries
{
    internal delegate (PositionSide Side, decimal Distance)? FindEntry(ReadOnlySpan<MarketCandle> history);

    internal static Dictionary<DateTime, Entry> FindEntries(MarketCandle[] candles, CancellationToken ct,
        FindEntry find, string source, string reason)
    {
        var history = new List<MarketCandle>();
        var entries = new Dictionary<DateTime, Entry>();
        for (var i = 0; i + 240 < candles.Length; i++)
        {
            ct.ThrowIfCancellationRequested();
            var first = candles[i];
            if (first.OpenTimeUtc.TimeOfDay.Ticks % TimeSpan.FromHours(4).Ticks != 0)
                continue;

            var span = candles.AsSpan(i, 240);
            var high = first.High;
            var low = first.Low;
            var volume = 0m;
            foreach (var candle in span)
            {
                high = Math.Max(high, candle.High);
                low = Math.Min(low, candle.Low);
                volume += candle.Volume;
            }

            var next = candles[i + 240].OpenTimeUtc;
            history.Add(new(first.Symbol, "4h", first.OpenTimeUtc, next.AddMilliseconds(-1),
                first.Open, high, low, span[^1].Close, volume));
            var entry = find(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(history));
            if (entry is { } signal)
                entries.Add(next, new(new(next.AddMilliseconds(-1),
                    signal.Side == PositionSide.Long ? TradeSide.Long : TradeSide.Short, source),
                    signal.Distance, reason));
            i += 239;
        }
        return entries;
    }
}
