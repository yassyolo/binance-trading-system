using Dapper;
using Microsoft.Extensions.Logging;
using TradingSystem.Persistence.PostgreSql.Connections;
using TradingSystem.PortfolioManagement.Models;
using TradingSystem.PortfolioManagement.Performance;

namespace TradingSystem.Persistence.PostgreSql.Portfolio;

public sealed class PostgresPortfolioPerformanceSource(
    ITradingDbConnectionFactory connectionFactory,
    ILogger<PostgresPortfolioPerformanceSource> logger)
    : IPortfolioPerformanceSource
{
    public async Task<PortfolioPerformanceSnapshot> GetAsync(string environment, DateTime asOfUtc, CancellationToken ct)
    {
        const string sql = SettledPortfolioPnl.ClosedToday + """
            select realized_pnl
              from closed_today
             order by closed_at_utc, position_id;
            """;

        var dayStartUtc = asOfUtc.Date;

        await using var connection =  await connectionFactory.OpenAsync(ct);

        var closedPnls = (await connection.QueryAsync<decimal?>(
            new CommandDefinition(
                sql,
                new { DayStartUtc = dayStartUtc, AsOfUtc = asOfUtc, Environment = environment },
                commandTimeout: connectionFactory.CommandTimeoutSeconds,
                cancellationToken: ct)))
                .AsList();

        if (closedPnls.Any(pnl => pnl is null))
            throw new InvalidOperationException("One or more closed positions have incomplete realized PnL.");

        var realizedToday = closedPnls.Sum(pnl => pnl.GetValueOrDefault());
        var consecutiveLosses = closedPnls.AsEnumerable().Reverse().TakeWhile(pnl => pnl < 0).Count();
        logger.LogDebug("Portfolio performance loaded. RealizedToday = {RealizedToday}, ConsecutiveLosses = {ConsecutiveLosses}", realizedToday, consecutiveLosses);

        return new PortfolioPerformanceSnapshot(realizedToday, consecutiveLosses);
    }
}