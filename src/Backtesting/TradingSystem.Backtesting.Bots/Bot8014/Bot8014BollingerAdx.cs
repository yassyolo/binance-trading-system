using TradingSystem.Backtesting.Bots.Common;
using TradingSystem.Backtesting.Bots.Models.Enums;
using TradingSystem.Domain.Enums;
using TradingSystem.Domain.MarketData;
using TradingSystem.Strategies.BollingerAdx;
using Entry = TradingSystem.Backtesting.Bots.Common.SinglePositionTrailingBacktest.Entry;

namespace TradingSystem.Backtesting.Bots.Bot8014;

internal static class Bot8014BollingerAdx
{
    public static Dictionary<DateTime, Entry> FindEntries(MarketCandle[] candles, CancellationToken ct)
    {
        var start = candles[0].OpenTimeUtc;
        var first = start.Date.AddHours(start.Hour / 2 * 2);
        if (first < start)
            first = first.AddHours(2);
        if (candles[^1].OpenTimeUtc.AddMinutes(1) - first < TimeSpan.FromHours(2 * (BollingerAdxBreakout.WarmupBars + 1)))
            throw new ArgumentException("Bollinger ADX requires at least 73 complete 2h bars.", nameof(candles));

        return BollingerAdxBreakout.Find(candles, ct)
            .Where(entry => entry.End < candles[^1].CloseTimeUtc)
            .ToDictionary(entry => entry.End, entry => new Entry(
                new(entry.End.AddMilliseconds(-1), entry.Side == PositionSide.Long ? TradeSide.Long : TradeSide.Short,
                    BollingerAdxBreakout.Source),
                entry.StopDistance, "BOLLINGER_ADX_BREAKOUT"));
    }
}
