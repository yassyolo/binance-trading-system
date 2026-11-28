using TradingSystem.Backtesting.Bots.Common;
using TradingSystem.Backtesting.Bots.Configuration;
using TradingSystem.Backtesting.Bots.Models;
using TradingSystem.Domain.MarketData;

namespace TradingSystem.Backtesting.Bots.Bot8014;

public sealed class Bot8014BacktestEngine(TpOnlyGridBacktestEngine tpOnlyGridEngine)
{
    public BotBacktestResult<Bot8014BacktestOptions> Run(IReadOnlyList<MarketCandle> candles, IReadOnlyList<HistoricalBotSignal> signals, Bot8014BacktestOptions options, CancellationToken ct = default)
    {
        if (string.Equals(options.EntryMode, Bot8014BacktestOptions.BollingerAdxMode, StringComparison.OrdinalIgnoreCase))
        {
            BitcoinBacktestMarket.Validate(candles, options.Symbol);
            return SinglePositionTrailingBacktest.Run(candles, options, Bot8014BollingerAdx.FindEntries, ct,
                initialRiskBudget: options.MaxInitialRiskUsdc == 0 ? null : options.MaxInitialRiskUsdc, minimumNotional: 100m);
        }

        if (!string.Equals(options.EntryMode, Bot8014BacktestOptions.GridMode, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Unsupported BOT8014 entry mode.", nameof(options));

        return tpOnlyGridEngine.Run(candles, signals, options, ct);
    }
}