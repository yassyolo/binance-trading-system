using TradingSystem.Backtesting.Bots.Common;
using TradingSystem.Backtesting.Bots.Models;
using TradingSystem.Domain.MarketData;

namespace TradingSystem.Backtesting.Bots.Bot8012;

public sealed class Bot8012BacktestEngine(TpOnlyGridBacktestEngine tpOnlyGridEngine)
{
    public BotBacktestResult<Bot8012BacktestOptions> Run(
        IReadOnlyList<MarketCandle> candles,
        IReadOnlyList<HistoricalBotSignal> signals,
        Bot8012BacktestOptions options,
        CancellationToken ct = default)
    {
        BitcoinBacktestMarket.Validate(candles, options.Symbol);

        if (string.Equals(options.EntryMode, Bot8012BacktestOptions.CompressionMode, StringComparison.OrdinalIgnoreCase))
            return Bot8012CompressionBacktest.Run(candles, options, ct);
        if (!string.Equals(options.EntryMode, Bot8012BacktestOptions.GridMode, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Unsupported BOT8012 entry mode.", nameof(options));

        if (options.MinimumAdx is < 0 or > 100)
            throw new ArgumentOutOfRangeException(nameof(options.MinimumAdx));

        var eligibleSignals = options.MinimumAdx == 0
            ? signals
            : Bot8012TrendFilter.Apply(candles, signals, options.MinimumAdx, ct);

        return tpOnlyGridEngine.Run(candles, eligibleSignals, options, ct, options.StopLossDistance);
    }
}
