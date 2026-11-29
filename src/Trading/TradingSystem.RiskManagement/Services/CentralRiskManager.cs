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
    IRiskAdmissionReservationStore reservations,
    IClock clock,
    ILogger<CentralRiskManager> logger)
    : ICentralRiskManager, IRiskAdmissionLifecycle
{
    private readonly CentralRiskOptions _options = options.Value;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private DateTime _equityDayUtc;
    private decimal _observedPeakEquity;

    public async Task<RiskDecision> EvaluateOpenAsync(RiskEvaluationContext ctx, CancellationToken ct)
    {
        if (!_options.Enabled)
            return RiskDecision.Allow("Central risk management is disabled.");

        if (!portfolioOptions.Value.Enabled
            || !portfolioOptions.Value.Bots.Contains(ctx.Signal.BotName, StringComparer.OrdinalIgnoreCase))
            return RiskDecision.Block("PORTFOLIO_COVERAGE_MISSING", $"The portfolio does not track '{ctx.Signal.BotName}'.");

        if (ctx.MarkPrice <= 0 || ctx.Signal.Side is not (PositionSide.Long or PositionSide.Short))
            return RiskDecision.Block("INVALID_MARK_OR_SIDE", "A positive mark price and valid side are required.");

        await _gate.WaitAsync(ct);

        try
        {
            var orderSizing = await orderSizingProvider.GetAsync(ctx.Signal.BotName, ct);
            if (orderSizing is null || orderSizing.Quantity <= 0)
                return RiskDecision.Block("ORDER_SIZE_UNKNOWN", $"No risk order size is configured for bot '{ctx.Signal.BotName}'.");

            var candidateNotional = ctx.MarkPrice * orderSizing.Quantity;
            if (candidateNotional <= 0)
                return RiskDecision.Block("INVALID_NOTIONAL", "Candidate order notional is invalid.");

            if (orderSizing.MaximumNotional is > 0 && candidateNotional > orderSizing.MaximumNotional.Value)
                return RiskDecision.Block("BOT_NOTIONAL_LIMIT", $"Candidate notional {candidateNotional:F2} exceeds bot limit {orderSizing.MaximumNotional.Value:F2}.");

            var evaluationTime = clock.UtcNow;
            portfolioSnapshotProvider.Invalidate();
            var portfolioTask = portfolioSnapshotProvider.GetSnapshotAsync(ct);
            var riskStateTask = riskStateProvider.GetAsync(evaluationTime, ct);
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

            if (snapshot.Equity <= 0)
                return RiskDecision.Block("PORTFOLIO_EQUITY_NON_POSITIVE", "Estimated portfolio equity is non-positive.");

            var dailyRealized = Math.Min(riskState.DailyRealizedPnl, snapshot.RealizedPnlToday);
            if (_options.MaximumDailyLoss > 0 && dailyRealized <= -_options.MaximumDailyLoss)
                return RiskDecision.Block("DAILY_LOSS_LIMIT", $"Daily realized PnL {dailyRealized:F2} reached the loss limit.");

            var lossIncludingOpenPositions = dailyRealized + Math.Min(snapshot.UnrealizedPnl, 0m);
            if (_options.MaximumDailyLoss > 0 && lossIncludingOpenPositions <= -_options.MaximumDailyLoss)
                return RiskDecision.Block("DAILY_MARK_TO_MARKET_LOSS_LIMIT",
                    $"Daily realized PnL plus current unrealized losses is {lossIncludingOpenPositions:F2}.");

            if (_equityDayUtc != now.Date)
            {
                _equityDayUtc = now.Date;
                _observedPeakEquity = 0m;
            }
            _observedPeakEquity = Math.Max(_observedPeakEquity, Math.Max(snapshot.PeakEquityToday, snapshot.Equity));

            var dailyDrawdownPercent = Math.Max(Drawdown(_observedPeakEquity, snapshot.Equity),
                Drawdown(riskState.DailyPeakEquity, riskState.CurrentEquity));

            if (_options.MaximumDailyDrawdownPercent > 0 && dailyDrawdownPercent >= _options.MaximumDailyDrawdownPercent)
                return RiskDecision.Block("DAILY_DRAWDOWN_LIMIT", $"Daily drawdown {dailyDrawdownPercent:F2}% reached the limit {_options.MaximumDailyDrawdownPercent:F2}%.");

            var consecutiveLosses = Math.Max(riskState.ConsecutiveLosses, snapshot.ConsecutiveLosses);
            if (_options.MaximumConsecutiveLosses > 0 && consecutiveLosses >= _options.MaximumConsecutiveLosses)
                return RiskDecision.Block("CONSECUTIVE_LOSSES_LIMIT", $"Consecutive losses {consecutiveLosses} reached the limit {_options.MaximumConsecutiveLosses}.");

            var activeReservations = reservations.GetActive(now);
            var reservedCount = activeReservations.Count;
            var botReservations = activeReservations.Where(x => x.BotName.Equals(ctx.Signal.BotName, StringComparison.OrdinalIgnoreCase)).ToArray();
            var symbolReservations = activeReservations.Where(x => x.Symbol.Equals(ctx.Signal.Symbol, StringComparison.OrdinalIgnoreCase)).ToArray();
            var reservedForBot = botReservations.Length;
            var reservedForSymbol = symbolReservations.Length;
            var reservedNotional = activeReservations.Sum(x => x.Notional);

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

            reservations.Add(new RiskAdmissionReservation(
                ctx.Signal.SignalId,
                ctx.Signal.BotName,
                ctx.Signal.Symbol,
                ctx.Signal.Side,
                orderSizing.Quantity,
                candidateNotional,
                now.AddSeconds(_options.AdmissionReservationSeconds)));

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

    private static decimal Drawdown(decimal peak, decimal equity)
        => peak > 0 ? Math.Max(peak - equity, 0m) / peak * 100m : 0m;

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

            if (reservations.RemoveBySignalId(signalId))
                logger.LogInformation("Risk admission reservation completed. SignalId = {SignalId}, ExecutionSucceeded = {ExecutionSucceeded}", signalId, executionSucceeded);
        }
        finally
        {
            _gate.Release();
        }
    }
}
