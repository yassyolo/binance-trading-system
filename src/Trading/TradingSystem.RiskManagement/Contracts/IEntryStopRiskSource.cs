using TradingSystem.Application.Risk.Models;
using TradingSystem.RiskManagement.Models;

namespace TradingSystem.RiskManagement.Contracts;

public interface IEntryStopRiskSource
{
    Task<EntryStopRisk?> GetAsync(RiskEvaluationContext context, CancellationToken ct);
}
