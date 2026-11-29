using Dapper;
using TradingSystem.Dashboard.Application.Contracts;
using TradingSystem.Persistence.PostgreSql.Connections;
using System.Text.Json;
using TradingSystem.Dashboard.Application.Models;
using TradingSystem.Dashboard.Application.Models.Backtesting;
using TradingSystem.Dashboard.Application.Models.Jobs;

namespace TradingSystem.Persistence.PostgreSql.Dashboard;

public sealed class PostgresDashboardJobs(ITradingDbConnectionFactory factory) : IDashboardJobStore
{
    public async Task<JobAcceptedDto> EnqueueBacktestAsync(BacktestRequest request, string user, CancellationToken ct)
    {
        DashboardValidation.Validate(request);

        await using var command = await factory.OpenAsync(ct);

        var id = Guid.NewGuid();

        return await command.QuerySingleAsync<JobAcceptedDto>(
            new CommandDefinition(
                "insert into trading_dashboard.jobs" +
                    "(job_id," +
                    " type, " +
                    "status," +
                    " requested_by," +
                    " request)" +
                    " values(@id, 'Backtest', 'Pending', @user, cast(@json as jsonb))" +
                    " returning " +
                    "job_id JobId," +
                    " type Type, " +
                    "status Status, " +
                    "created_at_utc CreatedAtUtc",
                new { id, user, json = JsonSerializer.Serialize(request) },
                cancellationToken: ct));
    }
}
