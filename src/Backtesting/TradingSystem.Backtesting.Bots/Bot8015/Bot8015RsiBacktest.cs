using TradingSystem.Backtesting.Bots.Common;
using TradingSystem.Backtesting.Bots.Models;
using TradingSystem.Domain.Enums;
using TradingSystem.Domain.MarketData;
using TradingSystem.Strategies.Reversion;

namespace TradingSystem.Backtesting.Bots.Bot8015;

public static class Bot8015RsiBacktest
{
    public static BotBacktestResult<FourHourBracketBacktestOptions> Run(
        IReadOnlyList<MarketCandle> candles, FourHourBracketBacktestOptions options, CancellationToken ct,
        IReadOnlyDictionary<DateTime, decimal>? fundingRates = null)
    {
        BitcoinBacktestMarket.Validate(candles, options.Symbol);
        return SinglePositionTrailingBacktest.Run(candles,
            options with { Quantity = Math.Min(options.Quantity, Bot8015RsiReversion.MaximumQuantity) },
            (bars, token) => FourHourBacktestEntries.FindEntries(bars, token, FindRsi, Bot8015RsiReversion.Source, "RSI_REVERSION"), ct, Bot8015RsiReversion.RiskBudget, options.MinimumNotional,
            Bot8015RsiReversion.RewardMultiple, Bot8015RsiReversion.MaximumHold, Bot8015RsiReversion.CostRate, fundingRates);
    }

    private static (PositionSide Side, decimal Distance)? FindRsi(ReadOnlySpan<MarketCandle> history)
        => Bot8015RsiReversion.FindEntry(history) is { } entry ? (entry.Side, entry.StopDistance) : null;
}
