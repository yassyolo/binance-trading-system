using Microsoft.Extensions.Options;
using StrategyService.Bots.Bot8011.Configuration;
using StrategyService.Bots.Bot8015.Configuration;
using StrategyService.Bots.Bot8016;
using StrategyService.Bots.Bot8016.Configuration;
using StrategyService.Bots.Common.Trailing;
using TradingSystem.Application.Risk.Models;
using TradingSystem.Application.Strategies.Contracts;
using TradingSystem.Application.Time;
using TradingSystem.Binance.Exchange;
using TradingSystem.Binance.Orders.Contracts;
using TradingSystem.Domain.Enums;
using TradingSystem.RiskManagement.Contracts;
using TradingSystem.RiskManagement.Models;

namespace StrategyService.Reliability;

public sealed class BotEntryStopRiskSource(
    IOptions<Bot8011Options> bot11,
    IOptions<Bot8015Options> bot15,
    IOptions<Bot8016Options> bot16,
    Bot8016SignalContextStore bot16Signals,
    IEnumerable<ITradingStrategy> strategies,
    BinanceExchangeInfoService exchangeInfo,
    IBinanceFuturesOrderClient orders,
    IClock clock) : IEntryStopRiskSource
{
    public async Task<EntryStopRisk?> GetAsync(RiskEvaluationContext context, CancellationToken ct)
    {
        var signal = context.Signal;
        var plan = signal.BotName.ToUpperInvariant() switch
        {
            "BOT8011" => new EntryStopRisk(bot11.Value.InitialStopLossDistance, bot11.Value.Quantity),
            "BOT8015" => new EntryStopRisk(bot15.Value.InitialStopLoss, bot15.Value.Quantity),
            "BOT8016" => GetBot16Plan(context),
            _ => await GetTrailingPlanAsync(context, ct)
        };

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

    private EntryStopRisk? GetBot16Plan(RiskEvaluationContext context)
    {
        var signal = context.Signal;
        if (!bot16Signals.TryGet(signal.SignalId, out var entry) || entry.Side != signal.Side)
            return null;
        var isLong = signal.Side == PositionSide.Long;
        var stop = isLong ? entry.Candle.Low : entry.Candle.High;
        var distance = stop <= 0 ? bot16.Value.InitialStopLossFallback
            : isLong ? context.MarkPrice - stop : stop - context.MarkPrice;
        return new(distance, bot16.Value.Quantity);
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
