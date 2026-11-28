using TradingSystem.Application.Healing.Contracts;
using TradingSystem.Application.Positions.Contracts;
using TradingSystem.Contracts.UserStream;

namespace StrategyService.Bots.Common.TpOnlyGrid;

public abstract class TpOnlyGridHealingService<TOptions>(
    TOptions options,
    IPositionStore positionStore,
    TpOnlyTakeProfitRepairService takeProfitRepair)
    : IBotHealingService
    where TOptions : class, ITpOnlyGridBotOptions
{
    public string BotName => options.BotName;

    public async Task HealAsync(HealingSnapshotMessage snapshot, CancellationToken ct)
    {
        if (!options.EnableHealing || !snapshot.Symbol.Equals(options.Symbol, StringComparison.OrdinalIgnoreCase))
            return;

        var activeClientIds = snapshot.ActiveClientIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var positions = await positionStore.GetAllAsync(BotName, ct);

        foreach (var position in positions.Where(x =>
                     !x.Closed &&
                     x.RemainingQuantity > 0 &&
                     !string.IsNullOrWhiteSpace(x.TpClientId) &&
                     !activeClientIds.Contains(x.TpClientId)))
        {
            await takeProfitRepair.RepairAsync(BotName, position.ShortId, "healing-snapshot", ct);
        }
    }
}
