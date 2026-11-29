using TradingSystem.Strategies.Reversion;

namespace TradingSystem.Backtesting.Bots.Common;

public sealed record FourHourBracketBacktestOptions : ITpOnlyGridBacktestOptions
{
    public string BotName { get; init; } = "BOT8015";
    public string Symbol { get; init; } = "BTCUSDC";
    public decimal InitialBalance { get; init; } = 10_000m;
    public decimal Quantity { get; init; } = Bot8015RsiReversion.MaximumQuantity;
    public int Leverage { get; init; } = 50;
    public decimal PriceDistance => 0;
    public decimal ProfitDistance => 0;
    public int OrderSideLimit => 1;
    public int CooldownSeconds => 7200;
    public bool EnableLong { get; init; } = true;
    public bool EnableShort { get; init; } = true;
    public decimal EntryFeeRate { get; init; } = .0004m;
    public decimal ExitFeeRate { get; init; } = .0004m;
    public decimal SlippageBasisPoints { get; init; } = 1m;
    public decimal TickSize { get; init; } = .1m;
    public decimal MinimumNotional { get; init; } = 5m;
    public bool ForceCloseAtEnd => true;
}
