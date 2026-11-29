using StrategyService.Bots.Common.Trailing;
using TradingSystem.Application.Risk.Models;
using TradingSystem.Application.Strategies.Contracts;
using TradingSystem.Application.Time;
using TradingSystem.Binance.Exchange;
using TradingSystem.Binance.Orders.Contracts;
using TradingSystem.RiskManagement.Contracts;
using TradingSystem.RiskManagement.Models;

namespace StrategyService.Reliability;

public sealed class BotEntryStopRiskSource(
    IEnumerable<ITradingStrategy> strategies,
    BinanceExchangeInfoService exchangeInfo,
    IBinanceFuturesOrderClient orders,
    IClock clock) : IEntryStopRiskSource
{
    public async Task<EntryStopRisk?> GetAsync(RiskEvaluationContext context, CancellationToken ct)
    {
        var signal = context.Signal;
        var plan = await GetTrailingPlanAsync(context, ct);

        if (plan is null || plan.StopDistance <= 0)
            return null;

        var filtersTask = exchangeInfo.GetFiltersAsync(signal.Symbol, ct);
        var leverageTask = orders.GetSymbolLeverageAsync(signal.Symbol, ct);
        await Task.WhenAll(filtersTask, leverageTask);
        var filters = await filtersTask;
        var leverage = await leverageTask;
        if (filters.TickSize <= 0 || leverage is < 1 or > 125)
            return null;

        // Budget for adverse tick rounding on either side.
        return plan with { StopDistance = plan.StopDistance + filters.TickSize, ExchangeLeverage = leverage };
    }

    private async Task<EntryStopRisk?> GetTrailingPlanAsync(RiskEvaluationContext context, CancellationToken ct)
    {
        var signal = context.Signal;
        var strategy = strategies.OfType<HourlyTrailingSignals>()
            .FirstOrDefault(s => s.BotName.Equals(signal.BotName, StringComparison.OrdinalIgnoreCase)
                && s.Symbol.Equals(signal.Symbol, StringComparison.OrdinalIgnoreCase)
                && s.SignalSource == signal.Source);
        if (strategy is null)
            return null;

        var (_, entry) = await strategy.ReadHourAsync(ct);
        return entry is not null && entry.Side == signal.Side && clock.UtcNow - entry.End <= TimeSpan.FromMinutes(1)
            ? new(entry.StopDistance)
            : null;
    }
}
