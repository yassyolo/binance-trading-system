using TradingSystem.Backtesting.Bots.Common;
using TradingSystem.Backtesting.Bots.Models;
using TradingSystem.Backtesting.Bots.Models.Enums;
using TradingSystem.Domain.Enums;
using TradingSystem.Domain.MarketData;
using TradingSystem.Strategies.VolatilityCompression;
using static TradingSystem.Strategies.VolatilityCompression.CompressionBreakout;
using Entry = TradingSystem.Backtesting.Bots.Common.SinglePositionTrailingBacktest.Entry;

namespace TradingSystem.Backtesting.Bots.Bot8012;

internal static class Bot8012CompressionBacktest
{
    public static BotBacktestResult<Bot8012BacktestOptions> Run(
        IReadOnlyList<MarketCandle> source, Bot8012BacktestOptions options, CancellationToken ct)
        => SinglePositionTrailingBacktest.Run(source, options,
            (candles, token) => FindEntries(candles, options, token), ct,
            initialRiskBudget: options.CompressionInitialRiskUsdc,
            minimumNotional: options.CompressionMinimumNotional,
            fastTrailing: options.CompressionEnableFastTrailing);

    private static Dictionary<DateTime, Entry> FindEntries(MarketCandle[] candles, Bot8012BacktestOptions options, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(options.CompressionMaximumBreakoutAtr);
        var hours = candles.GroupBy(c => c.OpenTimeUtc.Date.AddHours(c.OpenTimeUtc.Hour))
            .Where(g => g.Count() == 60)
            .Select(g => new Hour(g.Key.AddHours(1), g.Max(c => c.High), g.Min(c => c.Low), g.Last().Close))
            .ToArray();
        if (hours.Length <= WarmupHours)
            throw new ArgumentException("Compression breakout requires at least 61 complete hours.", nameof(candles));

        return CompressionBreakout.Find(hours, ct, options.CompressionStopAtrMultiple)
            .Where(entry => entry.End < candles[^1].CloseTimeUtc)
            .ToDictionary(entry => entry.End, entry => new Entry(
                new(entry.End.AddMilliseconds(-1), entry.Side == PositionSide.Long ? TradeSide.Long : TradeSide.Short, Source),
                entry.StopDistance, "VOLATILITY_COMPRESSION_BREAKOUT", entry.BreakoutPrice,
                options.CompressionMaximumBreakoutAtr > 0m ? entry.Atr * options.CompressionMaximumBreakoutAtr : null));
    }

}
