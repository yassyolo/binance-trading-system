using Microsoft.Extensions.Options;
using StrategyService.Bots.Bot8012.Configuration;
using StrategyService.Bots.Common.TpOnlyGrid;
using TradingSystem.Application.Positions.Contracts;

namespace StrategyService.Bots.Bot8012.Grid;

public sealed class Bot8012HealingService(
    IOptions<Bot8012Options> options,
    IPositionStore positionStore,
    TpOnlyTakeProfitRepairService takeProfitRepair)
    : TpOnlyGridHealingService<Bot8012Options>(options.Value, positionStore, takeProfitRepair);
