namespace StrategyService.Bots.Bot8012.Compression;

public sealed class Bot8012CompressionWorker(
    Bot8012CompressionExecutor executor,
    ILogger<Bot8012CompressionWorker> logger) : BackgroundService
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
                logger.LogError(ex, "BOT8012 compression reconciliation failed. The worker will retry.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
