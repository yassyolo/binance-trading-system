using Microsoft.Extensions.Options;
using StrategyService.Bots.Bot8015.Configuration;
using TradingSystem.Application.Locking;
using TradingSystem.Application.Positions.Contracts;
using TradingSystem.Application.Time;
using TradingSystem.Binance.Orders;
using TradingSystem.Binance.Orders.Contracts;
using TradingSystem.Domain.Enums;
using TradingSystem.Observability.Pipeline;

namespace StrategyService.Bots.Bot8015;

public sealed class Bot8015PositionEvents(
    IOptions<Bot8015Options> options,
    IPositionStore positionStore,
    IPositionLockProvider locks,
    Bot8015Stop3OrderService stop3,
    SafeBinanceOrderService safe,
    IBinanceFuturesOrderClient orders,
    IClock clock,
    ITradingPipelineRecorder history,
    ILogger<Bot8015PositionEvents> logger)
    : TradingSystem.Application.Orders.IBotOrderEventHandler
{
    private static readonly TimeSpan LockAttempt = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan LockRetryDelay = TimeSpan.FromMilliseconds(200);
    private readonly Bot8015Options _options = options.Value;

    public string BotName => _options.BotName;

    public async Task HandleTpFilledAsync(string id, decimal qty, CancellationToken ct)
    {
        await using var positionLock = await locks.TryAcquireAsync(BotName, id, TimeSpan.FromSeconds(30), ct);
        if (positionLock is null)
            return;

        var p = await positionStore.GetAsync(BotName, id, ct);
        if (p is null || p.Closed || p.TpExecuted)
            return;

        var now = clock.UtcNow;
        p.MarkTpFilled(qty, now);

        if (p.RemainingQuantity <= 0)
        {
            p.MarkClosed("TP_FULL_EXIT", now);
            p.ProtectiveActive = false;
            await positionStore.SaveAsync(p, ct);

            if (!string.IsNullOrWhiteSpace(p.SlOrderId))
                await safe.SafeCancelAlgoAsync(p.Symbol, p.SlOrderId, p.SlClientId, ct);

            if (!string.IsNullOrWhiteSpace(p.Stop3OrderId))
                await safe.SafeCancelAlgoAsync(p.Symbol, p.Stop3OrderId, p.Stop3ClientId, ct);

            return;
        }

        p.Stop3Pending = true;
        p.Status = PositionStatus.Stop3Pending;
        await positionStore.SaveAsync(p, ct);

        try
        {
            var x = await stop3.CreateInitialAsync(p, p.RemainingQuantity, ct);

            p.Stop3ClientId = x.ClientAlgoId;
            p.Stop3OrderId = x.AlgoOrderId;
            p.Stop3Initial = p.Stop3Current = p.Stop3Previous = x.TriggerPrice;
            p.Stop3Status = x.Status;
            p.Stop3Created = true;
            p.Stop3Pending = false;
            p.Status = PositionStatus.Stop3Active;
            await positionStore.SaveAsync(p, ct);

            if (!string.IsNullOrWhiteSpace(p.SlOrderId))
            {
                await safe.SafeCancelAlgoAsync(p.Symbol, p.SlOrderId, p.SlClientId, ct);
                p.SlStatus = "CANCELED";
                await positionStore.SaveAsync(p, ct);
            }
        }
        catch
        {
            p.Stop3Pending = true;
            p.Stop3Created = false;
            p.ProtectiveActive = true;
            await positionStore.SaveAsync(p, ct);
            throw;
        }

        await history.RecordPositionEventAsync(
            new(p.ShortId, p.BotName, "TakeProfitFilled", "Filled", now, p.TpPrice, qty),
            ct);
    }

    public Task HandleTpTerminalAsync(string id, string status, CancellationToken ct)
        => Task.CompletedTask;

    public Task HandleSlTriggeredAsync(string id, CancellationToken ct)
        => CloseTerminalAsync(id, "SL_TRIGGERED", ct);

    public Task HandleStop3TriggeredAsync(string id, CancellationToken ct)
        => CloseTerminalAsync(id, "STOP3_TRIGGERED", ct);

    private async Task CloseTerminalAsync(string id, string reason, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            await using var positionLock = await locks.TryAcquireAsync(BotName, id, LockAttempt, ct);

            if (positionLock is null)
            {
                await Task.Delay(LockRetryDelay, ct);
                continue;
            }

            var position = await positionStore.GetAsync(BotName, id, ct);
            if (position is null || position.Closed)
                return;

            var now = clock.UtcNow;

            if (reason == "SL_TRIGGERED")
            {
                position.SlExecuted = true;
                position.SlStatus = "FILLED";
                position.SlTriggeredAtUtc = now;
            }
            else
            {
                position.Stop3Status = "FILLED";
                position.Stop3TriggeredAtUtc = now;
            }

            position.ProtectiveActive = false;
            position.Stop3Pending = false;
            position.TrailingInProgress = false;
            position.Stop3NewPending = null;
            position.MarkClosed(reason, now);

            // Persist terminal state FIRST. Sibling-order cleanup must never prevent
            // a confirmed FILLED event from closing local state.
            await positionStore.SaveAsync(position, ct);

            if (!position.TpExecuted && !string.IsNullOrWhiteSpace(position.TpOrderId))
            {
                var cancelled = await TryCancelStandardOrderAsync(position.Symbol, position.TpOrderId, ct);

                if (cancelled)
                    position.TpStatus = "CANCELED";
            }

            if (reason == "SL_TRIGGERED" && !string.IsNullOrWhiteSpace(position.Stop3OrderId))
            {
                var cancelled = await safe.SafeCancelAlgoAsync(
                    position.Symbol,
                    position.Stop3OrderId,
                    position.Stop3ClientId,
                    ct);

                if (cancelled)
                    position.Stop3Status = "CANCELED";
            }

            if (reason == "STOP3_TRIGGERED" && !string.IsNullOrWhiteSpace(position.SlOrderId))
            {
                var cancelled = await safe.SafeCancelAlgoAsync(
                    position.Symbol,
                    position.SlOrderId,
                    position.SlClientId,
                    ct);

                if (cancelled)
                    position.SlStatus = "CANCELED";
            }

            position.UpdatedAtUtc = clock.UtcNow;
            await positionStore.SaveAsync(position, ct);

            await history.RecordPositionEventAsync(
                new(
                    position.ShortId,
                    position.BotName,
                    reason,
                    "Closed",
                    now,
                    reason == "STOP3_TRIGGERED" ? position.Stop3Current : position.SlPrice,
                    0),
                ct);

            logger.LogInformation(
                "BOT8015 position closed and sibling protective orders cleaned. ShortId = {ShortId}, Reason = {Reason}",
                id,
                reason);

            return;
        }
    }
    private async Task<bool> TryCancelStandardOrderAsync(string symbol, string orderId, CancellationToken ct)
    {
        try
        {
            await orders.CancelOrderAsync(symbol, orderId, ct);
            return true;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex,
                "Could not cancel sibling TP after BOT8015 terminal fill. Symbol = {Symbol}, OrderId = {OrderId}",
                symbol, orderId);

            var open = await orders.GetOpenOrdersAsync(symbol, ct);
            return !open.Any(x => x.OrderId == orderId);
        }
    }

}
