using Microsoft.Extensions.Logging;
using TradingSystem.Application.Time;
using TradingSystem.Binance.Exceptions;
using TradingSystem.Binance.Exchange;
using TradingSystem.Binance.Execution.Models;
using TradingSystem.Binance.Orders;
using TradingSystem.Binance.Orders.Contracts;
using TradingSystem.Binance.Orders.Models;
using TradingSystem.Domain.Enums;
using TradingSystem.Domain.Positions;

namespace TradingSystem.Binance.Execution;

public sealed class BinanceProtectedPositionService(
    IBinanceFuturesOrderClient ordersClient,
    SafeBinanceOrderService safeOrders,
    BinanceExchangeInfoService exchangeInfo,
    IClock clock,
    ILogger<BinanceProtectedPositionService> logger)
{
    public async Task<BotPosition> OpenAsync(
        string bot,
        string symbol,
        PositionSide side,
        decimal quantity,
        decimal tpPercent,
        decimal stopDistance,
        CancellationToken ct,
        decimal? absoluteStop = null)
    {
        var id = BinanceClientOrderId.NewShortId();
        var parentId = BinanceClientOrderId.Create(bot, "P", id);
        var tpId = BinanceClientOrderId.Create(bot, "TP", id);
        var slId = BinanceClientOrderId.Create(bot, "SL", id);

        var parent = await safeOrders.SafePlaceMarketOrderAsync(
            symbol,
            BinanceOrderSide.Entry(side),
            BinanceOrderSide.Position(side),
            quantity,
            parentId,
            ct);

        var filled = await safeOrders.WaitForFillAsync(symbol, parent, parentId, ct);

        var filledQuantity = filled.ExecutedQuantity ??
            throw new InvalidOperationException($"Entry '{parentId}' has no confirmed executed quantity.");
        if (filledQuantity <= 0)
            throw new InvalidOperationException($"Entry '{parentId}' has no positive executed quantity.");

        BinanceOrderResult? tpOrder = null;
        BinanceAlgoOrderResult? slOrder = null;

        try
        {
            var entry = Price(filled);
            if (entry <= 0)
                throw new InvalidOperationException("Entry order has no fill price.");

            var tpRaw = side == PositionSide.Long
                ? entry * (1 + tpPercent / 100m)
                : entry * (1 - tpPercent / 100m);

            var slRaw = side == PositionSide.Long
                ? entry - stopDistance
                : entry + stopDistance;

            var tp = await exchangeInfo.RoundPriceAsync(symbol, tpRaw, ct);
            var sl = await exchangeInfo.RoundPriceAsync(symbol, absoluteStop ?? slRaw, ct);
            if (sl <= 0 || (side == PositionSide.Long ? sl >= entry : sl <= entry))
                throw new InvalidOperationException("Initial stop is invalid at the executed entry price.");
            var tpQty = await exchangeInfo.RoundQuantityAsync(symbol, filledQuantity / 2m, ct);

            if (tpQty <= 0)
                throw new InvalidOperationException("Partial TP quantity is below Binance minimum.");

            slOrder = await ordersClient.PlaceStopMarketAlgoOrderAsync(
                symbol, BinanceOrderSide.Close(side), BinanceOrderSide.Position(side),
                filledQuantity, sl, slId, ct);

            if (string.IsNullOrWhiteSpace(slOrder.AlgoOrderId) || slOrder.Status != "NEW")
                throw new InvalidOperationException($"Initial stop '{slId}' was not confirmed as open.");

            tpOrder = await ordersClient.PlaceLimitOrderAsync(
                symbol, BinanceOrderSide.Close(side), BinanceOrderSide.Position(side),
                tpQty, tp, tpId, ct);

            var now = clock.UtcNow;

            return new BotPosition
            {
                ShortId = id,
                BotName = bot,
                Symbol = symbol,
                Side = side,
                Mode = PositionMode.Stop3,
                Quantity = filledQuantity,
                RemainingQuantity = filledQuantity,
                EntryPrice = entry,
                ParentClientId = parentId,
                ParentOrderId = filled.OrderId,
                ParentFilledAtUtc = now,
                TpClientId = tpId,
                TpOrderId = tpOrder.OrderId,
                TpPrice = tp,
                TpStatus = tpOrder.Status,
                SlClientId = slId,
                SlOrderId = slOrder.AlgoOrderId,
                SlPrice = sl,
                SlStatus = slOrder.Status,
                ProtectiveActive = true,
                Status = PositionStatus.Open,
                Source = "binance",
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };
        }
        catch (Exception setupException)
        {
            try
            {
                await CompensateFilledEntryAsync(
                    bot,
                    id,
                    symbol,
                    side,
                    filledQuantity,
                    tpOrder?.OrderId,
                    tpId,
                    slOrder?.AlgoOrderId,
                    slId,
                    CancellationToken.None);
            }
            catch (Exception compensationException)
            {
                throw new AggregateException(
                    $"Protected entry '{id}' was FILLED, protection setup failed, and exchange compensation also failed.",
                    setupException,
                    compensationException);
            }

            throw new InvalidOperationException(
                $"Protected entry '{id}' was FILLED but protection setup failed. Exchange exposure was compensated.",
                setupException);
        }
    }

    public async Task CloseAsync(BotPosition position, CancellationToken ct)
    {
        position.MarkClosing(clock.UtcNow);

        if (!position.TpExecuted && !string.IsNullOrWhiteSpace(position.TpOrderId))
        {
            await TryCancelOrderAsync(position.Symbol, position.TpOrderId, ct);
            position.TpStatus = "CANCELED";
        }

        if (position.RemainingQuantity > 0)
        {
            var closeClientId = BinanceClientOrderId.Create(
                position.BotName,
                "CL",
                position.ShortId);

            var closeOrder = await safeOrders.CloseMarketAndConfirmAsync(
                position.Symbol,
                BinanceOrderSide.Close(position.Side),
                BinanceOrderSide.Position(position.Side),
                position.RemainingQuantity,
                closeClientId,
                ct);

            position.CloseClientId = closeClientId;
            position.CloseOrderId = closeOrder.OrderId;
            position.CloseStatus = closeOrder.Status;
        }

        if (!position.SlExecuted && !string.IsNullOrWhiteSpace(position.SlOrderId))
        {
            await TryCancelAlgoOrderAsync(position.Symbol, position.SlOrderId, ct);
            position.SlStatus = "CANCELED";
        }

        if (!string.IsNullOrWhiteSpace(position.Stop3OrderId) &&
            position.Stop3OrderId != position.SlOrderId)
        {
            await TryCancelAlgoOrderAsync(position.Symbol, position.Stop3OrderId, ct);
            position.Stop3Status = "CANCELED";
        }

    }

    public async Task CompensateFailedPersistenceAsync(BotPosition position, CancellationToken ct)
    {
        logger.LogError(
            "Local persistence failed after protected Binance position was opened. Compensating. Bot = {Bot}, ShortId = {ShortId}, Side = {Side}, Remaining = {Remaining}",
            position.BotName,
            position.ShortId,
            position.Side,
            position.RemainingQuantity);

        await CompensateFilledEntryAsync(
            position.BotName,
            position.ShortId,
            position.Symbol,
            position.Side,
            position.RemainingQuantity,
            position.TpOrderId,
            position.TpClientId,
            position.SlOrderId,
            position.SlClientId,
            ct);
    }

    private async Task CompensateFilledEntryAsync(
        string bot,
        string shortId,
        string symbol,
        PositionSide side,
        decimal quantity,
        string? tpOrderId,
        string? tpClientId,
        string? slOrderId,
        string? slClientId,
        CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(tpOrderId))
        {
            try
            {
                await ordersClient.CancelOrderAsync(symbol, tpOrderId, ct);
            }
            catch
            {
                var open = await ordersClient.GetOpenOrdersAsync(symbol, ct);
                if (open.Any(x => x.OrderId == tpOrderId ||
                                  (!string.IsNullOrWhiteSpace(tpClientId) &&
                                   x.ClientOrderId.Equals(tpClientId, StringComparison.OrdinalIgnoreCase))))
                {
                    throw;
                }
            }
        }

        if (quantity > 0)
        {
            var closeClientId = BinanceClientOrderId.Create(bot, "CL", shortId);
            await safeOrders.CloseMarketAndConfirmAsync(symbol, BinanceOrderSide.Close(side),
                BinanceOrderSide.Position(side), quantity, closeClientId, ct);
        }

        if ((!string.IsNullOrWhiteSpace(slOrderId) || !string.IsNullOrWhiteSpace(slClientId)) &&
            !await safeOrders.SafeCancelAlgoAsync(symbol, slOrderId, slClientId, ct))
            throw new InvalidOperationException($"Stop '{slOrderId}' cancellation could not be confirmed.");
    }

    private async Task TryCancelOrderAsync(string symbol, string orderId, CancellationToken ct)
    {
        try
        {
            await ordersClient.CancelOrderAsync(symbol, orderId, ct);
        }
        catch (BinanceApiException ex) when (IsUnknownOrder(ex))
        {
            logger.LogInformation(
                "Standard Binance order was already absent while cancelling. Symbol = {Symbol} OrderId = {OrderId}",
                symbol,
                orderId);
        }
    }

    private async Task TryCancelAlgoOrderAsync(string symbol, string orderId, CancellationToken ct)
    {
        try
        {
            await ordersClient.CancelAlgoOrderAsync(symbol, orderId, ct);
        }
        catch (BinanceApiException ex) when (IsUnknownOrder(ex))
        {
            logger.LogInformation(
                "Binance algo order was already absent while cancelling. Symbol = {Symbol} OrderId = {OrderId}",
                symbol,
                orderId);
        }
    }

    private static bool IsUnknownOrder(BinanceApiException exception)
        => exception.HasErrorCode(-2011);

    private static decimal Price(BinanceOrderResult order)
        => order.AveragePrice is > 0
            ? order.AveragePrice.Value
            : order.CumulativeQuoteQuantity is > 0 && order.ExecutedQuantity is > 0
                ? order.CumulativeQuoteQuantity.Value / order.ExecutedQuantity.Value
                : 0;
}
