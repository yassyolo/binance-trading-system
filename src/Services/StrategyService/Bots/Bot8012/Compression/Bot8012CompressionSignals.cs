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
    IHistoricalCandleSource candles, IClock clock, IOptions<Bot8012Options> options,
    ILogger<Bot8012CompressionSignals> logger)
    : HourlyTrailingSignals(candles, clock)
{
    private MarketCandle[] _quarterHours = [];

    public override string BotName => options.Value.BotName;
    public override string Symbol => options.Value.Symbol;
    public override string StrategyVersion => CompressionBreakout.Version;
    public override string SignalSource => CompressionBreakout.Source;
    public override PositionMode Mode => PositionMode.VolatilityCompression;
    public override bool AllowsProduction => options.Value.EnableCompressionProduction;
    public override decimal? InitialRiskBudget => AllowsProduction ? options.Value.CompressionProductionRiskUsdc : null;
    protected override string EntryReason => "Breakout after volatility compression.";

    protected override TrailingEntry? FindEntry(MarketCandle[] history, DateTime end, CancellationToken ct)
    {
        var hours = history.Select(c => new CompressionBreakout.Hour(c.OpenTimeUtc.AddHours(1), c.High, c.Low, c.Close)).ToArray();
        var stopAtrMultiple = AllowsProduction ? options.Value.CompressionStopAtrMultiple : CompressionBreakout.DefaultStopAtrMultiple;
        var entry = CompressionBreakout.Find(hours, ct, stopAtrMultiple).LastOrDefault(candidate => candidate.End == end);
        return entry is null ? null : new(entry.End, entry.Side, entry.StopDistance, entry.BreakoutPrice,
            options.Value.CompressionMaximumBreakoutAtr > 0m ? entry.Atr * options.Value.CompressionMaximumBreakoutAtr : null,
            options.Value.CompressionMaximumSpreadBasisPoints > 0m ? options.Value.CompressionMaximumSpreadBasisPoints : null);
    }

    public override async Task<decimal?> GetTrailingCloseAsync(
        PositionSide side, DateTime openedAt, decimal entryPrice, decimal stopDistance, CancellationToken ct)
    {
        var best = await base.GetTrailingCloseAsync(side, openedAt, entryPrice, stopDistance, ct);
        if (!options.Value.CompressionEnableFastTrailing || entryPrice <= 0m || stopDistance <= 0m)
            return best;

        var now = Clock.UtcNow;
        var end = now.Date.AddHours(now.Hour).AddMinutes(now.Minute / 15 * 15);
        if (end <= openedAt)
            return best;

        if (_quarterHours.Length == 0 || _quarterHours[^1].OpenTimeUtc.AddMinutes(15) != end)
        {
            MarketCandle[] history;
            try
            {
                history = (await CandleSource.LoadLatestAsync(Symbol, "15m", 675, ct))
                    .Where(candle => candle.IsClosed && candle.OpenTimeUtc.AddMinutes(15) <= end)
                    .OrderBy(candle => candle.OpenTimeUtc)
                    .ToArray();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "{BotName} could not load 15-minute candles. Using hourly trailing.", BotName);
                return best;
            }
            if (history.Length == 0 || history[^1].OpenTimeUtc.AddMinutes(15) != end)
                return best;
            _quarterHours = history;
        }

        var direction = side == PositionSide.Long ? 1 : -1;
        foreach (var candle in _quarterHours)
        {
            if (candle.CloseTimeUtc > openedAt && direction * (candle.Close - entryPrice) >= 1.5m * stopDistance
                && (best is null || direction * (candle.Close - best.Value) > 0m))
                best = candle.Close;
        }

        return best;
    }
}
