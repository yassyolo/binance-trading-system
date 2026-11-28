using Microsoft.Extensions.Options;
using StrategyService.Bots.Bot8012.Configuration;
using StrategyService.Bots.Common.Trailing;
using TradingSystem.Application.MarketData;
using TradingSystem.Application.Time;
using TradingSystem.Domain.Enums;
using TradingSystem.Domain.MarketData;
using TradingSystem.Strategies.VolatilityCompression;

namespace StrategyService.Bots.Bot8012.Compression;

public sealed class Bot8012CompressionSignals(
    IHistoricalCandleSource candles, IClock clock, IOptions<Bot8012Options> options)
    : HourlyTrailingSignals(candles, clock)
{
    public override string BotName => options.Value.BotName;
    public override string Symbol => options.Value.Symbol;
    public override string StrategyVersion => CompressionBreakout.Version;
    public override string SignalSource => CompressionBreakout.Source;
    public override PositionMode Mode => PositionMode.VolatilityCompression;
    protected override string EntryReason => "Breakout after volatility compression.";

    protected override TrailingEntry? FindEntry(MarketCandle[] history, DateTime end, CancellationToken ct)
    {
        var hours = history.Select(c => new CompressionBreakout.Hour(c.OpenTimeUtc.AddHours(1), c.High, c.Low, c.Close)).ToArray();
        var entry = CompressionBreakout.Find(hours, ct).LastOrDefault(candidate => candidate.End == end);
        return entry is null ? null : new(entry.End, entry.Side, entry.StopDistance);
    }
}
