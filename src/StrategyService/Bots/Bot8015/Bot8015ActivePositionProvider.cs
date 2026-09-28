using Microsoft.Extensions.Options;
using StrategyService.Bots.Bot8015.Configuration;
using TradingSystem.Application.Positions.Contracts;
using TradingSystem.Application.Positions.Models;

namespace StrategyService.Bots.Bot8015;

public sealed class Bot8015ActivePositionProvider(
    IOptions<Bot8015Options> options,
    IPositionStore positionStore)
    : IBotActivePositionProvider
{
    private readonly Bot8015Options _options = options.Value;

    public string BotName => _options.BotName;

    public async Task<IReadOnlyCollection<ActivePositionView>> GetActivePositionsAsync(
        string symbol,
        CancellationToken ct)
    {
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
                Quantity = x.Quantity,
                RemainingQuantity = x.RemainingQuantity,
                EntryPrice = x.EntryPrice ?? 0m,
                TpPrice = x.TpPrice,
                CreatedAtUtc = x.ParentFilledAtUtc ?? x.CreatedAtUtc
            })
            .ToArray();
    }
}
