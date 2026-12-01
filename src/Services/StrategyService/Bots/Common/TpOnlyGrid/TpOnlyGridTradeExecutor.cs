using TradingSystem.Application.Execution.Contracts;
using TradingSystem.Application.Execution.Models;
using TradingSystem.Application.Positions.Contracts;
using TradingSystem.Application.Time;
using TradingSystem.Binance.Execution;
using TradingSystem.BotRuntime.Configuration.Contracts;
using TradingSystem.Domain.Enums;
using TradingSystem.Domain.MarketData;

namespace StrategyService.Bots.Common.TpOnlyGrid;

public abstract class TpOnlyGridTradeExecutor<TOptions>(
    TOptions options,
    BinanceTpOnlyPositionService execution,
    IPositionStore store,
    IClock clock,
    IBotRuntimeConfigurationProvider runtimeConfigurationProvider) :
    IBotTradeExecutor
    where TOptions : class, ITpOnlyGridBotOptions
{
    public string BotName => options.BotName;

    public virtual async Task<TradeExecutionResult> OpenAsync(
        string symbol,
        PositionSide side,
        string? source,
        CancellationToken ct)
    {
        if (!BotMarketRestrictions.Allows(BotName, symbol))
            return TradeExecutionResult.Failure($"{BotName} does not support symbol '{symbol}'.");

        var runtime = await runtimeConfigurationProvider.GetAsync(BotName, ct);
        var configuredSymbol = runtime?.Symbol ?? options.Symbol;

        if (!symbol.Equals(configuredSymbol, StringComparison.OrdinalIgnoreCase))
            return TradeExecutionResult.Failure($"{BotName} does not support symbol '{symbol}'.");

        var quantity = runtime?.Quantity ?? options.Quantity;
        var profitDistance = runtime?.ProfitDistance ?? options.ProfitDistance;

        TradingSystem.Domain.Positions.BotPosition? position = null;

        try
        {
            position = await execution.OpenAsync(
                BotName,
                symbol,
                side,
                quantity,
                profitDistance,
                ct);

            position.Source = string.IsNullOrWhiteSpace(source)
                ? "external"
                : source.Trim();

            try
            {
                await store.SaveAsync(position, ct);
            }
            catch (Exception persistenceException)
            {              
                Exception? compensationException = null;

                try
                {
                    await execution.CompensateFailedPersistenceAsync(
                        position,
                        CancellationToken.None);
                }
                catch (Exception ex)
                {
                    compensationException = ex;
                }

                if (compensationException is null)
                {
                    return TradeExecutionResult.Failure(
                        $"{BotName} opened '{position.ShortId}' on Binance but local persistence failed. " +
                        "The exchange position was compensated and closed.",
                        persistenceException);
                }

                return TradeExecutionResult.Failure(
                    $"{BotName} opened '{position.ShortId}' on Binance and local persistence failed. " +
                    $"Exchange compensation ALSO failed: {compensationException.Message}. " +
                    "Manual reconciliation is required.",
                    new AggregateException(persistenceException, compensationException));
            }

            return TradeExecutionResult.Success(position.ShortId);
        }
        catch (Exception ex)
        {
            return TradeExecutionResult.Failure(
                $"{BotName} failed to open {side}: {ex.Message}",
                ex);
        }
    }

    public async Task<TradeExecutionResult> CloseAsync(
        string shortId,
        string reason,
        CancellationToken ct)
    {
        var position = await store.GetAsync(BotName, shortId, ct);

        if (position is null)
            return TradeExecutionResult.Failure($"Position '{shortId}' was not found.");

        if (position.Closed)
            return TradeExecutionResult.Success(shortId, "Position is already closed.");

        try
        {
            await execution.CloseAsync(position, ct);

            position.MarkClosed(reason, clock.UtcNow);

            await store.SaveAsync(position, ct);

            return TradeExecutionResult.Success(shortId, reason);
        }
        catch (Exception ex)
        {
            return TradeExecutionResult.Failure(
                $"{BotName} failed to close '{shortId}': {ex.Message}",
                ex);
        }
    }
}
