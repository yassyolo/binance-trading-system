using Dapper;
using TradingSystem.Persistence.PostgreSql.Connections;
using TradingSystem.PortfolioManagement.Provider;
using TradingSystem.PortfolioManagement.Models;

namespace TradingSystem.Persistence.PostgreSql.Portfolio;

public sealed class PostgresPortfolioEquityPeakStore(ITradingDbConnectionFactory connections) : IPortfolioEquityPeakStore
{
    public async Task<PortfolioDailyEquity> ObserveAsync(string scope, DateTime dayUtc, decimal equity, CancellationToken ct)
    {
        const string sql = """
            insert into trading.portfolio_equity_peaks as p (account_scope, day_utc, starting_equity, peak_equity)
            values (@Scope, (@Day at time zone 'UTC')::date, @Equity, @Equity)
            on conflict (account_scope, day_utc) do update
            set peak_equity = greatest(p.peak_equity, excluded.peak_equity)
            returning starting_equity as StartingEquity, peak_equity as PeakEquity;
            """;

        await using var connection = await connections.OpenAsync(ct);
        return await connection.QuerySingleAsync<PortfolioDailyEquity>(new CommandDefinition(
            sql, new { Scope = scope, Day = dayUtc.Date, Equity = equity },
            commandTimeout: connections.CommandTimeoutSeconds, cancellationToken: ct));
    }
}
