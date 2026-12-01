using System.Text.Json;
using Microsoft.Extensions.Options;
using StrategyService.Services;
using TradingSystem.Application.Execution.Contracts;
using TradingSystem.Application.Execution.Models;
using TradingSystem.Application.Locking;
using TradingSystem.Application.Orders;
using TradingSystem.Application.Positions.Contracts;
using TradingSystem.Application.Time;
using TradingSystem.Binance.Configuration;
using TradingSystem.Binance.Exchange;
using TradingSystem.Binance.Exceptions;
using TradingSystem.Binance.Execution.Models;
using TradingSystem.Binance.Orders;
using TradingSystem.Binance.Orders.Contracts;
using TradingSystem.Binance.Orders.Models;
using TradingSystem.BotRuntime.Configuration.Contracts;
using TradingSystem.Domain.Enums;
using TradingSystem.Domain.MarketData;
using TradingSystem.Domain.Positions;
using TradingSystem.Strategies.Reversion;

namespace StrategyService.Bots.Common.Trailing;

public sealed class DemoTrailingExecutor<TSignals, TLegacyExecutor, TLegacyEvents>(
    IOptions<BinanceFuturesOptions> binanceOptions,
    IBotRuntimeConfigurationProvider configurations,
    TSignals signals,
    TLegacyExecutor legacyExecutor,
    TLegacyEvents legacyEvents,
    IBinanceFuturesOrderClient orders,
    SafeBinanceOrderService safeOrders,
    BinanceExchangeInfoService exchangeInfo,
    IPositionStore positions,
    IPositionLockProvider locks,
    IClock clock,
    LivePositionLifecycleRecorder history,
    ILogger<DemoTrailingExecutor<TSignals, TLegacyExecutor, TLegacyEvents>> logger)
    : IBotTradeExecutor, IBotOrderEventHandler
    where TSignals : HourlyTrailingSignals
    where TLegacyExecutor : class, IBotTradeExecutor
    where TLegacyEvents : class, IBotOrderEventHandler
{
    private static readonly string[] TrailingBots = ["BOT8011", "BOT8012", "BOT8013", "BOT8014", "BOT8015", "BOT8016"];
    private static readonly TimeSpan Cooldown = TimeSpan.FromHours(2);

    public string BotName => signals.BotName;

    private string? EndpointEnvironment => Uri.TryCreate(binanceOptions.Value.BaseUrl, UriKind.Absolute, out var endpoint)
        && endpoint.Scheme == Uri.UriSchemeHttps ? endpoint.Host switch
        {
            "demo-fapi.binance.com" => "Demo",
            "fapi.binance.com" when signals.AllowsProduction => "Production",
            _ => null
        } : null;

    public async Task<TradeExecutionResult> OpenAsync(string symbol, PositionSide side, string? source, CancellationToken ct)
    {
        var configuration = await configurations.GetAsync(BotName, ct);
        if (EndpointEnvironment is not { } environment || configuration is null
            || !configuration.Environment.Equals(environment, StringComparison.OrdinalIgnoreCase)
            || !configuration.SignalSource.Equals("Internal", StringComparison.OrdinalIgnoreCase)
            || !symbol.Equals(signals.Symbol, StringComparison.OrdinalIgnoreCase)
            || !symbol.Equals(configuration.Symbol, StringComparison.OrdinalIgnoreCase)
            || !symbol.Equals(BotMarketRestrictions.BitcoinUsdc, StringComparison.OrdinalIgnoreCase)
            || source != signals.SignalSource
            || (side == PositionSide.Long ? !configuration.EnableLong : !configuration.EnableShort))
            return TradeExecutionResult.Failure($"{BotName} requires an internal BTCUSDC signal and matching Binance environment.");

        await using var guard = await LockAsync(ct);
        if (guard is null)
            return TradeExecutionResult.Failure("BTCUSDC already has an execution operation in progress.");

        var known = await positions.GetAllAsync(BotName, ct);
        if (known.Any(p => !p.Closed || p.ClosedAtUtc is { } closedAt && clock.UtcNow - closedAt < Cooldown))
            return TradeExecutionResult.Failure($"{BotName} has a position, unresolved entry or active exit cooldown.");

        foreach (var peerBot in TrailingBots)
        {
            if (BotName.Equals(peerBot, StringComparison.OrdinalIgnoreCase))
                continue;
            var peerPositions = await positions.GetAllAsync(peerBot, ct);
            if (peerPositions.Any(position => !position.Closed
                && position.Symbol.Equals(symbol, StringComparison.OrdinalIgnoreCase)))
                return TradeExecutionResult.Failure($"{peerBot} already has a BTCUSDC position or an unresolved entry.");
        }

        var (_, entry) = await signals.ReadHourAsync(ct);
        if (entry is null || entry.Side != side || clock.UtcNow - entry.End > TimeSpan.FromMinutes(1))
            return TradeExecutionResult.Failure("No fresh matching strategy signal.");

        var risk = await orders.GetPositionRiskAsync(signals.Symbol, ct);
        if (risk.Any(p => p.PositionAmount != 0)
            || (await orders.GetOpenOrdersAsync(signals.Symbol, ct)).Count != 0
            || (await orders.GetOpenAlgoOrdersAsync(signals.Symbol, ct)).Count != 0)
            return TradeExecutionResult.Failure("The trailing strategy requires exclusive, flat BTCUSDC exposure on the Demo account.");

        var filters = await exchangeInfo.GetFiltersAsync(signals.Symbol, ct);
        if (entry.StopDistance <= filters.TickSize)
            return TradeExecutionResult.Failure("Stop distance is below the exchange increment.");

        var requestedQuantity = signals.RewardMultiple.HasValue ? Math.Min(configuration.Quantity, Bot8015RsiReversion.MaximumQuantity) : configuration.Quantity;
        decimal? markPrice = null;
        var initialRiskBudget = signals.InitialRiskBudget;
        if (environment == "Production" || initialRiskBudget.HasValue)
        {
            markPrice = await orders.GetMarkPriceAsync(symbol, ct);
            if (markPrice <= 0 || filters.MinNotional <= 0)
                return TradeExecutionResult.Failure("Could not verify the mark price or minimum order value.");
        }

        if (initialRiskBudget is { } budget && markPrice is { } sizingPrice)
        {
            requestedQuantity = signals.RewardMultiple.HasValue
                ? Math.Min(requestedQuantity, budget / (entry.StopDistance + filters.TickSize + sizingPrice * Bot8015RsiReversion.CostRate))
                : InitialStopRisk.LimitQuantity(requestedQuantity, budget, entry.StopDistance, filters.TickSize, sizingPrice);
        }

        var quantity = await exchangeInfo.RoundQuantityAsync(signals.Symbol, requestedQuantity, ct);
        if (quantity <= 0 || (markPrice is { } mark && mark * quantity < filters.MinNotional))
            return TradeExecutionResult.Failure("Order quantity or notional is below the exchange minimum.");

        if (entry.MaximumBreakoutExtension.HasValue || entry.MaximumSpreadBasisPoints.HasValue)
        {
            var (bid, ask) = await orders.GetBestBidAskAsync(symbol, ct);
            if (bid <= 0m || ask < bid)
                return TradeExecutionResult.Failure("No valid bid and ask for the entry checks.");

            var spreadBasisPoints = (ask - bid) / ((ask + bid) / 2m) * 10_000m;
            if (entry.MaximumSpreadBasisPoints is { } spread && spreadBasisPoints > spread)
                return TradeExecutionResult.Failure("The entry spread exceeds the configured limit.");

            if (entry.MaximumBreakoutExtension is { } extension && entry.BreakoutPrice is { } breakout
                && (side == PositionSide.Long ? ask - breakout : breakout - bid) > extension)
                return TradeExecutionResult.Failure("The executable price has moved too far beyond the breakout level.");

            if (clock.UtcNow - entry.End > TimeSpan.FromMinutes(1))
                return TradeExecutionResult.Failure("The entry signal expired during quote verification.");
        }

        var id = BinanceClientOrderId.NewShortId();
        var parentId = BinanceClientOrderId.Create(BotName, "P", id);
        var position = new BotPosition
        {
            ShortId = id, BotName = BotName, Symbol = signals.Symbol, Side = side,
            Mode = signals.Mode, Quantity = quantity,
            Source = signals.SignalSource, ParentClientId = parentId,
            TrailingDistance = entry.StopDistance, CreatedAtUtc = clock.UtcNow
        };

        // Journal the client ID before a market order can reach the exchange.
        await positions.SaveAsync(position, ct);
        try
        {
            var submitted = await safeOrders.SafePlaceMarketOrderAsync(position.Symbol,
                BinanceOrderSide.Entry(side), BinanceOrderSide.Position(side), quantity, parentId, ct);
            var filled = await safeOrders.WaitForFillAsync(position.Symbol, submitted, parentId, ct);
            await RegisterFillAsync(position, filled, ct);
            await MaintainPositionAsync(position, null, ct);
            return position.ProtectiveActive
                ? TradeExecutionResult.Success(id)
                : TradeExecutionResult.Failure($"Entry {id} did not remain open with confirmed protection.");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "{BotName} entry {PositionId} requires exchange reconciliation.", BotName, id);
            return TradeExecutionResult.Failure($"Entry {id} requires reconciliation. Further entries are blocked while it is open.", ex);
        }
    }

    public async Task<TradeExecutionResult> CloseAsync(string id, string reason, CancellationToken ct)
    {
        if (EndpointEnvironment is null)
            return TradeExecutionResult.Failure("The trailing strategy requires a supported Binance endpoint.");

        await using var guard = await LockAsync(ct);
        if (guard is null)
            return TradeExecutionResult.Failure("BTCUSDC already has an execution operation in progress.");
        var position = await positions.GetAsync(BotName, id, ct);
        if (position is null)
            return TradeExecutionResult.Failure($"Position {id} not found.");
        if (position.Mode != signals.Mode)
            return await legacyExecutor.CloseAsync(id, reason, ct);
        if (position.Closed)
            return TradeExecutionResult.Success(id, "Already closed.");
        if (position.Status == PositionStatus.New)
            return TradeExecutionResult.Failure("Entry is still being reconciled.");

        await ClosePositionAsync(position, reason, ct);
        return TradeExecutionResult.Success(id, reason);
    }

    public async Task MaintainAsync(CancellationToken ct)
    {
        if (EndpointEnvironment is null)
            return;
        await using var guard = await LockAsync(ct);
        if (guard is null)
            return;

        foreach (var position in await positions.GetAllAsync(BotName, ct))
        {
            if (position.Closed || position.Mode != signals.Mode)
                continue;

            if (position.Status == PositionStatus.New)
            {
                BinanceOrderResult order;
                try
                {
                    order = await orders.GetOrderByClientOrderIdAsync(position.Symbol, position.ParentClientId!, ct);
                }
                catch (BinanceApiException ex) when (IsOrderNotFound(ex) && clock.UtcNow - position.CreatedAtUtc > TimeSpan.FromMinutes(2))
                {
                    if (await GetExposureAsync(position, ct) is null)
                        await MarkFlatAsync(position, "ENTRY_NOT_FOUND", ct);
                    continue;
                }
                if (order.Status is not ("FILLED" or "CANCELED" or "EXPIRED" or "EXPIRED_IN_MATCH" or "REJECTED"))
                {
                    if (order.ExecutedQuantity is > 0 && !string.IsNullOrWhiteSpace(order.OrderId))
                        await orders.CancelOrderAsync(position.Symbol, order.OrderId, ct);
                    continue;
                }
                if (order.ExecutedQuantity is not > 0)
                {
                    await MarkFlatAsync(position, "ENTRY_UNFILLED", ct);
                    continue;
                }
                await RegisterFillAsync(position, order, ct);
                await history.RecordOpenedAsync(position, null, signals.StrategyVersion, ct);
            }

            if (position.Status == PositionStatus.Closing)
            {
                await ClosePositionAsync(position, "STRATEGY_CLOSE", ct);
                continue;
            }

            // An unprotected fill comes first, even if the candle endpoint is unavailable.
            if (!position.ProtectiveActive)
            {
                await MaintainPositionAsync(position, null, ct);
                continue;
            }

            decimal? trailClose = null;
            try
            {
                if (signals.RewardMultiple is null)
                    trailClose = await signals.GetTrailingCloseAsync(position.Side, position.ParentFilledAtUtc ?? position.CreatedAtUtc,
                        position.EntryPrice.GetValueOrDefault(), position.TrailingDistance.GetValueOrDefault(), ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "{BotName} candle lookup failed. Checking existing exchange protection.", BotName);
            }

            await MaintainPositionAsync(position, trailClose, ct);
        }
    }

    public async Task HandleTpFilledAsync(string id, decimal qty, CancellationToken ct)
    {
        var position = await positions.GetAsync(BotName, id, ct);
        if (position?.Mode == signals.Mode)
            await MaintainAsync(ct);
        else
            await legacyEvents.HandleTpFilledAsync(id, qty, ct);
    }
    public async Task HandleTpTerminalAsync(string id, string status, CancellationToken ct)
    {
        var position = await positions.GetAsync(BotName, id, ct);
        if (position?.Mode != signals.Mode)
            await legacyEvents.HandleTpTerminalAsync(id, status, ct);
    }
    public async Task HandleStop3TriggeredAsync(string id, CancellationToken ct)
    {
        if (signals.RewardMultiple.HasValue &&
            (await positions.GetAsync(BotName, id, ct)) is { } position && position.Mode != signals.Mode)
            await legacyEvents.HandleStop3TriggeredAsync(id, ct);
    }

    public async Task HandleSlTriggeredAsync(string id, CancellationToken ct)
    {
        if (signals.RewardMultiple.HasValue &&
            (await positions.GetAsync(BotName, id, ct)) is { } position && position.Mode != signals.Mode)
            await legacyEvents.HandleSlTriggeredAsync(id, ct);
        else
            await MaintainAsync(ct);
    }

    private static bool IsOrderNotFound(BinanceApiException exception)
    {
        try
        {
            using var response = JsonDocument.Parse(exception.ResponseBody);
            return response.RootElement.TryGetProperty("code", out var code) && code.TryGetInt32(out var value) && value == -2013;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private Task<IAsyncDisposable?> LockAsync(CancellationToken ct)
        => locks.TryAcquireAsync(EndpointEnvironment!, "btc-trailing-execution", TimeSpan.FromMinutes(2), ct);

    private async Task RegisterFillAsync(BotPosition position, BinanceOrderResult fill, CancellationToken ct)
    {
        var filled = fill.ExecutedQuantity.GetValueOrDefault();
        var price = fill.AveragePrice is > 0 ? fill.AveragePrice.Value
            : filled > 0 ? fill.CumulativeQuoteQuantity.GetValueOrDefault() / filled : 0;
        if (filled <= 0)
            throw new InvalidOperationException("Entry order has no executed quantity.");

        position.ParentOrderId = fill.OrderId;
        position.Quantity = filled;
        position.RemainingQuantity = filled;
        position.EntryPrice = price > 0 ? price : null;
        position.ParentFilledAtUtc = clock.UtcNow;
        position.Status = PositionStatus.ParentFilled;
        await positions.SaveAsync(position, ct);
    }

    private async Task MaintainPositionAsync(BotPosition position, decimal? hourClose, CancellationToken ct)
    {
        var exposure = await GetExposureAsync(position, ct);
        var stops = await FindStopsAsync(position, ct);
        if (exposure is null)
        {
            if (position.Status == PositionStatus.ParentFilled
                && position.ParentFilledAtUtc is { } filledAt
                && clock.UtcNow - filledAt < TimeSpan.FromSeconds(20))
                return;

            await MarkFlatAsync(position, "EXCHANGE_FLAT", ct);
            return;
        }

        if (clock.UtcNow - (position.ParentFilledAtUtc ?? position.CreatedAtUtc) >= signals.MaximumPositionHold)
        {
            await ClosePositionAsync(position, "TIME_LIMIT", ct);
            return;
        }

        var size = Math.Abs(exposure.PositionAmount);
        position.RemainingQuantity = size;
        var direction = position.Side == PositionSide.Long ? 1 : -1;
        var current = BestProtectiveStop(stops);
        var entry = position.EntryPrice ?? exposure.EntryPrice;
        var distance = position.TrailingDistance.GetValueOrDefault();
        if (entry <= 0 || distance <= 0)
        {
            await ClosePositionAsync(position, "MISSING_STOP_INPUTS", ct);
            return;
        }

        var desired = hourClose is { } close ? close - direction * distance : entry - direction * distance;
        if (position.SlPrice is { } previous && direction * previous > direction * desired)
            desired = previous;

        if (current is null || direction * desired > direction * current.TriggerPrice)
        {
            var trigger = await exchangeInfo.RoundPriceAsync(position.Symbol, desired, ct);
            if (trigger <= 0 || exposure.MarkPrice <= 0 || direction * (exposure.MarkPrice - trigger) <= 0)
            {
                await ClosePositionAsync(position, "STOP_ALREADY_CROSSED", ct);
                return;
            }

            if (current is null || direction * (trigger - current.TriggerPrice) > 0)
            {
                var stopId = BinanceClientOrderId.Create(BotName, "SL", position.ShortId,
                    checked((int)(clock.UtcNow.Ticks / TimeSpan.TicksPerHour)));
                try
                {
                    await orders.PlaceStopMarketAlgoOrderAsync(position.Symbol, BinanceOrderSide.Close(position.Side),
                        BinanceOrderSide.Position(position.Side), size, trigger, stopId, ct);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "Checking Binance state after uncertain trailing-position stop placement {ClientId}.", stopId);
                }

                stops = await FindStopsAsync(position, ct);
                current = BestProtectiveStop(stops);
                if (current is null)
                {
                    await ClosePositionAsync(position, "STOP_UNAVAILABLE", ct);
                    return;
                }
            }
        }

        if (current is null)
            throw new InvalidOperationException("Could not resolve the active stop.");

        if (signals.RewardMultiple is { } multiple &&
            !await EnsureTargetAsync(position, size, entry + direction * distance * multiple, exposure.MarkPrice, ct))
        {
            await ClosePositionAsync(position, "TARGET_UNAVAILABLE_OR_CROSSED", ct);
            return;
        }

        position.SlOrderId = current.AlgoOrderId;
        position.SlClientId = current.ClientAlgoId;
        position.SlPrice = current.TriggerPrice;
        position.EntryPrice ??= entry;
        position.SlStatus = current.Status;
        position.ProtectiveActive = true;
        position.Status = PositionStatus.Open;
        position.UpdatedAtUtc = clock.UtcNow;
        await positions.SaveAsync(position, ct);
        foreach (var stale in stops.Where(stop => stop.AlgoOrderId != current.AlgoOrderId))
            if (!await safeOrders.SafeCancelAlgoAsync(position.Symbol, stale.AlgoOrderId, stale.ClientAlgoId, ct))
                throw new InvalidOperationException($"Could not cancel superseded trailing-position stop {stale.ClientAlgoId}.");

        BinanceOpenAlgoOrder? BestProtectiveStop(IEnumerable<BinanceOpenAlgoOrder> candidates)
            => candidates.Where(stop => stop.Quantity == size && stop.TriggerPrice > 0
                    && stop.Side == BinanceOrderSide.Close(position.Side)
                    && stop.WorkingType == "MARK_PRICE" && stop.Status == "NEW")
                .OrderByDescending(stop => direction * stop.TriggerPrice)
                .FirstOrDefault();
    }

    private async Task ClosePositionAsync(BotPosition position, string reason, CancellationToken ct)
    {
        position.MarkClosing(clock.UtcNow);
        await positions.SaveAsync(position, ct);
        var exposure = await GetExposureAsync(position, ct);
        if (exposure is not null)
        {
            var id = position.CloseClientId ?? BinanceClientOrderId.Create(BotName, "CL", position.ShortId);
            BinanceOrderResult? submitted = null;
            if (position.CloseClientId is not null)
            {
                try
                {
                    submitted = await orders.GetOrderByClientOrderIdAsync(position.Symbol, id, ct);
                }
                catch (BinanceApiException ex) when (IsOrderNotFound(ex))
                {
                    // The stored intent can precede submission after an interrupted request.
                }
            }

            if (submitted is null)
            {
                position.CloseClientId = id;
                await positions.SaveAsync(position, ct);
                submitted = await safeOrders.SafePlaceMarketOrderAsync(position.Symbol, BinanceOrderSide.Close(position.Side),
                    BinanceOrderSide.Position(position.Side), Math.Abs(exposure.PositionAmount), id, ct);
            }
            var filled = await safeOrders.WaitForFillAsync(position.Symbol, submitted, id, ct);
            position.CloseClientId = id;
            position.CloseOrderId = filled.OrderId;
            await positions.SaveAsync(position, ct);
            if (await GetExposureAsync(position, ct) is not null)
                throw new InvalidOperationException($"{BotName} close has not flattened confirmed exchange exposure.");
        }

        await MarkFlatAsync(position, reason, ct);
    }

    private async Task<BinancePositionRisk?> GetExposureAsync(BotPosition position, CancellationToken ct)
    {
        var all = await orders.GetPositionRiskAsync(position.Symbol, ct);
        var side = BinanceOrderSide.Position(position.Side);
        var exposure = all.SingleOrDefault(p => p.PositionSide == side && p.PositionAmount != 0);
        if (all.Any(p => p.PositionSide != side && p.PositionAmount != 0)
            || (exposure is not null && Math.Abs(exposure.PositionAmount) > position.Quantity))
            throw new InvalidOperationException("Unexpected shared BTCUSDC exposure. Review the Binance account before continuing.");
        return exposure;
    }

    private async Task<BinanceOpenAlgoOrder[]> FindStopsAsync(BotPosition position, CancellationToken ct)
        => (await orders.GetOpenAlgoOrdersAsync(position.Symbol, ct)).Where(s =>
            BinanceClientOrderId.TryParse(s.ClientAlgoId, out var bot, out var role, out var id)
            && bot == BotName && role == "SL" && id == position.ShortId
            && s.OrderType == "STOP_MARKET" && s.PositionSide == BinanceOrderSide.Position(position.Side)).ToArray();

    private async Task<bool> EnsureTargetAsync(BotPosition position, decimal size, decimal target, decimal mark, CancellationToken ct)
    {
        var trigger = await exchangeInfo.RoundPriceAsync(position.Symbol, target, ct);
        if (trigger <= 0 || mark <= 0 || (position.Side == PositionSide.Long ? mark >= trigger : mark <= trigger))
            return false;

        var targets = await FindTargetsAsync(position, ct);
        if (targets.Length == 0)
        {
            var clientId = BinanceClientOrderId.Create(BotName, "TP", position.ShortId);
            try
            {
                await orders.PlaceTakeProfitMarketAlgoOrderAsync(position.Symbol, BinanceOrderSide.Close(position.Side),
                    BinanceOrderSide.Position(position.Side), size, trigger, clientId, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Checking account after uncertain target placement {ClientId}.", clientId);
            }
            targets = await FindTargetsAsync(position, ct);
        }

        if (targets.Length != 1 || targets[0].Quantity != size || targets[0].TriggerPrice != trigger)
            return false;

        position.TpClientId = targets[0].ClientAlgoId;
        position.TpOrderId = targets[0].AlgoOrderId;
        position.TpPrice = targets[0].TriggerPrice;
        position.TpStatus = targets[0].Status;
        return true;
    }

    private async Task<BinanceOpenAlgoOrder[]> FindTargetsAsync(BotPosition position, CancellationToken ct)
        => (await orders.GetOpenAlgoOrdersAsync(position.Symbol, ct)).Where(s =>
            BinanceClientOrderId.TryParse(s.ClientAlgoId, out var bot, out var role, out var id)
            && bot == BotName && role == "TP" && id == position.ShortId
            && s.OrderType == "TAKE_PROFIT_MARKET" && s.PositionSide == BinanceOrderSide.Position(position.Side)
            && s.Side == BinanceOrderSide.Close(position.Side) && s.WorkingType == "MARK_PRICE" && s.Status == "NEW").ToArray();

    private async Task MarkFlatAsync(BotPosition position, string reason, CancellationToken ct)
    {
        foreach (var stop in await FindStopsAsync(position, ct))
            if (!await safeOrders.SafeCancelAlgoAsync(position.Symbol, stop.AlgoOrderId, stop.ClientAlgoId, ct))
                throw new InvalidOperationException($"Could not cancel trailing-position stop {stop.ClientAlgoId} after close.");

        if (signals.RewardMultiple.HasValue)
            foreach (var target in await FindTargetsAsync(position, ct))
                if (!await safeOrders.SafeCancelAlgoAsync(position.Symbol, target.AlgoOrderId, target.ClientAlgoId, ct))
                    throw new InvalidOperationException($"Could not cancel target {target.ClientAlgoId} after close.");

        position.MarkClosed(reason, clock.UtcNow);
        await positions.SaveAsync(position, ct);
        if (position.ParentOrderId is not null)
            await history.RecordClosedAsync(BotName, position.ShortId, reason, ct);
    }
}

