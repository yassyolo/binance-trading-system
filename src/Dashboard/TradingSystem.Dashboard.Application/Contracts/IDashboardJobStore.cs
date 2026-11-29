using TradingSystem.Dashboard.Application.Models.Backtesting;
using TradingSystem.Dashboard.Application.Models.Jobs;

namespace TradingSystem.Dashboard.Application.Contracts;

public interface IDashboardJobStore
{
    Task<JobAcceptedDto> EnqueueBacktestAsync(BacktestRequest request, string user, CancellationToken ct);
    
}
