using TradingSystem.Application.Positions.Contracts;
using TradingSystem.Application.Positions.Models;

namespace StrategyService.Bots.Common.TpOnlyGrid;

public abstract class TpOnlyGridActivePositionProvider<TOptions>(
    TOptions options,
    IPositionStore positionStore)
    : IBotActivePositionProvider
    where TOptions : class, ITpOnlyGridBotOptions
{
    public string BotName => options.BotName;

    public async Task<IReadOnlyCollection<ActivePositionView>> GetActivePositionsAsync(
        string symbol,
        CancellationToken ct)
    {
        if (!symbol.Equals(options.Symbol, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"{BotName} does not support '{symbol}'.");

        var positions = await positionStore.GetAllAsync(BotName, ct);

        return positions
            .Where(x =>
                !x.Closed &&
                x.RemainingQuantity > 0 &&
                x.Symbol.Equals(symbol, StringComparison.OrdinalIgnoreCase))
            .Select(x => new ActivePositionView
            {
                ShortId = x.ShortId,
                BotName = x.BotName,
                Symbol = x.Symbol,
                Side = x.Side,
                EntryPrice = x.EntryPrice ?? 0m,
                Quantity = x.Quantity,
                RemainingQuantity = x.RemainingQuantity,
                TpPrice = x.TpPrice,
                CreatedAtUtc = x.ParentFilledAtUtc ?? x.CreatedAtUtc
            })
            .OrderByDescending(x => x.CreatedAtUtc)
            .ToArray();
    }
}
