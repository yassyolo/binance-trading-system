using Microsoft.Extensions.Options;
using StrategyService.Bots.Bot8016.Configuration;
using StrategyService.Bots.Bot8016.Models;
using TradingSystem.Binance.Execution;
using TradingSystem.Binance.Orders.Contracts;
using TradingSystem.Domain.Enums;
using TradingSystem.Domain.Positions;

namespace StrategyService.Bots.Bot8016;

public sealed class Bot8016OrderExecutionService(
    IOptions<Bot8016Options> options,
    IBinanceFuturesOrderClient orders,
    BinanceProtectedPositionService protectedPositions)
{
    private readonly Bot8016Options _options = options.Value;

    public async Task<BotPosition> OpenAsync(Bot8016EntrySignal signal, CancellationToken ct)
    {
        var signalStop = signal.Side == PositionSide.Long ? signal.Candle.Low : signal.Candle.High;
        var position = await protectedPositions.OpenAsync(_options.BotName, _options.Symbol, signal.Side,
            _options.Quantity, _options.TpPercent, _options.InitialStopLossFallback, ct,
            absoluteStop: signalStop > 0 ? signalStop : null);
        position.SignalCandleHigh = signal.Candle.High;
        position.SignalCandleLow = signal.Candle.Low;
        position.SignalCandleCloseTime = signal.Candle.CloseTime;
        return position;
    }

    public async Task CreateStop3AfterBreakoutAsync(BotPosition position, CancellationToken ct)
    {
        if (position.RemainingQuantity <= 0)
            throw new InvalidOperationException("STOP3 requires remaining quantity.");

        var filters = await orders.GetSymbolFiltersAsync(position.Symbol, ct);

        var rawTrigger = position.Side == PositionSide.Long ? position.EntryPrice + _options.Stop3EntryOffset : position.EntryPrice - _options.Stop3EntryOffset;

        var trigger = QuantizeDown(rawTrigger!.Value, filters.TickSize);
        var clientId = CreateClientId("STOP3", position.ShortId);

        var stop3 = await orders.PlaceStopMarketAlgoOrderAsync(position.Symbol, ToCloseSide(position.Side), ToPositionSide(position.Side), position.RemainingQuantity, trigger, clientId, ct);

        if (string.IsNullOrWhiteSpace(stop3.AlgoOrderId) || stop3.Status != "NEW")
            throw new InvalidOperationException($"STOP3 '{clientId}' was not confirmed. Keep the initial stop.");

        position.Stop3ClientId = clientId;
        position.Stop3OrderId = stop3.AlgoOrderId;
        position.Stop3Initial = trigger;
        position.Stop3Current = trigger;
        position.Stop3Previous = trigger;
        position.Stop3Status = stop3.Status;
        position.Stop3Created = true;
        position.Stop3Pending = false;
        position.ProtectiveActive = true;
        position.HighReached = true;
    }

    private static decimal QuantizeDown(decimal value, decimal tickSize)
        => tickSize <= 0 ? value : Math.Floor(value / tickSize) * tickSize;

    private string CreateClientId(string type, string shortId)
    {
        var bot = _options.BotName.Length > 8 ? _options.BotName[..8] : _options.BotName;
        var value = $"{bot}_{type}_{shortId}";
        return value.Length <= 32 ? value : value[..32];
    }

    private static string ToEntrySide(PositionSide side)
        => side == PositionSide.Long ? "BUY" : "SELL";

    private static string ToCloseSide(PositionSide side)
        => side == PositionSide.Long ? "SELL" : "BUY";

    private static string ToPositionSide(PositionSide side)
        => side == PositionSide.Long ? "LONG" : "SHORT";
}
