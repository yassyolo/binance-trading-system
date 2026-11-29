namespace TradingSystem.Binance.Orders.Models;

public sealed record BinanceAccountRisk(
    string Currency,
    decimal Equity,
    decimal AvailableMargin,
    decimal UnrealizedPnl,
    decimal InitialMargin,
    decimal OpenOrderInitialMargin,
    IReadOnlyCollection<BinanceAccountPosition> Positions);

public sealed record BinanceAccountPosition(string Symbol, string Side, decimal Quantity);
