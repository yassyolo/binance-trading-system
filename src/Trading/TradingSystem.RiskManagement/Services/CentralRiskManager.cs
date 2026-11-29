using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TradingSystem.Application.Risk.Contracts;
using TradingSystem.Application.Risk.Models;
using TradingSystem.Application.Time;
using TradingSystem.Domain.Enums;
using TradingSystem.PortfolioManagement.Configuration;
using TradingSystem.PortfolioManagement.Provider;
using TradingSystem.RiskManagement.Configuration;
using TradingSystem.RiskManagement.Contracts;
using TradingSystem.RiskManagement.Models;

namespace TradingSystem.RiskManagement.Services;

public sealed class CentralRiskManager(
    IOptions<CentralRiskOptions> options,
    IOptions<PortfolioOptions> portfolioOptions,
    IPortfolioSnapshotProvider portfolioSnapshotProvider,
    IRiskOrderSizingProvider orderSizingProvider,
    IRiskStateProvider riskStateProvider,
    IPortfolioAccountSource accountSource,
    IEntryStopRiskSource entryStopSource,
    IRiskAdmissionReservationStore reservations,
    IClock clock,
    ILogger<CentralRiskManager> logger)
    : ICentralRiskManager, IRiskAdmissionLifecycle
{
    private readonly CentralRiskOptions _options = options.Value;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<RiskDecision> EvaluateOpenAsync(RiskEvaluationContext ctx, CancellationToken ct)
    {
        if (!_options.Enabled)
            return RiskDecision.Allow("Central risk management is disabled.");

        if (!portfolioOptions.Value.Enabled
            || !portfolioOptions.Value.Bots.Contains(ctx.Signal.BotName, StringComparer.OrdinalIgnoreCase))
            return RiskDecision.Block("PORTFOLIO_COVERAGE_MISSING", $"The portfolio does not track '{ctx.Signal.BotName}'.");

        if (ctx.MarkPrice <= 0 || ctx.Signal.Side is not (PositionSide.Long or PositionSide.Short))
            return RiskDecision.Block("INVALID_MARK_OR_SIDE", "A positive mark price and valid side are required.");

        if (!string.Equals(ctx.Environment, accountSource.EnvironmentName, StringComparison.OrdinalIgnoreCase))
            return RiskDecision.Block("ACCOUNT_ENVIRONMENT_MISMATCH", "Signal and Binance portfolio must use the same environment.");

        await _gate.WaitAsync(ct);
        try
        {
            await using var admission = await reservations.AcquireAsync(wait: false, ct);
            if (admission is null)
                return RiskDecision.Block("ADMISSION_BUSY", "Another process is evaluating risk for this account.");

            var orderSizing = await orderSizingProvider.GetAsync(ctx.Signal.BotName, ct);
            if (orderSizing is null || orderSizing.Quantity <= 0 || orderSizing.Leverage is < 1 or > 125)
                return RiskDecision.Block("ORDER_SIZE_UNKNOWN", $"No risk order size is configured for bot '{ctx.Signal.BotName}'.");

            var stop = await entryStopSource.GetAsync(ctx, ct);
            if (stop is null || stop.StopDistance <= 0 || stop.ExchangeLeverage is < 1 or > 125 ||
                (ctx.Signal.Side == PositionSide.Long && stop.StopDistance >= ctx.MarkPrice))
                return RiskDecision.Block("ENTRY_STOP_UNKNOWN", "A valid protective stop is required before opening a position.");

            var quantity = Math.Max(orderSizing.Quantity, stop.ExecutorQuantity ?? 0m);
            var candidateNotional = ctx.MarkPrice * quantity;
            if (candidateNotional <= 0)
                return RiskDecision.Block("INVALID_NOTIONAL", "Candidate order notional is invalid.");

            if (orderSizing.MaximumNotional is > 0 && candidateNotional > orderSizing.MaximumNotional.Value)
                return RiskDecision.Block("BOT_NOTIONAL_LIMIT", $"Candidate notional {candidateNotional:F2} exceeds bot limit {orderSizing.MaximumNotional.Value:F2}.");

            var evaluationTime = clock.UtcNow;
            portfolioSnapshotProvider.Invalidate();
            var portfolioTask = portfolioSnapshotProvider.GetSnapshotAsync(ct);
            var riskStateTask = riskStateProvider.GetAsync(accountSource.EnvironmentName, evaluationTime, ct);
            try
            {
                await Task.WhenAll(portfolioTask, riskStateTask);
            }
            catch (InvalidOperationException) when (riskStateTask.IsCompletedSuccessfully && riskStateTask.Result.HasIncompleteSettledPnl)
            {
                return RiskDecision.Block("INCOMPLETE_SETTLED_PNL", "One or more closed positions have incomplete realized PnL.");
            }
            var snapshot = await portfolioTask;
            var riskState = await riskStateTask;
            var now = clock.UtcNow;
            if (snapshot.GeneratedAtUtc.Date != evaluationTime.Date || now.Date != evaluationTime.Date)
                return RiskDecision.Block("RISK_WINDOW_CHANGED", "UTC day changed during risk evaluation.");

            if (riskState.HasIncompleteSettledPnl)
                return RiskDecision.Block("INCOMPLETE_SETTLED_PNL", "One or more closed positions have incomplete realized PnL.");

            if (_options.BlockWhenReconciliationHasCriticalFindings && riskState.HasCriticalReconciliationFindings)
                return RiskDecision.Block("CRITICAL_RECONCILIATION", "Critical unresolved reconciliation findings exist.");

            if (snapshot.PendingEntries > 0)
                return RiskDecision.Block("UNRESOLVED_ENTRY", "The portfolio contains an unresolved exchange entry.");

            if (snapshot.Equity <= 0)
                return RiskDecision.Block("PORTFOLIO_EQUITY_NON_POSITIVE", "Binance portfolio equity is non-positive.");

            var dailyRealized = Math.Min(riskState.DailyRealizedPnl, snapshot.RealizedPnlToday);
            if (_options.MaximumDailyLoss > 0 && dailyRealized <= -_options.MaximumDailyLoss)
                return RiskDecision.Block("DAILY_LOSS_LIMIT", $"Daily realized PnL {dailyRealized:F2} reached the loss limit.");

            var lossIncludingOpenPositions = dailyRealized + Math.Min(snapshot.UnrealizedPnl, 0m);
            if (_options.MaximumDailyLoss > 0 && lossIncludingOpenPositions <= -_options.MaximumDailyLoss)
                return RiskDecision.Block("DAILY_MARK_TO_MARKET_LOSS_LIMIT",
                    $"Daily realized PnL plus current unrealized losses is {lossIncludingOpenPositions:F2}.");

            var dailyDrawdownPercent = snapshot.DailyDrawdownPercent;

            if (_options.MaximumDailyDrawdownPercent > 0 && dailyDrawdownPercent >= _options.MaximumDailyDrawdownPercent)
                return RiskDecision.Block("DAILY_DRAWDOWN_LIMIT", $"Daily drawdown {dailyDrawdownPercent:F2}% reached the limit {_options.MaximumDailyDrawdownPercent:F2}%.");

            var consecutiveLosses = Math.Max(riskState.ConsecutiveLosses, snapshot.ConsecutiveLosses);
            if (_options.MaximumConsecutiveLosses > 0 && consecutiveLosses >= _options.MaximumConsecutiveLosses)
                return RiskDecision.Block("CONSECUTIVE_LOSSES_LIMIT", $"Consecutive losses {consecutiveLosses} reached the limit {_options.MaximumConsecutiveLosses}.");

            var activeReservations = await reservations.GetActiveAsync(now, ct);
            var reservedCount = activeReservations.Count;
            var botReservations = activeReservations.Where(x => x.BotName.Equals(ctx.Signal.BotName, StringComparison.OrdinalIgnoreCase)).ToArray();
            var symbolReservations = activeReservations.Where(x => x.Symbol.Equals(ctx.Signal.Symbol, StringComparison.OrdinalIgnoreCase)).ToArray();
            var reservedForBot = botReservations.Length;
            var reservedForSymbol = symbolReservations.Length;
            var reservedNotional = activeReservations.Sum(x => x.Notional);
            var costRate = _options.RoundTripCostBasisPoints / 10_000m;
            var leverage = Math.Min(orderSizing.Leverage, stop.ExchangeLeverage);
            var requiredMargin = candidateNotional / leverage + candidateNotional * costRate;
            if (snapshot.OpenOrderInitialMargin > 0 && reservedCount == 0)
                return RiskDecision.Block("UNTRACKED_OPEN_ORDER_MARGIN", "Binance reports margin held by open orders without active risk reservations.");
            if (requiredMargin + activeReservations.Sum(x => x.RequiredMargin) > snapshot.AvailableMargin)
                return RiskDecision.Block("INSUFFICIENT_AVAILABLE_MARGIN", "Binance free margin does not cover the candidate and reserved entries.");

            var highestStopReference = ctx.MarkPrice + (ctx.Signal.Side == PositionSide.Short ? stop.StopDistance : 0m);
            var candidateStopRisk = quantity * (stop.StopDistance + highestStopReference * costRate);
            if (candidateStopRisk > snapshot.Equity * _options.MaximumTradeStopRiskPercent / 100m)
                return RiskDecision.Block("TRADE_STOP_RISK_LIMIT", $"Estimated loss to stop for the candidate is {candidateStopRisk:F2}.");

            var openStopRisk = 0m;
            foreach (var position in snapshot.Positions)
            {
                if (position.ProtectiveStopPrice is not > 0)
                    return RiskDecision.Block("UNVERIFIED_OPEN_STOP",
                        $"No full-quantity Binance stop was confirmed for '{position.BotName}/{position.PositionId}'.");

                var distance = Math.Abs(position.MarkPrice - position.ProtectiveStopPrice.Value);
                openStopRisk += position.Quantity * (distance + Math.Max(position.MarkPrice, position.ProtectiveStopPrice.Value) * costRate);
            }

            var projectedStopRisk = openStopRisk + candidateStopRisk + activeReservations.Sum(x => x.StopRisk);
            if (projectedStopRisk > snapshot.Equity * _options.MaximumPortfolioStopRiskPercent / 100m)
                return RiskDecision.Block("PORTFOLIO_STOP_RISK_LIMIT", $"Estimated gross portfolio loss to stops is {projectedStopRisk:F2}.");

            if (snapshot.OpenPositions + reservedCount >= _options.MaximumOpenPositions)
                return RiskDecision.Block("MAX_OPEN_POSITIONS", $"Maximum total open positions reached. Current = {snapshot.OpenPositions}, Reserved = {reservedCount}, Limit = {_options.MaximumOpenPositions}.");

            var bot = snapshot.Bots.FirstOrDefault(x => x.BotName.Equals(ctx.Signal.BotName, StringComparison.OrdinalIgnoreCase));
            var botPositions = bot?.OpenPositions ?? 0;
            if (botPositions + reservedForBot >= _options.MaximumOpenPositionsPerBot)
                return RiskDecision.Block("MAX_OPEN_POSITIONS_PER_BOT", $"Maximum positions for '{ctx.Signal.BotName}' reached. Current = {botPositions}, Reserved = {reservedForBot}, Limit = {_options.MaximumOpenPositionsPerBot}.");

            var symbol = snapshot.Symbols.FirstOrDefault(x => x.Symbol.Equals(ctx.Signal.Symbol, StringComparison.OrdinalIgnoreCase));
            var symbolPositions = symbol?.OpenPositions ?? 0;
            if (symbolPositions + reservedForSymbol >= _options.MaximumOpenPositionsPerSymbol)
                return RiskDecision.Block("MAX_OPEN_POSITIONS_PER_SYMBOL", $"Maximum positions for '{ctx.Signal.Symbol}' reached. Current = {symbolPositions}, Reserved = {reservedForSymbol}, Limit = {_options.MaximumOpenPositionsPerSymbol}.");

            var projectedBotNotional = (bot?.GrossNotional ?? 0m) + botReservations.Sum(x => x.Notional) + candidateNotional;
            if (_options.MaximumGrossNotionalPerBot > 0 && projectedBotNotional > _options.MaximumGrossNotionalPerBot)
                return RiskDecision.Block("MAX_GROSS_NOTIONAL_PER_BOT", $"Projected bot gross notional is {projectedBotNotional:F2}.");

            var projectedSymbolNotional = (symbol?.GrossNotional ?? 0m) + symbolReservations.Sum(x => x.Notional) + candidateNotional;
            if (_options.MaximumGrossNotionalPerSymbol > 0 && projectedSymbolNotional > _options.MaximumGrossNotionalPerSymbol)
                return RiskDecision.Block("MAX_GROSS_NOTIONAL_PER_SYMBOL", $"Projected symbol gross notional is {projectedSymbolNotional:F2}.");

            if (_options.MaximumAbsoluteNetNotionalPerSymbol > 0)
            {
                var netWithCandidate = (symbol?.NetNotional ?? 0m)
                    + (ctx.Signal.Side == PositionSide.Long ? candidateNotional : -candidateNotional);
                // Either side's pending orders can fill first. Opposite reservations cannot cancel each other for admission.
                var upper = netWithCandidate + symbolReservations.Where(x => x.Side == PositionSide.Long).Sum(x => x.Notional);
                var lower = netWithCandidate - symbolReservations.Where(x => x.Side == PositionSide.Short).Sum(x => x.Notional);
                var worstAbsoluteNet = Math.Max(Math.Abs(upper), Math.Abs(lower));
                if (worstAbsoluteNet > _options.MaximumAbsoluteNetNotionalPerSymbol)
                    return RiskDecision.Block("MAX_NET_NOTIONAL_PER_SYMBOL", $"Projected worst-case net notional is {worstAbsoluteNet:F2}.");
            }

            var projectedTotalNotional = snapshot.GrossNotional + reservedNotional + candidateNotional;
            if (projectedTotalNotional > _options.MaximumEstimatedNotional)
                return RiskDecision.Block("MAX_ESTIMATED_NOTIONAL", $"Projected gross notional {projectedTotalNotional:F2} exceeds {_options.MaximumEstimatedNotional:F2}.");

            now = clock.UtcNow;
            if (snapshot.AccountObservedAtUtc.Date != now.Date || now < snapshot.AccountObservedAtUtc ||
                now - snapshot.AccountObservedAtUtc > TimeSpan.FromSeconds(portfolioOptions.Value.MaximumAccountSnapshotAgeSeconds))
                return RiskDecision.Block("STALE_BINANCE_ACCOUNT", "The Binance account snapshot expired during admission.");

            await reservations.AddAsync(new RiskAdmissionReservation(
                ctx.Signal.SignalId,
                ctx.Signal.BotName,
                ctx.Signal.Symbol,
                ctx.Signal.Side,
                quantity,
                candidateNotional,
                now.AddSeconds(_options.AdmissionReservationSeconds),
                requiredMargin,
                candidateStopRisk), ct);

            logger.LogInformation("Risk admission allowed. SignalId = {SignalId}, Bot = {Bot}, Symbol = {Symbol}, Side = {Side}, CandidateNotional = {Notional}, OpenPositions = {OpenPositions}, ProjectedGross = {ProjectedGross}",
                ctx.Signal.SignalId,
                ctx.Signal.BotName,
                ctx.Signal.Symbol,
                ctx.Signal.Side,
                candidateNotional,
                snapshot.OpenPositions,
                projectedTotalNotional);

            return RiskDecision.Allow($"Risk checks passed. Candidate notional = {candidateNotional:F2}, projected gross = {projectedTotalNotional:F2}.");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Risk admission could not be evaluated for {BotName} {Symbol}.", ctx.Signal.BotName, ctx.Signal.Symbol);
            return RiskDecision.Block("RISK_DATA_UNAVAILABLE", "Required portfolio or risk data was unavailable.");
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task CompleteAsync(string signalId, bool executionSucceeded, bool executionAttempted, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(signalId))
            return;

        await _gate.WaitAsync(ct);
        
        try
        {
            if (executionAttempted)
                portfolioSnapshotProvider.Invalidate();

            if (executionAttempted && !executionSucceeded)
            {
                logger.LogWarning("Keeping risk reservation after an unconfirmed execution. SignalId = {SignalId}", signalId);
                return;
            }

            await using var admission = await reservations.AcquireAsync(wait: true, ct);
            if (await reservations.RemoveBySignalIdAsync(signalId, ct))
                logger.LogInformation("Risk admission reservation completed. SignalId = {SignalId}, ExecutionSucceeded = {ExecutionSucceeded}", signalId, executionSucceeded);
        }
        finally
        {
            _gate.Release();
        }
    }
}
