using TradingSystem.Domain.Enums;

namespace TradingSystem.PortfolioManagement.Models;

public sealed record PortfolioAccountSnapshot(
    string Scope,
    DateTime ObservedAtUtc,
    decimal Equity,
    decimal AvailableMargin,
    decimal UnrealizedPnl,
    decimal InitialMargin,
    decimal OpenOrderInitialMargin,
    IReadOnlyCollection<PortfolioAccountPosition> Positions);

public sealed record PortfolioAccountPosition(string Symbol, PositionSide Side, decimal Quantity);

public sealed record PortfolioDailyEquity(decimal StartingEquity, decimal PeakEquity);

public sealed record PortfolioProtectiveStop(
    string OrderId, PositionSide Side, decimal Quantity, decimal TriggerPrice);
