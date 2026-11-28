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
    public async Task<PortfolioPerformanceSnapshot> GetAsync(decimal currentUnrealizedPnl, decimal startingEquity, DateTime asOfUtc, CancellationToken ct)
    {
        const string sql = """
            select 
                realized_pnl
            from trading_history.positions
            where status = 'Closed'
              and realized_pnl is not null
              and closed_at_utc >= @DayStartUtc
              and closed_at_utc <= @AsOfUtc
            order by closed_at_utc, position_id;
            """;

        var dayStartUtc = asOfUtc.Date;

        await using var connection =  await connectionFactory.OpenAsync(ct);

        var closedPnls = (await connection.QueryAsync<decimal>(
            new CommandDefinition(
                sql,
                new { DayStartUtc = dayStartUtc, AsOfUtc = asOfUtc },
                commandTimeout: connectionFactory.CommandTimeoutSeconds,
                cancellationToken: ct)))
                .AsList();

        var realizedToday = closedPnls.Sum();
        var runningEquity = startingEquity;
        var peakEquity = startingEquity;
        var consecutiveLosses = 0;

        foreach (var pnl in closedPnls)
        {
            runningEquity += pnl;

            peakEquity = Math.Max(peakEquity, runningEquity);

            consecutiveLosses = pnl < 0 ? consecutiveLosses + 1 : 0;
        }

        var currentEquity = startingEquity + realizedToday + currentUnrealizedPnl;
        peakEquity = Math.Max(peakEquity, currentEquity);

        logger.LogDebug("Portfolio performance loaded. RealizedToday = {RealizedToday}, ConsecutiveLosses = {ConsecutiveLosses}", realizedToday, consecutiveLosses);

        return new PortfolioPerformanceSnapshot(realizedToday, peakEquity, consecutiveLosses, asOfUtc);
    }
}