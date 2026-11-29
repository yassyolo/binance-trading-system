using TradingSystem.Backtesting.Bots.Common;
using TradingSystem.Backtesting.Bots.Models;
using TradingSystem.Domain.MarketData;
using TradingSystem.Strategies.Reversion;

namespace TradingSystem.Backtesting.Bots.Bot8011;

public static class Bot8011ObvBacktest
{
    public static BotBacktestResult<FourHourBracketBacktestOptions> Run(
        IReadOnlyList<MarketCandle> candles, FourHourBracketBacktestOptions options, CancellationToken ct,
        IReadOnlyDictionary<DateTime, decimal>? fundingRates = null)
    {
        BitcoinBacktestMarket.Validate(candles, options.Symbol);
        return SinglePositionTrailingBacktest.Run(candles, options with
            {
                BotName = "BOT8011",
                Quantity = Math.Min(options.Quantity, Bot8015RsiReversion.MaximumQuantity)
            },
            (bars, token) => FourHourBacktestEntries.FindEntries(bars, token, Bot8011ObvTrend.FindEntry,
                Bot8011ObvTrend.Source, "OBV_TREND"),
            ct, Bot8015RsiReversion.RiskBudget, options.MinimumNotional, Bot8011ObvTrend.RewardMultiple,
            TimeSpan.FromDays(4), Bot8015RsiReversion.CostRate, fundingRates);
    }
}
