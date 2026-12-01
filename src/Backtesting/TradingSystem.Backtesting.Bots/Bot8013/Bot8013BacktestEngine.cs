using TradingSystem.Backtesting.Bots.Common;
using TradingSystem.Backtesting.Bots.Models;
using TradingSystem.Domain.MarketData;

namespace TradingSystem.Backtesting.Bots.Bot8013;

public sealed class Bot8013BacktestEngine(TpOnlyGridBacktestEngine tpOnlyGridEngine)
{
    public BotBacktestResult<Bot8013BacktestOptions> Run(IReadOnlyList<MarketCandle> candles, IReadOnlyList<HistoricalBotSignal> signals, Bot8013BacktestOptions options, CancellationToken ct = default)
    {
        BitcoinBacktestMarket.Validate(candles, options.Symbol);
        if (string.Equals(options.EntryMode, Bot8013BacktestOptions.NarrowRangeMode, StringComparison.OrdinalIgnoreCase))
            return SinglePositionTrailingBacktest.Run(candles, options,
                (history, token) => Bot8013NarrowRange.FindEntries(history, options, token), ct,
                initialRiskBudget: options.NarrowRangeInitialRiskUsdc,
                minimumNotional: options.NarrowRangeMinimumNotional);
        if (!string.Equals(options.EntryMode, Bot8013BacktestOptions.GridMode, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Unsupported BOT8013 entry mode.", nameof(options));

        return tpOnlyGridEngine.Run(candles, signals, options, ct);
    }
}
