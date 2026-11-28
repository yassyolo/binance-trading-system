using Dapper;
using TradingSystem.Dashboard.Application.Contracts;
using TradingSystem.Persistence.PostgreSql.Connections;
using System.Text.Json;
using TradingSystem.Dashboard.Application.Models;
using TradingSystem.Dashboard.Contracts.Models.Bots;

namespace TradingSystem.Persistence.PostgreSql.Dashboard;

public sealed class PostgresDashboardBots(ITradingDbConnectionFactory factory) : IBotConfigurationStore, IBotCommandStore
{
    public async Task<IReadOnlyCollection<BotConfigurationDto>> GetAllAsync(CancellationToken ct)
        => await QueryConfigurationsAsync(null, ct);

    public async Task<BotConfigurationDto?> GetAsync(string botName, CancellationToken ct)
        => (await QueryConfigurationsAsync(botName, ct)).FirstOrDefault();

    private async Task<IReadOnlyCollection<BotConfigurationDto>> QueryConfigurationsAsync(string? botName, CancellationToken ct)
    {
        await using var command = await factory.OpenAsync(ct);

        return (await command.QueryAsync<BotConfigurationDto>(
            new CommandDefinition("select " +
            "bot_name BotName, " +
            "strategy_type StrategyType, " +
            "symbol Symbol, " +
            "environment Environment, " +
            "signal_source SignalSource, " +
            "enable_long EnableLong, " +
            "enable_short EnableShort, " +
            "quantity Quantity, " +
            "leverage Leverage, " +
            "price_distance PriceDistance, " +
            "profit_distance ProfitDistance, " +
            "order_side_limit OrderSideLimit, " +
            "cooldown_seconds CooldownSeconds, " +
            "version Version, " +
            "updated_at_utc UpdatedAtUtc, " +
            "updated_by UpdatedBy," +
            " restart_required RestartRequired " +
            "from trading_dashboard.bot_configurations " +
            "where (@botName is null or upper(bot_name) = upper(@botName)) " +
            "order by bot_name",
            new { botName },
            cancellationToken: ct)))
            .AsList();
    }

    public async Task<BotCommandDto> EnqueueAsync(string bot, BotCommandRequest request, string user, CancellationToken ct)
    {
        DashboardValidation.Validate(request);

        await using var command = await factory.OpenAsync(ct);
        var id = Guid.NewGuid();

        return await command.QuerySingleAsync<BotCommandDto>(
            new CommandDefinition("insert into trading_dashboard.bot_commands" +
            "(command_id, " +
            "bot_name, " +
            "command, " +
            "status, " +
            "requested_by, " +
            "reason, " +
            "payload) " +
            "values(@id, @bot, @command, 'Pending', @user, @reason, cast(@payload as jsonb)) " +
            "returning command_id CommandId, bot_name BotName, command Command, status Status, requested_by RequestedBy, reason Reason, requested_at_utc RequestedAtUtc, completed_at_utc CompletedAtUtc, error Error",
            new
            {
                id,
                bot,
                command = request.Command.ToString(),
                user,
                reason = request.Reason,
                payload = JsonSerializer.Serialize(request)
            },
            cancellationToken: ct));
    }

    public async Task<IReadOnlyCollection<BotCommandDto>> GetAsync(string? bot, int take, CancellationToken ct)
    {
        await using var command = await factory.OpenAsync(ct);

        return (await command.QueryAsync<BotCommandDto>(
            new CommandDefinition("" +
            "select " +
            "command_id CommandId, " +
            "bot_name BotName, " +
            "command Command, " +
            "status Status, " +
            "requested_by RequestedBy, " +
            "reason Reason, " +
            "requested_at_utc RequestedAtUtc, " +
            "completed_at_utc CompletedAtUtc, " +
            "error Error" +
            " from trading_dashboard.bot_commands" +
            " where (@bot is null or bot_name = @bot) " +
            "order by requested_at_utc desc " +
            "limit @take",
            new { bot, take = Math.Clamp(take, 1, 1000) },
            cancellationToken: ct)))
            .AsList();
    }
}
