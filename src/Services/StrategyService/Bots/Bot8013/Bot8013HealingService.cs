using Microsoft.Extensions.Options;
using StrategyService.Bots.Bot8013.Configuration;
using StrategyService.Bots.Common.TpOnlyGrid;
using TradingSystem.Application.Positions.Contracts;

namespace StrategyService.Bots.Bot8013;

public sealed class Bot8013HealingService(
    IOptions<Bot8013Options> options,
    IPositionStore positionStore,
    TpOnlyTakeProfitRepairService takeProfitRepair)
    : TpOnlyGridHealingService<Bot8013Options>(options.Value, positionStore, takeProfitRepair);
