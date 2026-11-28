using Microsoft.Extensions.Options;
using StrategyService.Bots.Bot8016.Configuration;
using TradingSystem.Application.Locking;
using TradingSystem.Application.Positions.Contracts;
using TradingSystem.Application.Time;
using TradingSystem.Binance.Orders;
using TradingSystem.Binance.Orders.Contracts;
using TradingSystem.BotRuntime.Configuration.Contracts;
using TradingSystem.Domain.Enums;

namespace StrategyService.Bots.Bot8016;

public sealed class Bot8016PositionLifecycleService(
    IOptions<Bot8016Options> options,
    IPositionStore positionStore,
    Bot8016OrderExecutionService execution,
    IBinanceFuturesOrderClient orders,
    TradingSystem.Binance.Execution.BinanceProtectedPositionService commonOrders,
    SafeBinanceOrderService safe,
    IPositionLockProvider locks,
    IClock clock,
    IBotRuntimeConfigurationProvider runtimeConfigurations,
    ILogger<Bot8016PositionLifecycleService> logger)
{
    private readonly Bot8016Options _options = options.Value;

    public async Task HandleTpFilledAsync(string shortId, decimal executedQuantity, CancellationToken ct)
    {
        if (await IsTradingUnavailableAsync(ct))
            return;

        var position = await positionStore.GetAsync(_options.BotName, shortId, ct);
        if (position is null || position.Closed || position.TpExecuted)
            return;

        position.MarkTpFilled(executedQuantity, clock.UtcNow);
        position.TpStatus = "FILLED";
        position.TpFilledAtUtc = clock.UtcNow;
        position.Stop3Pending = position.RemainingQuantity > 0;
        position.UpdatedAtUtc = clock.UtcNow;

        if (position.RemainingQuantity <= 0)
        {
            position.ProtectiveActive = false;
            position.MarkClosed("TP_FULL_EXIT", clock.UtcNow);
            await positionStore.SaveAsync(position, ct);

            if (!string.IsNullOrWhiteSpace(position.SlOrderId))
                await safe.SafeCancelAlgoAsync(position.Symbol, position.SlOrderId, position.SlClientId, ct);

            if (!string.IsNullOrWhiteSpace(position.Stop3OrderId))
                await safe.SafeCancelAlgoAsync(position.Symbol, position.Stop3OrderId, position.Stop3ClientId, ct);

            return;
        }

        await positionStore.SaveAsync(position, ct);
    }

    public async Task HandleSlTriggeredAsync(string shortId, CancellationToken ct)
    {
        if (await IsTradingUnavailableAsync(ct))
            return;

        var position = await positionStore.GetAsync(_options.BotName, shortId, ct);
        if (position is null || position.Closed)
            return;

        position.SlExecuted = true;
        position.SlStatus = "FILLED";
        position.SlTriggeredAtUtc = clock.UtcNow;
        position.Stop3Pending = false;
        position.ProtectiveActive = false;
        position.UpdatedAtUtc = clock.UtcNow;
        position.MarkClosed("STOP_LOSS", clock.UtcNow);

        await positionStore.SaveAsync(position, ct);

        if (!position.TpExecuted && !string.IsNullOrWhiteSpace(position.TpOrderId))
        {
            var cancelled = await TryCancelStandardOrderAsync(position.Symbol, position.TpOrderId, ct);

            if (cancelled)
                position.TpStatus = "CANCELED";
        }

        if (!string.IsNullOrWhiteSpace(position.Stop3OrderId))
        {
            var cancelled = await safe.SafeCancelAlgoAsync(
                position.Symbol,
                position.Stop3OrderId,
                position.Stop3ClientId,
                ct);

            if (cancelled)
                position.Stop3Status = "CANCELED";
        }

        position.UpdatedAtUtc = clock.UtcNow;
        await positionStore.SaveAsync(position, ct);

        logger.LogInformation(
            "BOT8016 position closed by stop loss and sibling orders cleaned. ShortId = {ShortId}",
            position.ShortId);
    }

    public async Task HandleStop3TriggeredAsync(string shortId, CancellationToken ct)
    {
        if (await IsTradingUnavailableAsync(ct))
            return;

        var position = await positionStore.GetAsync(_options.BotName, shortId, ct);
        if (position is null || position.Closed)
            return;

        position.Stop3Status = "FILLED";
        position.Stop3TriggeredAtUtc = clock.UtcNow;
        position.Stop3Pending = false;
        position.ProtectiveActive = false;
        position.UpdatedAtUtc = clock.UtcNow;
        position.MarkClosed("STOP3", clock.UtcNow);

        await positionStore.SaveAsync(position, ct);

        if (!position.TpExecuted && !string.IsNullOrWhiteSpace(position.TpOrderId))
        {
            var cancelled = await TryCancelStandardOrderAsync(position.Symbol, position.TpOrderId, ct);

            if (cancelled)
                position.TpStatus = "CANCELED";
        }

        if (!string.IsNullOrWhiteSpace(position.SlOrderId))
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

        logger.LogInformation(
            "BOT8016 position closed by STOP3 and sibling orders cleaned. ShortId = {ShortId}",
            position.ShortId);
    }

    public async Task TryCreateStop3AfterBreakoutAsync(decimal oneMinuteClose, CancellationToken cancellationToken)
    {
        if (await IsTradingUnavailableAsync(cancellationToken))
            return;

        var positions = await positionStore.GetAllAsync(_options.BotName, cancellationToken);
        foreach (var position in positions)
        {
            if (position.Closed || !position.TpExecuted || position.HighReached ||
                position.RemainingQuantity <= 0 || !position.Stop3Pending)
                continue;

            var breakout = position.Side switch
            {
                PositionSide.Long => position.SignalCandleHigh is > 0 && oneMinuteClose > position.SignalCandleHigh.Value,
                PositionSide.Short => position.SignalCandleLow is > 0 && oneMinuteClose < position.SignalCandleLow.Value,
                _ => false
            };

            if (!breakout)
                continue;

            await using var positionLock = await locks.TryAcquireAsync(
                _options.BotName,
                position.ShortId,
                TimeSpan.FromSeconds(20),
                cancellationToken);

            if (positionLock is null)
                continue;

            var latest = await positionStore.GetAsync(_options.BotName, position.ShortId, cancellationToken);
            if (latest is null || latest.Closed || latest.HighReached)
                continue;

            await execution.CreateStop3AfterBreakoutAsync(latest, cancellationToken);

            if (!string.IsNullOrWhiteSpace(latest.SlOrderId))
            {
                await safe.SafeCancelAlgoAsync(latest.Symbol, latest.SlOrderId, latest.SlClientId, cancellationToken);
                latest.SlStatus = "CANCELED";
            }

            latest.UpdatedAtUtc = clock.UtcNow;
            await positionStore.SaveAsync(latest, cancellationToken);
        }
    }

    public async Task ExitOnTeethCrossAsync(decimal oneMinuteClose, decimal teeth, CancellationToken cancellationToken)
    {
        if (await IsTradingUnavailableAsync(cancellationToken))
            return;

        var positions = await positionStore.GetAllAsync(_options.BotName, cancellationToken);
        foreach (var position in positions)
        {
            if (position.Closed || !position.HighReached || !position.Stop3Created || position.RemainingQuantity <= 0)
                continue;

            var shouldExit = position.Side switch
            {
                PositionSide.Long => oneMinuteClose < teeth,
                PositionSide.Short => oneMinuteClose > teeth,
                _ => false
            };

            if (!shouldExit)
                continue;

            await commonOrders.CloseAsync(position, cancellationToken);
            position.MarkClosed(
                position.Side == PositionSide.Long ? "EXIT_1M_BELOW_TEETH" : "EXIT_1M_ABOVE_TEETH",
                clock.UtcNow);
            await positionStore.SaveAsync(position, cancellationToken);
        }
    }

    private async Task<bool> IsTradingUnavailableAsync(CancellationToken cancellationToken)
    {
        var config = await runtimeConfigurations.GetAsync(_options.BotName, cancellationToken);
        if (config is null)
            return true;

        return !config.Environment.Equals("Demo", StringComparison.OrdinalIgnoreCase)
            && !config.Environment.Equals("Production", StringComparison.OrdinalIgnoreCase);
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
                "Could not cancel sibling TP after BOT8016 terminal fill. Symbol = {Symbol}, OrderId = {OrderId}",
                symbol, orderId);

            var open = await orders.GetOpenOrdersAsync(symbol, ct);
            return !open.Any(x => x.OrderId == orderId);
        }
    }

}
