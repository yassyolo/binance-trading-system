using TradingSystem.Backtesting.Bots.Common;
using TradingSystem.Backtesting.Bots.Models;
using TradingSystem.Domain.Enums;
using TradingSystem.Domain.MarketData;
using TradingSystem.Strategies.Reversion;

namespace TradingSystem.Backtesting.Bots.Bot8016;

public static class Bot8016KeltnerBacktest
{
    public static BotBacktestResult<FourHourBracketBacktestOptions> Run(
        IReadOnlyList<MarketCandle> candles, FourHourBracketBacktestOptions options, CancellationToken ct,
        IReadOnlyDictionary<DateTime, decimal>? fundingRates = null)
    {
        BitcoinBacktestMarket.Validate(candles, options.Symbol);
        return SinglePositionTrailingBacktest.Run(candles,
            options with
            {
                BotName = "BOT8016", EnableLong = false,
                Quantity = Math.Min(options.Quantity, Bot8015RsiReversion.MaximumQuantity)
            },
            (bars, token) => FourHourBacktestEntries.FindEntries(bars, token, FindShort,
                Bot8016KeltnerReversion.Source, "KELTNER_REVERSION"),
            ct, Bot8015RsiReversion.RiskBudget, options.MinimumNotional,
            Bot8016KeltnerReversion.RewardMultiple, TimeSpan.FromDays(4), Bot8015RsiReversion.CostRate, fundingRates);
    }

    private static (PositionSide Side, decimal Distance)? FindShort(ReadOnlySpan<MarketCandle> candles)
        => Bot8016KeltnerReversion.FindShortStopDistance(candles) is { } stop ? (PositionSide.Short, stop) : null;
}
