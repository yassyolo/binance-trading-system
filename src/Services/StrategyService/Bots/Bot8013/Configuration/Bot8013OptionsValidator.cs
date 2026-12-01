using TradingSystem.Domain.MarketData;
using Microsoft.Extensions.Options;

namespace StrategyService.Bots.Bot8013.Configuration;

public sealed class Bot8013OptionsValidator : IValidateOptions<Bot8013Options>
{
    public ValidateOptionsResult Validate(string? name, Bot8013Options options)
    {
        var e = new List<string>();
        
        if (!string.Equals(options.BotName, "BOT8013", StringComparison.OrdinalIgnoreCase))
            e.Add("BotName must be BOT8013.");
        
        if (!BotMarketRestrictions.Allows("BOT8013", options.Symbol))
            e.Add("Symbol must be BTCUSDC.");
        
        if(options.Quantity <= 0)
            e.Add("Quantity must be positive.");
        
        if(options.Leverage is < 1 or > 125)
            e.Add("Leverage must be between 1 and 125.");
        
        if(options.PriceDistance <= 0)
            e.Add("PriceDistance must be positive.");
        
        if(options.ProfitDistance <= 0)
            e.Add("ProfitDistance must be positive.");
        
        if(options.OrderSideLimit <= 0)
            e.Add("OrderSideLimit must be positive.");
        
        if(options.CooldownSeconds < 0)
            e.Add("CooldownSeconds cannot be negative.");

        if (options.NarrowRangeProductionRiskUsdc <= 0m)
            e.Add("NarrowRangeProductionRiskUsdc must be positive.");

        if (options.NarrowRangeProductionFrameHours is not (1 or 2 or 4))
            e.Add("NarrowRangeProductionFrameHours must be 1, 2 or 4.");

        if (options.NarrowRangeProductionStopAtrMultiple <= 0m)
            e.Add("NarrowRangeProductionStopAtrMultiple must be positive.");
        
        return e.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(e);
    }
}
