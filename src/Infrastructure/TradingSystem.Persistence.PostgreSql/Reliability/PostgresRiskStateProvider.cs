using Dapper;
using TradingSystem.Persistence.PostgreSql.Connections;
using TradingSystem.Reconciliation.Contracts;
using TradingSystem.Persistence.PostgreSql.Portfolio;
using TradingSystem.Application.Risk.Models;
using TradingSystem.Application.Risk.Contracts;

namespace TradingSystem.Persistence.PostgreSql.Reliability;

public sealed class PostgresRiskStateProvider(
    ITradingDbConnectionFactory connections,
    IReconciliationFindingStore reconciliationFindings)
    : IRiskStateProvider
{
    public async Task<RiskStateSnapshot> GetAsync(string environment, DateTime atUtc, CancellationToken ct)
    {
        var normalizedAtUtc = atUtc.Kind == DateTimeKind.Utc ? atUtc : atUtc.ToUniversalTime();

        var row = await LoadLiveStateAsync(environment, normalizedAtUtc, ct);

        var hasCriticalFindings = await reconciliationFindings.HasUnresolvedCriticalAsync(ct);

        return new RiskStateSnapshot(
            row.DailyRealizedPnl,
            row.DailyPeakEquity,
            row.CurrentEquity,
            row.ConsecutiveLosses,
            hasCriticalFindings,
            row.HasIncompleteSettledPnl);
    }

    private async Task<RiskRow> LoadLiveStateAsync(string environment, DateTime atUtc, CancellationToken ct)
    {
        const string sql = SettledPortfolioPnl.ClosedToday + """
            ,
            ordered_outcomes as (
                select realized_pnl,
                sum(case when realized_pnl >= 0 then 1 else 0 end)
                       over(order by closed_at_utc desc, position_id desc
                            rows between unbounded preceding and current row) as wins_seen
                from closed_today
                where realized_pnl is not null
            ),
            equity as (
                select 
                    coalesce(max(s.final_balance), 0) as peak,
                    coalesce((array_agg(s.final_balance order by r.completed_at_utc desc, r.run_id desc))[1], 0) as current
                from trading.performance_snapshots s
                join trading.performance_runs r on r.run_id = s.run_id
                where r.run_type = 'Live'
                  and r.completed_at_utc >= @DayStartUtc
                  and r.completed_at_utc <= @AsOfUtc
            )
            select
                coalesce((select sum(realized_pnl) from closed_today), 0) DailyRealizedPnl,
                equity.peak DailyPeakEquity,
                equity.current CurrentEquity,
                coalesce((
                    select count(*)::int
                    from ordered_outcomes
                    where wins_seen = 0 and realized_pnl < 0
                ), 0) ConsecutiveLosses,
                exists(select 1 from closed_today where realized_pnl is null) HasIncompleteSettledPnl
            from equity;
            """;

        await using var connection = await connections.OpenAsync(ct);
       
        return await connection.QuerySingleAsync<RiskRow>(
            new CommandDefinition(
                sql,
                new { AsOfUtc = atUtc, DayStartUtc = atUtc.Date, Environment = environment },
                commandTimeout: connections.CommandTimeoutSeconds,
                cancellationToken: ct));
    }

    private sealed record RiskRow(
        decimal DailyRealizedPnl,
        decimal DailyPeakEquity,
        decimal CurrentEquity,
        int ConsecutiveLosses,
        bool HasIncompleteSettledPnl);
}
