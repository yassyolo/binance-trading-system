using TradingSystem.Domain.MarketData;

namespace TradingSystem.Backtesting.Bots.Common;

internal static class BitcoinBacktestMarket
{
    public static void Validate(IReadOnlyList<MarketCandle> candles, string symbol)
    {
        if (!string.Equals(symbol, BotMarketRestrictions.BitcoinUsdc, StringComparison.OrdinalIgnoreCase)
            || candles.Any(candle => !string.Equals(candle.Symbol, BotMarketRestrictions.BitcoinUsdc, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("BOT8012 and BOT8013 support only BTCUSDC candles.");
    }
}
