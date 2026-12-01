using TradingSystem.Domain.MarketData;
using TradingSystem.Backtesting.Bots.Common;

namespace TradingSystem.Backtesting.Bots.Bot8013;

public sealed record Bot8013BacktestOptions : ITpOnlyGridBacktestOptions
{
    public const string GridMode = "Grid";
    public const string NarrowRangeMode = "NarrowRange";

    public string EntryMode { get; init; } = GridMode;

    public string BotName{ get; init; } = "BOT8013";
    
    public string Symbol{ get; init; } = BotMarketRestrictions.BitcoinUsdc;
    
    public decimal InitialBalance{ get; init; } = 10_000m;
    
    public decimal Quantity{ get; init; } = .002m;
    
    public int Leverage{ get; init; } = 50;
    
    public decimal PriceDistance{ get; init; } = 400m;
    
    public decimal ProfitDistance{ get; init; } = 200m;
    
    public int OrderSideLimit{ get; init; } = 2;
    
    public int CooldownSeconds{ get; init; } = 180;
    
    public bool EnableLong{ get; init; } = true;
    
    public bool EnableShort{ get; init; } = true;
    
    public decimal EntryFeeRate{ get; init; } = .0004m;
    
    public decimal ExitFeeRate{ get; init; } = .0004m;
    
    public decimal SlippageBasisPoints{ get; init; } = 1m;
    
    public decimal TickSize{ get; init; } = .1m;
    
    public bool ForceCloseAtEnd{ get; init; } = true;

    public int NarrowRangeFrameHours { get; init; } = 2;

    public decimal NarrowRangeStopAtrMultiple { get; init; } =
        TradingSystem.Strategies.NarrowRange.NarrowRangeBreakout.DefaultStopAtrMultiple;

    public decimal? NarrowRangeInitialRiskUsdc { get; init; }

    public decimal NarrowRangeMinimumNotional { get; init; }
}
