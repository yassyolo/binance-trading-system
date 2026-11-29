namespace TradingSystem.PortfolioManagement.Models;

public sealed record PortfolioPerformanceSnapshot(decimal RealizedPnlToday, int ConsecutiveLosses);
