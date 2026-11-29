using TradingSystem.PortfolioManagement.Models;

namespace TradingSystem.PortfolioManagement.Provider;

public interface IPortfolioAccountSource
{
    string EnvironmentName { get; }
    string Scope { get; }
    Task<PortfolioAccountSnapshot> GetAccountAsync(CancellationToken ct);
    Task<IReadOnlyCollection<PortfolioProtectiveStop>> GetStopsAsync(string symbol, CancellationToken ct);
}

public interface IPortfolioEquityPeakStore
{
    Task<PortfolioDailyEquity> ObserveAsync(string scope, DateTime dayUtc, decimal equity, CancellationToken ct);
}
