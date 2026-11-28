using Dapper;
using TradingSystem.Dashboard.Application.Contracts;
using TradingSystem.Persistence.PostgreSql.Connections;

namespace TradingSystem.Persistence.PostgreSql.Dashboard;

public sealed class PostgresDashboardAlerts(ITradingDbConnectionFactory factory) : IAlertCommandStore
{
    public async Task AcknowledgeAsync(long id, string user, CancellationToken ct)
    {
        await using var command = await factory.OpenAsync(ct);

        await command.ExecuteAsync(new CommandDefinition(
            "update trading_dashboard.alerts " +
            "set acknowledged = true, " +
            "acknowledged_at_utc = now(), " +
            "acknowledged_by = @user " +
            "where alert_id = @id",
            new { id, user },
            cancellationToken: ct));
    }
}
