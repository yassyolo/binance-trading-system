using Microsoft.Extensions.Options;
using StrategyService.Services;
using TradingSystem.Reconciliation.Configuration;
using TradingSystem.Reconciliation.Services;
using TradingSystem.Reconciliation.Models.Enums;
using TradingSystem.Prometheus.PrometheusMetrics;

namespace StrategyService.Reliability;

public sealed class ReconciliationWorker(
    IOptions<ReconciliationOptions> options,
    PositionReconciliationService positionReconciliationService,
    TelegramOperationalAlerts alerts,
    TradingMetrics metrics,
    ILogger<ReconciliationWorker> logger) 
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (!options.Value.Enabled)
            return;

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(5, options.Value.IntervalSeconds)));

        do
        {
            try
            {
                var result = await positionReconciliationService.RunAsync(ct);

                logger.LogInformation("Reconciliation completed. Findings = {Findings}, Healed = {Healed}", result.Findings.Count, result.HealedCount);
                metrics.ReconciliationCriticalFindings.Set(result.Findings.Count(f => f.Severity == ReconciliationSeverity.Critical));
                metrics.ReconciliationAutoHealed.Inc(result.HealedCount);
                await alerts.ReconciliationAsync(result, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                metrics.ReconciliationCriticalFindings.Set(double.NaN);
                metrics.ProcessingFailures.WithLabels("reconciliation", "-", ex.GetType().Name).Inc();
                logger.LogError(ex, "Reconciliation cycle failed.");
                await alerts.ReconciliationFailedAsync(ct);
            }
        }
        while (await timer.WaitForNextTickAsync(ct));
    }
}
