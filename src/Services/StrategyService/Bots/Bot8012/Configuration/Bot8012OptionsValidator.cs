using TradingSystem.Domain.MarketData;
using Microsoft.Extensions.Options;

namespace StrategyService.Bots.Bot8012.Configuration;

public sealed class Bot8012OptionsValidator : IValidateOptions <Bot8012Options>
{ 
    public ValidateOptionsResult Validate(string? name, Bot8012Options x)
    {
        var e = new List <string>();
        
        if (!string.Equals(x.BotName, "BOT8012", StringComparison.OrdinalIgnoreCase))
            e.Add("BotName must be BOT8012.");
        
        if (!BotMarketRestrictions.Allows("BOT8012", x.Symbol))
            e.Add("Symbol must be BTCUSDC.");
        
        if(x.Quantity <= 0)
            e.Add("Quantity must be positive.");
        
        if(x.Leverage is < 1 or > 125)
            e.Add("Leverage must be between 1 and 125.");
        
        if(x.ProfitDistance <= 0)
            e.Add("ProfitDistance must be positive.");
        
        if(x.PriceDistance <= 0)
            e.Add("PriceDistance must be positive.");
        
        if(x.OrderSideLimit <= 0)
            e.Add("OrderSideLimit must be positive.");
        
        if(x.CooldownSeconds <0)
            e.Add("CooldownSeconds cannot be negative.");

        if (x.CompressionStopAtrMultiple <= 0m)
            e.Add("CompressionStopAtrMultiple must be positive.");

        if (x.CompressionProductionRiskUsdc <= 0m)
            e.Add("CompressionProductionRiskUsdc must be positive.");

        if (x.CompressionMaximumBreakoutAtr < 0m || x.CompressionMaximumSpreadBasisPoints < 0m)
            e.Add("Compression breakout and spread limits cannot be negative.");
        
        return e.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(e);
    } 
}
