using Microsoft.Extensions.Options;
using StrategyService.Bots.Bot8016.Configuration;
using TradingSystem.Application.Orders;

namespace StrategyService.Bots.Bot8016;

public sealed class Bot8016OrderEventHandler(
    IOptions<Bot8016Options> options,
    Bot8016PositionLifecycleService positionLifecycle)
    : IBotOrderEventHandler
{
    private readonly Bot8016Options _options = options.Value;

    public string BotName => _options.BotName;

    public Task HandleTpFilledAsync(string shortId, decimal executedQuantity, CancellationToken ct)
        => positionLifecycle.HandleTpFilledAsync(shortId, executedQuantity, ct);

    public Task HandleTpTerminalAsync(string shortId, string status, CancellationToken ct)
        => Task.CompletedTask;

    public Task HandleSlTriggeredAsync(string shortId, CancellationToken ct)
        => positionLifecycle.HandleSlTriggeredAsync(shortId, ct);

    public Task HandleStop3TriggeredAsync(string shortId, CancellationToken ct)
        => positionLifecycle.HandleStop3TriggeredAsync(shortId, ct);
}
