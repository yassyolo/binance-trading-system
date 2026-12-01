using Microsoft.Extensions.Options;
using StrategyService.Bots.Bot8013.Configuration;
using StrategyService.Bots.Common.TpOnlyGrid;
using TradingSystem.Application.Execution.Models;
using TradingSystem.Application.Positions.Contracts;
using TradingSystem.Application.Time;
using TradingSystem.Binance.Configuration;
using TradingSystem.Binance.Execution;
using TradingSystem.BotRuntime.Configuration.Contracts;
using TradingSystem.Domain.Enums;

namespace StrategyService.Bots.Bot8013;

public sealed class Bot8013TradeExecutor(
    IOptions<Bot8013Options> options,
    BinanceTpOnlyPositionService tpOnlyPositionService,
    IPositionStore positionStore,
    IClock clock,
    IBotRuntimeConfigurationProvider configProvider,
    IOptions<BinanceFuturesOptions> binanceOptions)
    : TpOnlyGridTradeExecutor<Bot8013Options>(options.Value, tpOnlyPositionService, positionStore, clock, configProvider)
{
    public override Task<TradeExecutionResult> OpenAsync(
        string symbol, PositionSide side, string? source, CancellationToken ct)
    {
        if (!Uri.TryCreate(binanceOptions.Value.BaseUrl, UriKind.Absolute, out var endpoint)
            || endpoint.Scheme != Uri.UriSchemeHttps || endpoint.Host != "demo-fapi.binance.com")
            return Task.FromResult(TradeExecutionResult.Failure("BOT8013 Grid entries require the Binance Demo endpoint."));

        return base.OpenAsync(symbol, side, source, ct);
    }
}

