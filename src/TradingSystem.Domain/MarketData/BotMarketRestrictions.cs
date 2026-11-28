namespace TradingSystem.Domain.MarketData;

public static class BotMarketRestrictions
{
    public const string BitcoinUsdc = "BTCUSDC";

    public static string? RequiredSymbol(string? botName)
        => botName?.Trim().ToUpperInvariant() is "BOT8012" or "BOT8013" ? BitcoinUsdc : null;

    public static bool Allows(string? botName, string? symbol)
        => RequiredSymbol(botName) is not { } required
            || string.Equals(symbol, required, StringComparison.OrdinalIgnoreCase);

    public static bool AllowsBacktestIdentity(string botName, IReadOnlyDictionary<string, string> parameters)
        => RequiredSymbol(botName) is not { } required
            || parameters.All(parameter =>
                (!string.Equals(parameter.Key, "Symbol", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(parameter.Value, required, StringComparison.OrdinalIgnoreCase))
                && (!string.Equals(parameter.Key, "BotName", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(parameter.Value, botName.Trim(), StringComparison.OrdinalIgnoreCase)));
}
