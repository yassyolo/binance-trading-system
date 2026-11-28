using TradingSystem.Dashboard.Contracts.Models.Backtesting;
using TradingSystem.Dashboard.Contracts.Models.Jobs;

namespace TradingSystem.Dashboard.Application.Contracts;

public interface IDashboardJobStore
{
    Task<JobAcceptedDto> EnqueueBacktestAsync(BacktestRequest request, string user, CancellationToken ct);
    
}
