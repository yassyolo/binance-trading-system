using TradingSystem.Application.Engine.Contracts;
using TradingSystem.Application.Execution.Models;
using TradingSystem.Application.Positions.Contracts;
using TradingSystem.Application.Strategies;
using TradingSystem.Application.Strategies.Models;
using TradingSystem.Domain.Signals;
using TradingSystem.Prometheus.PrometheusMetrics;

namespace StrategyService.Services;

public sealed class TradingEngineHistoryNotifier(
    TelegramTradingEngineNotifier telegramNotifier,
    TradingStrategyRegistry strategyRegistry,
    IPositionStore positionStore,
    TradingMetrics metrics,
    LivePositionLifecycleRecorder lifecycleRecorder)
    : ITradingEngineNotifier
{
    public Task DecisionMadeAsync(TradeSignal signal, decimal markPrice, StrategyDecision decision, CancellationToken ct)
    {
        var decisionName = decision.ShouldOpen ? "Open" : "Block";
        metrics.SignalsReceived.WithLabels(signal.BotName, signal.Symbol, signal.Side.ToString(), signal.Source ?? "unknown").Inc();
        metrics.Decisions.WithLabels(signal.BotName, signal.Symbol, signal.Side.ToString(), decisionName).Inc();
        return telegramNotifier.DecisionMadeAsync(signal, markPrice, decision, ct);
    }

    public async Task ExecutionCompletedAsync(TradeSignal signal, TradeExecutionResult result, CancellationToken ct)
    {
        metrics.Executions.WithLabels(signal.BotName, signal.Symbol, signal.Side.ToString(), result.Succeeded ? "success" : "failure").Inc();

        if (result.Succeeded && !string.IsNullOrWhiteSpace(result.ShortId))
        {
            var position = await positionStore.GetAsync(signal.BotName, result.ShortId, ct);
            if (position is not null)
            {
                var strategy = strategyRegistry.GetRequired(signal.BotName);
                await lifecycleRecorder.RecordOpenedAsync(position, signal.SignalId, strategy.Metadata.Version, ct);
            }
        }

        await telegramNotifier.ExecutionCompletedAsync(signal, result, ct);
    }

    public Task ProcessingFailedAsync(TradeSignal signal, Exception exception, CancellationToken ct)
    {
        metrics.ProcessingFailures.WithLabels("trading_engine", signal.BotName, exception.GetType().Name).Inc();
        return telegramNotifier.ProcessingFailedAsync(signal, exception, ct);
    }
}
