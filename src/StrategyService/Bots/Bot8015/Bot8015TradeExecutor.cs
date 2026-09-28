using Microsoft.Extensions.Options;
using StrategyService.Bots.Bot8015.Configuration;
using TradingSystem.Application.Execution.Contracts;
using TradingSystem.Application.Execution.Models;
using TradingSystem.Application.Positions.Contracts;
using TradingSystem.Application.Time;
using TradingSystem.Binance.Execution;
using TradingSystem.Domain.Enums;

namespace StrategyService.Bots.Bot8015;

public sealed class Bot8015TradeExecutor(
    IOptions<Bot8015Options> options,
    BinanceProtectedPositionService execution,
    IPositionStore store,
    IClock clock,
    ILogger<Bot8015TradeExecutor> logger)
    : IBotTradeExecutor
{
    private readonly Bot8015Options _options = options.Value;

    public string BotName => _options.BotName;

    public async Task<TradeExecutionResult> OpenAsync(
        string symbol,
        PositionSide side,
        string? source,
        CancellationToken ct)
    {
        if (!symbol.Equals(_options.Symbol, StringComparison.OrdinalIgnoreCase))
            return TradeExecutionResult.Failure($"{BotName} does not support {symbol}.");

        TradingSystem.Domain.Positions.BotPosition? position = null;

        try
        {
            position = await execution.OpenAsync(
                BotName,
                symbol,
                side,
                _options.Quantity,
                _options.TpPercent,
                _options.InitialStopLoss,
                ct);

            position.Source = string.IsNullOrWhiteSpace(source) ? "internal" : source;

            try
            {
                await store.SaveAsync(position, ct);
            }
            catch (Exception persistenceException)
            {
                try
                {
                    await execution.CompensateFailedPersistenceAsync(
                        position,
                        CancellationToken.None);
                }
                catch (Exception compensationException)
                {
                    return TradeExecutionResult.Failure(
                        $"{BotName} opened '{position.ShortId}' on Binance, local persistence failed, and compensation also failed. Manual reconciliation is required.",
                        new AggregateException(persistenceException, compensationException));
                }

                return TradeExecutionResult.Failure(
                    $"{BotName} opened '{position.ShortId}' on Binance but local persistence failed. Exchange exposure was compensated.",
                    persistenceException);
            }

            return TradeExecutionResult.Success(position.ShortId);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "BOT8015 open failed.");
            return TradeExecutionResult.Failure(ex.Message, ex);
        }
    }

    public async Task<TradeExecutionResult> CloseAsync(
        string id,
        string reason,
        CancellationToken ct)
    {
        var position = await store.GetAsync(BotName, id, ct);

        if (position is null)
            return TradeExecutionResult.Failure($"Position {id} not found.");

        if (position.Closed)
            return TradeExecutionResult.Success(id, "Already closed.");

        try
        {
            await execution.CloseAsync(position, ct);
            position.MarkClosed(reason, clock.UtcNow);
            await store.SaveAsync(position, ct);

            return TradeExecutionResult.Success(id, reason);
        }
        catch (Exception ex)
        {
            return TradeExecutionResult.Failure(ex.Message, ex);
        }
    }
}
