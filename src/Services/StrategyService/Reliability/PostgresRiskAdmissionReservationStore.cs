using System.Data.Common;
using Dapper;
using TradingSystem.Domain.Enums;
using TradingSystem.Persistence.PostgreSql.Connections;
using TradingSystem.PortfolioManagement.Provider;
using TradingSystem.RiskManagement.Contracts;
using TradingSystem.RiskManagement.Models;

namespace StrategyService.Reliability;

public sealed class PostgresRiskAdmissionReservationStore(
    ITradingDbConnectionFactory connections, IPortfolioAccountSource account) : IRiskAdmissionReservationStore
{
    public async Task<IAsyncDisposable?> AcquireAsync(bool wait, CancellationToken ct)
    {
        var connection = await connections.OpenAsync(ct);
        try
        {
            var transaction = await connection.BeginTransactionAsync(ct);
            try
            {
                var key = new { Scope = account.Scope };
                if (wait)
                    await connection.ExecuteAsync(Command(
                        "select pg_advisory_xact_lock(hashtextextended(@Scope, 0));", key, ct, transaction));
                else if (!await connection.QuerySingleAsync<bool>(Command(
                    "select pg_try_advisory_xact_lock(hashtextextended(@Scope, 0));", key, ct, transaction)))
                {
                    await transaction.DisposeAsync();
                    await connection.DisposeAsync();
                    return null;
                }

                return new Lease(connection, transaction);
            }
            catch
            {
                await transaction.DisposeAsync();
                throw;
            }
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    public async Task<IReadOnlyCollection<RiskAdmissionReservation>> GetActiveAsync(DateTime nowUtc, CancellationToken ct)
    {
        const string sql = """
            with expired as (
                delete from trading.risk_admission_reservations
                where account_scope = @Scope and expires_at_utc <= @Now
            )
            select signal_id as SignalId, bot_name as BotName, symbol, side,
                   quantity, notional, expires_at_utc as ExpiresAtUtc,
                   required_margin as RequiredMargin, stop_risk as StopRisk
            from trading.risk_admission_reservations
            where account_scope = @Scope and expires_at_utc > @Now;
            """;
        await using var connection = await connections.OpenAsync(ct);
        var rows = await connection.QueryAsync<ReservationRow>(
            Command(sql, new { Scope = account.Scope, Now = nowUtc }, ct));
        return rows.Select(row => new RiskAdmissionReservation(row.SignalId, row.BotName, row.Symbol,
            (PositionSide)row.Side, row.Quantity, row.Notional, row.ExpiresAtUtc, row.RequiredMargin, row.StopRisk)).ToArray();
    }

    public async Task AddAsync(RiskAdmissionReservation reservation, CancellationToken ct)
    {
        const string sql = """
            insert into trading.risk_admission_reservations
                (account_scope, signal_id, bot_name, symbol, side, quantity, notional, expires_at_utc, required_margin, stop_risk)
            values (@Scope, @SignalId, @BotName, @Symbol, @Side, @Quantity, @Notional, @ExpiresAtUtc, @RequiredMargin, @StopRisk);
            """;
        await using var connection = await connections.OpenAsync(ct);
        await connection.ExecuteAsync(Command(sql, new
        {
            Scope = account.Scope, reservation.SignalId, reservation.BotName, reservation.Symbol,
            Side = (int)reservation.Side, reservation.Quantity, reservation.Notional,
            reservation.ExpiresAtUtc, reservation.RequiredMargin, reservation.StopRisk
        }, ct));
    }

    public async Task<bool> RemoveBySignalIdAsync(string signalId, CancellationToken ct)
    {
        const string sql = "delete from trading.risk_admission_reservations where account_scope = @Scope and signal_id = @SignalId;";
        await using var connection = await connections.OpenAsync(ct);
        return await connection.ExecuteAsync(Command(sql, new { Scope = account.Scope, SignalId = signalId }, ct)) > 0;
    }

    private CommandDefinition Command(string sql, object parameters, CancellationToken ct, DbTransaction? transaction = null)
        => new(sql, parameters, transaction, connections.CommandTimeoutSeconds, cancellationToken: ct);

    private sealed record ReservationRow(string SignalId, string BotName, string Symbol, int Side,
        decimal Quantity, decimal Notional, DateTime ExpiresAtUtc, decimal RequiredMargin, decimal StopRisk);

    private sealed class Lease(DbConnection connection, DbTransaction transaction) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            try { await transaction.DisposeAsync(); }
            finally { await connection.DisposeAsync(); }
        }
    }
}
