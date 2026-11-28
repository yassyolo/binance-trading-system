using Microsoft.Extensions.Options;
using StrategyService.Bots.Bot8012.Configuration;
using StrategyService.Bots.Bot8013.Configuration;
using StrategyService.Bots.Common.TpOnlyGrid;
using TradingSystem.Application.Positions.Contracts;
using TradingSystem.Binance.Orders.Contracts;

namespace StrategyService.Bots.Bot8012.Grid;

public sealed class Bot8012ActivePositionProvider(
    IOptions<Bot8012Options> options,
    IPositionStore positionStore)
    : TpOnlyGridActivePositionProvider<Bot8012Options>(options.Value, positionStore);