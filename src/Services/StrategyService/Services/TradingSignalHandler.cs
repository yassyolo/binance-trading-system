using TradingSystem.Application.Engine;
using TradingSystem.Application.Engine.Models;
using TradingSystem.Application.Execution.Contracts;
using TradingSystem.Application.Execution.Models;
using TradingSystem.Application.Strategies;
using TradingSystem.BotRuntime.Configuration.Contracts;
using TradingSystem.Domain.Signals;
using TradingSystem.Observability.Environment;
using TradingSystem.Observability.History.Models;
using TradingSystem.Observability.Pipeline;
using TradingSystem.Prometheus.PrometheusMetrics;

namespace StrategyService.Services;

public sealed class TradingSignalHandler(
    TradingEngine engine,
    TradingStrategyRegistry strategyRegistry,
    ITradingPipelineRecorder tradingHistory,
    ITradingEnvironmentProvider environment,
    IBotRuntimeConfigurationProvider configurations,
    ITradingSignalContextAccessor signalContext,
    TelegramTradingEngineNotifier telegramNotifier,
    TradingMetrics metrics,
    ILogger<TradingSignalHandler> logger)
    : ITradingSignalHandler
{
    public async Task<bool> HandleAsync(TradeSignal signal, CancellationToken ct)
    {
        var strategyVersion = ResolveStrategyVersion(signal.BotName);
        
        await TryRecordSignalAsync(signal, strategyVersion, ct);
        
        using var contextScope = signalContext.Push(new TradingSignalExecutionContext(signal.SignalId, strategyVersion, signal.Source));
        
        TradingEngineResult result;

        try 
        { 
            result = await engine.ProcessSignalAsync(signal, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) 
        {
            throw;
        }
        catch (Exception ex)
        {
            await TryRecordDecisionAsync(
                signal, 
                strategyVersion, 
                "Failed", 
                ex.Message,
                new Dictionary<string, object?> { ["exceptionType"] = ex.GetType().FullName }, 
                ct);
           
            logger.LogError(ex, "Signal handler failed. Id = {Id} Bot = {Bot}", signal.SignalId, signal.BotName);

            if (IsTransientInfrastructureFailure(ex))
                throw;

            return false;
        }

        var finalDecision = ResolveFinalDecision(result);
        if (finalDecision == "Block" && result.Reason?.StartsWith("RISK_BLOCKED [", StringComparison.Ordinal) == true)
            metrics.RiskBlocks.Inc();
        
        await TryRecordDecisionAsync(
            signal, 
            strategyVersion, 
            finalDecision, 
            result.Reason,
            new Dictionary<string, object?>
            {
                ["succeeded"] = result.Succeeded,
                ["openedPosition"] = result.OpenedPosition,
                ["duplicate"] = result.Duplicate,
                ["shortId"] = result.ShortId
            }, ct);

        await TryNotifyFinalOutcomeAsync(signal, finalDecision, result.Reason, ct);

        logger.LogInformation("Signal processed. Id = {Id} Bot = {Bot} Opened = {Opened} Duplicate = {Duplicate} Reason = {Reason}", signal.SignalId, signal.BotName, result.OpenedPosition, result.Duplicate, result.Reason);

        return result.Succeeded;
    }

    private async Task TryNotifyFinalOutcomeAsync(TradeSignal signal, string finalDecision, string? reason, CancellationToken ct)
    {
        try 
        { 
            await telegramNotifier.FinalOutcomeAsync(signal, finalDecision, reason, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) 
        { 
            throw; 
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Final Telegram outcome notification failed. SignalId = {SignalId}", signal.SignalId);
        }
    }

    private async Task TryRecordSignalAsync(TradeSignal signal, string strategyVersion, CancellationToken ct)
    {
        try
        {
            var metadata = signal.Metadata.ToDictionary(x => x.Key, x => (object?)x.Value, StringComparer.OrdinalIgnoreCase);
            metadata["receivedAtUtc"] = DateTime.UtcNow;
           
            await tradingHistory.RecordSignalAsync(new SignalHistoryRecord(
                SignalId: signal.SignalId,
                BotName: signal.BotName,
                StrategyVersion: strategyVersion,
                Symbol: signal.Symbol,
                Side: signal.Side.ToString(),
                Source: signal.Source,
                Environment: await ResolveEnvironmentAsync(signal.BotName, ct),
                SignalTimeUtc: signal.GeneratedAtUtc,
                ReferencePrice: signal.SuggestedPrice,
                CandleOpenTimeUtc: null,
                Interval: null,
                Reason: null,
                RawPayload: signal.RawPayload,
                Metadata: metadata), ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) 
        { 
            throw; 
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Signal tradingHistory could not be recorded. SignalId = {SignalId}", signal.SignalId);
        }
    }

    private async Task TryRecordDecisionAsync(
        TradeSignal signal, 
        string strategyVersion, 
        string decision, 
        string? reason,
        IReadOnlyDictionary<string, object?>? metadata, 
        CancellationToken ct)
    {
        try
        {
            await tradingHistory.RecordDecisionAsync(new DecisionHistoryRecord(
                SignalId: signal.SignalId,
                BotName: signal.BotName,
                StrategyVersion: strategyVersion,
                Symbol: signal.Symbol,
                Side: signal.Side.ToString(),
                Decision: decision,
                Reason: reason,
                Environment: await ResolveEnvironmentAsync(signal.BotName, ct),
                DecidedAtUtc: DateTime.UtcNow,
                MarkPrice: null,
                Parameters: null,
                Metadata: metadata), ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) 
        { 
            throw; 
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Final signal decision could not be recorded. SignalId = {SignalId}", signal.SignalId);
        }
    }

    private async Task<string> ResolveEnvironmentAsync(string botName, CancellationToken ct)
    {
        var config = await configurations.GetAsync(botName, ct);

        return config is not null && !string.IsNullOrWhiteSpace(config.Environment)
            ? config.Environment.Trim()
            : environment.EnvironmentName;
    }

    private static bool IsTransientInfrastructureFailure(Exception ex)
    {
        for (var current = ex; current is not null; current = current.InnerException)
        {
            if (current is TimeoutException)
                return true;

            var typeName = current.GetType().FullName ?? current.GetType().Name;
            if (typeName.StartsWith("Npgsql.", StringComparison.Ordinal) 
                || typeName.StartsWith("StackExchange.Redis.", StringComparison.Ordinal))
                return true;

            if (current.Message.Contains("EventStore remained unavailable", StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private string ResolveStrategyVersion(string botName)
    {
        try 
        { 
            return strategyRegistry.GetRequired(botName).Metadata.Version;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Strategy version could not be resolved for bot {Bot}. History will use 'unknown'.", botName);
           
            return "unknown";
        }
    }

    private static string ResolveFinalDecision(TradingEngineResult result)
    {
        if (result.Duplicate) 
            return "Duplicate";
       
        if (result.OpenedPosition) 
            return "Open";
       
        if (IsTimestampRejection(result.Reason))
            return "Rejected";
       
        if (result.Succeeded) 
            return "Block";
       
        return "Failed";
    }

    private static bool IsTimestampRejection(string? reason)
        => reason?.Contains("Signal is stale", StringComparison.OrdinalIgnoreCase) == true ||
           reason?.Contains("Signal timestamp is in the future", StringComparison.OrdinalIgnoreCase) == true;
}
