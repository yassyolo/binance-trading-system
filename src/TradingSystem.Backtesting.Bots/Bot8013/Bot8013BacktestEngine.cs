using TradingSystem.Backtesting.Bots.Common;
using TradingSystem.Backtesting.Bots.Models;
using TradingSystem.Domain.MarketData;

namespace TradingSystem.Backtesting.Bots.Bot8013;

public sealed class Bot8013BacktestEngine(TpOnlyGridBacktestEngine tpOnlyGridEngine)
{
    public BotBacktestResult<Bot8013BacktestOptions> Run(IReadOnlyList<MarketCandle> candles, IReadOnlyList<HistoricalBotSignal> signals, Bot8013BacktestOptions options) 
    {
        BitcoinBacktestMarket.Validate(candles, options.Symbol);
        return tpOnlyGridEngine.Run(candles, signals, options);
    }
}