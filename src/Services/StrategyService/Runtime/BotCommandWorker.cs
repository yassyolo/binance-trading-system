using Microsoft.Extensions.Options;
using StrategyService.Runtime.Configuration;
using TradingSystem.BotRuntime.Commands;
using TradingSystem.BotRuntime.Commands.Models;
using TradingSystem.BotRuntime.Commands.Models.Enums;
using TradingSystem.BotRuntime.Runtime.Contracts;
using TradingSystem.BotRuntime.Runtime.Models.Enums;
using TradingSystem.Operations.Contracts;
using TradingSystem.Operations.Models;

namespace StrategyService.Runtime;

public sealed class BotCommandWorker(
    IBotCommandQueue commandQueue,
    IBotRuntimeStateStore stateStore,
    IBotRuntimeStateProvider stateProvider,
    IAuditLog auditLog,
    IOptions<BotRuntimeOptions> options,
    ILogger<BotCommandWorker> logger)
    : BackgroundService
{
    private readonly BotRuntimeOptions _options = options.Value;
    private readonly string _workerId = $"{Environment.MachineName}:{Guid.NewGuid():N}";

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (!_options.Enabled)
        {
            logger.LogInformation("Bot command worker is disabled.");
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(1, _options.CommandPollSeconds)));

        do
        {
            try
            {
                await ProcessBatchAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Bot command batch failed. Worker = {WorkerId}", _workerId);
            }
        }
        while (await timer.WaitForNextTickAsync(ct));
    }

    private async Task ProcessBatchAsync(CancellationToken ct)
    {
        var commands = await commandQueue.ClaimPendingAsync(_workerId, _options.CommandBatchSize, TimeSpan.FromSeconds(Math.Max(10, _options.CommandProcessingTimeoutSeconds)), ct);

        foreach (var command in commands)
        {
            try
            {
                await ProcessAsync(command, ct);
                
                await commandQueue.CompleteAsync(command.CommandId, _workerId, ct);
                
                await TryAuditAsync(command, "Completed", null);

                logger.LogInformation("Bot command completed. CommandId = {CommandId} Bot = {Bot} Command = {Command}", command.CommandId, command.BotName, command.Command);
            }
            catch (UnsupportedBotCommandException unsupportedCommandEx)
            {
                await commandQueue.RejectAsync(command.CommandId, _workerId, unsupportedCommandEx.Message, ct);
                
                await TryAuditAsync(command, "Rejected", unsupportedCommandEx.Message);

                logger.LogWarning("Bot command rejected. CommandId = {CommandId} Reason = {Reason}", command.CommandId, unsupportedCommandEx.Message);
            }
            catch (Exception ex)
            {
                var retryable = !IsPermanentFailure(ex) && command.AttemptCount < _options.MaximumCommandAttempts;

                await commandQueue.FailAsync(command.CommandId, _workerId, ex.Message, retryable, ct);

                if (!retryable)
                    await TryAuditAsync(command, "Failed", ex.Message);

                logger.LogError(ex, "Bot command failed. CommandId = {CommandId} Retryable = {Retryable}", command.CommandId, retryable);
            }
        }
    }

    private async Task ProcessAsync(BotCommand command, CancellationToken ct)
    {
        var target = command.Command switch
        {
            BotCommandType.Start => BotRuntimeStatus.Running,
            BotCommandType.Stop => BotRuntimeStatus.Stopped,
            _ => throw new UnsupportedBotCommandException($"Unsupported command '{command.Command}'.")
        };

        var current = await stateProvider.GetRequiredAsync(command.BotName, ct);
        if (current.Status != target)
        {
            await stateStore.TransitionAsync(
                command.BotName,
                target,
                current.Version,
                command.RequestedBy,
                command.Reason,
                target == BotRuntimeStatus.Running,
                ct);

            stateProvider.Invalidate(command.BotName);
        }
        else
        {
            logger.LogInformation("Bot runtime command requires no state transition. Bot = {Bot} Status = {Status}", command.BotName, current.Status);
        }

    }

    private static bool IsPermanentFailure(Exception ex)
        => ex is InvalidOperationException && ex.Message.StartsWith("Runtime state was not found for bot", StringComparison.OrdinalIgnoreCase);

    private async Task TryAuditAsync(BotCommand command, string status, string? error)
    {
        try
        {
            await auditLog.WriteAsync(
                new AuditEvent(
                    AuditId: Guid.NewGuid(),
                    OccurredAtUtc: DateTime.UtcNow,
                    Actor: command.RequestedBy,
                    Action: $"BotCommand.{command.Command}.{status}",
                    EntityType: "BotCommand",
                    EntityId: command.CommandId.ToString(),
                    Reason: command.Reason,
                    CorrelationId: command.CommandId.ToString(),
                    IpAddress: null,
                    OldValueJson: null,
                    NewValueJson: null,
                    Metadata: new Dictionary<string, string>
                    {
                        ["botName"] = command.BotName,
                        ["command"] = command.Command.ToString(),
                        ["status"] = status,
                        ["attemptCount"] = command.AttemptCount.ToString(),
                        ["workerId"] = _workerId,
                        ["error"] = error ?? string.Empty
                    }),
                CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Bot command audit persistence failed. CommandId = {CommandId}", command.CommandId);
        }
    }

    private sealed class UnsupportedBotCommandException(string message) : Exception(message);
}
