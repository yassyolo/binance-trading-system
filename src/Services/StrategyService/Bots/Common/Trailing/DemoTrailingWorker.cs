using TradingSystem.Application.Execution.Contracts;
using TradingSystem.Application.Orders;

namespace StrategyService.Bots.Common.Trailing;

internal sealed class DemoTrailingWorker<TSignals, TLegacyExecutor, TLegacyEvents>(
    DemoTrailingExecutor<TSignals, TLegacyExecutor, TLegacyEvents> executor,
    ILogger<DemoTrailingWorker<TSignals, TLegacyExecutor, TLegacyEvents>> logger) : BackgroundService
    where TSignals : HourlyTrailingSignals
    where TLegacyExecutor : class, IBotTradeExecutor
    where TLegacyEvents : class, IBotOrderEventHandler
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10));

        do
        {
            try
            {
                await executor.MaintainAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Trailing reconciliation failed for {BotName}. The worker will retry.", executor.BotName);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
