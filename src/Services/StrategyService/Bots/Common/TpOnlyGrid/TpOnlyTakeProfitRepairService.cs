using TradingSystem.Application.Locking;
using TradingSystem.Application.Positions.Contracts;
using TradingSystem.Application.Time;
using TradingSystem.Binance.Execution.Models;
using TradingSystem.Binance.Orders;
using TradingSystem.Binance.Orders.Contracts;
using TradingSystem.Binance.Orders.Models;

namespace StrategyService.Bots.Common.TpOnlyGrid;

public sealed class TpOnlyTakeProfitRepairService(
    IPositionStore positionStore,
    IBinanceFuturesOrderClient orders,
    IPositionLockProvider locks,
    IClock clock,
    ILogger<TpOnlyTakeProfitRepairService> logger)
{
    private static readonly TimeSpan RepairLockTtl = TimeSpan.FromSeconds(30);

    public async Task<bool> RepairAsync(string botName, string shortId, string reason, CancellationToken ct)
    {
        await using var positionLock = await locks.TryAcquireAsync(botName, shortId, RepairLockTtl, ct);
        if (positionLock is null)
        {
            logger.LogInformation("TP repair skipped because the position lock is busy. Bot = {Bot}, ShortId = {ShortId}, Reason = {Reason}", botName, shortId, reason);
            return false;
        }

        var position = await positionStore.GetAsync(botName, shortId, ct);
        if (position is null || position.Closed || position.RemainingQuantity <= 0)
            return true;

        if (position.TpPrice is not > 0)
        {
            logger.LogError("TP repair refused because the local position has no valid TP price. Bot = {Bot}, ShortId = {ShortId}", botName, shortId);
            return false;
        }

        var openOrders = await orders.GetOpenOrdersAsync(position.Symbol, ct);
        var relatedTp = FindRelatedTakeProfit(openOrders, position.BotName, position.ShortId);

        if (relatedTp is not null)
        {
            position.TpClientId = relatedTp.ClientOrderId;
            position.TpOrderId = relatedTp.OrderId;
            position.TpPrice = relatedTp.Price > 0 ? relatedTp.Price : position.TpPrice;
            position.TpStatus = "NEW";
            position.ProtectiveActive = true;
            position.UpdatedAtUtc = clock.UtcNow;
            await positionStore.SaveAsync(position, ct);

            logger.LogInformation("TP repair found an existing Binance TP and adopted it. Bot = {Bot}, ShortId = {ShortId}, ClientOrderId = {ClientOrderId}, Reason = {Reason}", position.BotName, position.ShortId, relatedTp.ClientOrderId, reason);
            return true;
        }

        var exchangePositions = await orders.GetPositionRiskAsync(position.Symbol, ct);
        var exchangeSideQuantity = exchangePositions
            .Where(x => x.PositionSide.Equals(position.Side.ToString(), StringComparison.OrdinalIgnoreCase))
            .Sum(x => Math.Abs(x.PositionAmount));

        if (exchangeSideQuantity <= 0)
        {
            logger.LogWarning("TP repair refused because Binance has no {Side} exposure. Local position remains unchanged for reconciliation. Bot = {Bot}, ShortId = {ShortId}, Reason = {Reason}", position.Side, position.BotName, position.ShortId, reason);
            return false;
        }

        if (exchangeSideQuantity < position.RemainingQuantity)
        {
            logger.LogError("TP repair refused because Binance side quantity is smaller than the local remaining quantity. Bot = {Bot}, ShortId = {ShortId}, Local = {LocalQuantity}, Exchange = {ExchangeQuantity}, Reason = {Reason}", position.BotName, position.ShortId, position.RemainingQuantity, exchangeSideQuantity, reason);
            return false;
        }

        var sequence = Math.Max(1, position.TrailCount + 1);
        var replacementClientId = BinanceClientOrderId.Create(position.BotName, "TP", position.ShortId, sequence);
        var replacement = await orders.PlaceLimitOrderAsync(
            position.Symbol,
            BinanceOrderSide.Close(position.Side),
            BinanceOrderSide.Position(position.Side),
            position.RemainingQuantity,
            position.TpPrice.Value,
            replacementClientId,
            ct);

        position.TpClientId = replacementClientId;
        position.TpOrderId = replacement.OrderId;
        position.TpStatus = replacement.Status;
        position.ProtectiveActive = true;
        position.TrailCount = sequence;
        position.UpdatedAtUtc = clock.UtcNow;
        await positionStore.SaveAsync(position, ct);

        logger.LogWarning("Recreated missing TP. Bot = {Bot}, ShortId = {ShortId}, ClientOrderId = {ClientOrderId}, Price = {Price}, Quantity = {Quantity}, Reason = {Reason}", position.BotName, position.ShortId, replacementClientId, position.TpPrice, position.RemainingQuantity, reason);
        return true;
    }

    private static BinanceOpenOrder? FindRelatedTakeProfit(IEnumerable<BinanceOpenOrder> openOrders, string botName, string shortId)
        => openOrders.FirstOrDefault(order =>
            BinanceClientOrderId.TryParse(order.ClientOrderId, out var parsedBot, out var role, out var parsedShortId) &&
            parsedBot.Equals(botName, StringComparison.OrdinalIgnoreCase) &&
            role.Equals("TP", StringComparison.OrdinalIgnoreCase) &&
            parsedShortId.Equals(shortId, StringComparison.OrdinalIgnoreCase));
}
