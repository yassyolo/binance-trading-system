using TradingSystem.Domain.MarketData;
using StrategyService.Bots.Common.TpOnlyGrid;
using TradingSystem.Binance.Startup;

namespace StrategyService.Bots.Bot8013.Configuration;

public sealed class Bot8013Options : IBinanceTradingConfiguration, ITpOnlyGridBotOptions
 {
    public const string SectionName = "Bots:Bot8013";
    
    public string BotName { get; set; } = "BOT8013";
    
    public string StrategyVersion { get; set; } = "1.0.0";
    
    public string Symbol { get; set; } = BotMarketRestrictions.BitcoinUsdc;
    
    public decimal Quantity { get; set; } = .002m;
    
    public int Leverage { get; set; } = 50;
    
    public decimal PriceDistance { get; set; } = 400m;
    
    public decimal ProfitDistance { get; set; } = 200m;
    
    public int OrderSideLimit { get; set; } = 2;
    
    public int CooldownSeconds { get; set; } = 180;
    
    public bool EnableLong { get; set; } = true;
    
    public bool EnableShort { get; set; } = true;
    
    public bool EnableNarrowRangeDemo { get; set; }

    public bool EnableNarrowRangeProduction { get; set; }

    public decimal NarrowRangeProductionRiskUsdc { get; set; } = 0.50m;

    public int NarrowRangeProductionFrameHours { get; set; } = 1;

    public decimal NarrowRangeProductionStopAtrMultiple { get; set; } = 1.5m;

    public bool EnableHealing { get; set; } = true;
}
