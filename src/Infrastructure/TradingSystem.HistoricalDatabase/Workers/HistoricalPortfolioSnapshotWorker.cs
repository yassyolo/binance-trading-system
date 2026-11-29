using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TradingSystem.HistoricalDatabase.Configuration;
using TradingSystem.HistoricalDatabase.EventStore;
using TradingSystem.HistoricalDatabase.Models;
using TradingSystem.HistoricalDatabase.Models.Enums;
using TradingSystem.Observability.Environment;
using TradingSystem.PortfolioManagement.Provider;

namespace TradingSystem.HistoricalDatabase.Workers;

public sealed class HistoricalPortfolioSnapshotWorker(
    IPortfolioSnapshotProvider portfolioProvider,
    IHistoricalEventStore historicalEventStore,
    ITradingEnvironmentProvider environment,
    IOptions<HistoricalDatabaseOptions> options,
    ILogger<HistoricalPortfolioSnapshotWorker> logger)
    : BackgroundService
{
    private readonly HistoricalDatabaseOptions _options = options.Value;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (!_options.Enabled)
            return;

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(_options.PortfolioSnapshotIntervalSeconds));

        do
        {
            try
            {
                var snapshot = await portfolioProvider.GetSnapshotAsync(ct);
                
                await historicalEventStore.AppendAsync(new HistoricalEvent(
                    Guid.NewGuid(),
                    HistoricalEventType.PortfolioSnapshot,
                    snapshot.GeneratedAtUtc,
                    environment.EnvironmentName,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    "SNAPSHOT",
                    null,
                    null,
                    snapshot.RealizedPnlToday,
                    null,
                    new Dictionary<string, object?>
                    {
                        ["starting_equity"] = snapshot.StartingEquity,
                        ["equity"] = snapshot.Equity,
                        ["peak_equity"] = snapshot.PeakEquityToday,
                        ["unrealized_pnl"] = snapshot.UnrealizedPnl,
                        ["daily_drawdown"] = snapshot.DailyDrawdown,
                        ["daily_drawdown_percent"] = snapshot.DailyDrawdownPercent,
                        ["open_positions"] = snapshot.OpenPositions,
                        ["gross_notional"] = snapshot.GrossNotional,
                        ["net_notional"] = snapshot.NetNotional,
                        ["estimated_initial_margin"] = snapshot.EstimatedInitialMargin,
                        ["available_margin"] = snapshot.AvailableMargin,
                        ["exchange_initial_margin"] = snapshot.ExchangeInitialMargin,
                        ["open_order_initial_margin"] = snapshot.OpenOrderInitialMargin,
                        ["account_observed_at_utc"] = snapshot.AccountObservedAtUtc,
                        ["symbols"] = snapshot.Symbols,
                        ["bots"] = snapshot.Bots
                    }), ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Historical portfolioProvider snapshot failed.");
            }
        }
        while (await timer.WaitForNextTickAsync(ct));
    }
}