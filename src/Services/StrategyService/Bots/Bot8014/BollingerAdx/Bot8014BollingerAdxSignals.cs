using Microsoft.Extensions.Options;
using StrategyService.Bots.Bot8014.Configuration;
using StrategyService.Bots.Common.Trailing;
using TradingSystem.Application.MarketData;
using TradingSystem.Application.Time;
using TradingSystem.Domain.Enums;
using TradingSystem.Domain.MarketData;
using TradingSystem.Strategies.BollingerAdx;

namespace StrategyService.Bots.Bot8014.BollingerAdx;

public sealed class Bot8014BollingerAdxSignals(
    IHistoricalCandleSource candles, IClock clock, IOptions<Bot8014Options> options)
    : HourlyTrailingSignals(candles, clock)
{
    public override string BotName => options.Value.BotName;
    public override string Symbol => options.Value.Symbol;
    public override string StrategyVersion => BollingerAdxBreakout.Version;
    public override string SignalSource => BollingerAdxBreakout.Source;
    public override PositionMode Mode => PositionMode.BollingerAdx;
    public override decimal? InitialRiskBudget => options.Value.MaxInitialRiskUsdc;
    protected override string EntryReason => "Bollinger breakout confirmed by ADX and trend.";

    protected override TrailingEntry? FindEntry(MarketCandle[] history, DateTime end, CancellationToken ct)
    {
        if (end.Hour % 2 != 0)
            return null;

        var entry = BollingerAdxBreakout.Find(history, ct).LastOrDefault(candidate => candidate.End == end);
        return entry is null ? null : new(entry.End, entry.Side, entry.StopDistance);
    }
}
