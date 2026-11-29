using Microsoft.Extensions.Options;
using StrategyService.Bots.Bot8015.Configuration;
using TradingSystem.Application.Healing.Contracts;
using TradingSystem.Application.Positions.Contracts;
using TradingSystem.Application.Time;
using TradingSystem.Binance.Orders.Contracts;
using TradingSystem.Contracts.UserStream;
using TradingSystem.Domain.Enums;

namespace StrategyService.Bots.Bot8015;

public sealed class Bot8015HealingService(
    IOptions<Bot8015Options> options,
    IPositionStore positionStore,
    IClock clock,
    IBinanceFuturesOrderClient orders,
    ILogger<Bot8015HealingService> logger)
    : IBotHealingService
{
    private readonly Bot8015Options _options = options.Value;

    public string BotName => _options.BotName;

    public async Task HealAsync(HealingSnapshotMessage snapshot, CancellationToken ct)
    {
        if (!snapshot.Symbol.Equals(_options.Symbol, StringComparison.OrdinalIgnoreCase))
            return;

        var active = snapshot.ActiveClientIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var positions = await positionStore.GetAllAsync(BotName, ct);

        foreach (var position in positions.Where(x => x.Mode != PositionMode.RsiReversion && !x.Closed && x.RemainingQuantity > 0))
        {
            var anyProtection = new[]
            {
                position.TpClientId,
                position.SlClientId,
                position.Stop3ClientId
            }.Any(x => !string.IsNullOrWhiteSpace(x) && active.Contains(x));

            if (anyProtection || position.Stop3Pending)
                continue;

            var exchangePositions = await orders.GetPositionRiskAsync(position.Symbol, ct);
            var exchangeSideQuantity = exchangePositions
                .Where(x => x.PositionSide.Equals(position.Side.ToString(), StringComparison.OrdinalIgnoreCase))
                .Sum(x => Math.Abs(x.PositionAmount));

            if (exchangeSideQuantity <= 0)
            {
                position.ProtectiveActive = false;
                position.MarkClosed("HEALING_EXCHANGE_POSITION_ABSENT", clock.UtcNow);
                await positionStore.SaveAsync(position, ct);

                logger.LogWarning(
                    "BOT8015 local position closed by healing because exchange side is absent. ShortId = {ShortId}",
                    position.ShortId);

                continue;
            }

            logger.LogError(
                "BOT8015 position has exchange exposure but no active protective order. Leaving local position OPEN. ShortId = {ShortId}, Side = {Side}, Remaining = {Remaining}, ExchangeSideQuantity = {ExchangeSideQuantity}",
                position.ShortId,
                position.Side,
                position.RemainingQuantity,
                exchangeSideQuantity);
        }
    }
}
