using TradingSystem.PortfolioManagement.Models;

namespace TradingSystem.PortfolioManagement.Performance;

public interface IPortfolioPerformanceSource
{
    Task<PortfolioPerformanceSnapshot> GetAsync(string environment, DateTime asOfUtc, CancellationToken ct);
}