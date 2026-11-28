
using Microsoft.Extensions.Options;
using StrategyService.Bots.Bot8012.Configuration;
using TradingSystem.Application.MarketData;
using TradingSystem.Application.Strategies.Contracts;
using TradingSystem.Application.Strategies.Models;
using TradingSystem.Application.Time;
using TradingSystem.Domain.Enums;
using TradingSystem.Domain.MarketData;
using TradingSystem.Signals.Abstractions;
using TradingSystem.Signals.Models;
using TradingSystem.Strategies.VolatilityCompression;

namespace StrategyService.Bots.Bot8012.Compression;

public sealed class Bot8012CompressionSignals(
    IHistoricalCandleSource candles,
    IClock clock,
    IOptions<Bot8012Options> options)
    : ITradingSignalGenerator, ITradingStrategy
{
    private readonly Bot8012Options _options = options.Value;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private MarketCandle[] _history = [];
    private MarketCandle? _lastClosed;
    private CompressionBreakout.Entry? _entry;

    public string BotName => _options.BotName;
    public string StrategyVersion => CompressionBreakout.Version;
    public IReadOnlyCollection<string> SupportedSymbols => [_options.Symbol];
    public StrategyMetadata Metadata => new(BotName, StrategyVersion, PositionMode.VolatilityCompression, SupportedSymbols);

    public async ValueTask<GeneratedTradingSignal?> GenerateAsync(MarketIndicatorSnapshot snapshot, CancellationToken ct)
    {
        if (snapshot.Interval != "1h")
            return null;

        var (last, entry) = await ReadHourAsync(ct);
        if (last?.OpenTimeUtc != snapshot.CandleOpenTimeUtc || entry is null)
            return null;

        return new(Guid.NewGuid().ToString("N"), BotName, StrategyVersion, last.Symbol,
            entry.Side == PositionSide.Long ? "LONG" : "SHORT", CompressionBreakout.Source,
            last.CloseTimeUtc, last.OpenTimeUtc, "1h", last.Close,
            "Breakout after volatility compression.", new Dictionary<string, object?>());
    }

    public Task<StrategyDecision> DecideAsync(StrategyContext context, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var side = context.Signal.Side;
        var config = context.RuntimeConfiguration;
        var allowed = config is not null && config.Environment.Equals("Demo", StringComparison.OrdinalIgnoreCase)
            && config.SignalSource.Equals("Internal", StringComparison.OrdinalIgnoreCase)
            && context.Signal.Source == CompressionBreakout.Source && context.ActivePositions.Count == 0
            && (side == PositionSide.Long ? config.EnableLong : config.EnableShort);
        return Task.FromResult(allowed
            ? StrategyDecision.Open(side, "Volatility compression breakout.")
            : StrategyDecision.Block(side, "Compression requires an internal Demo signal and a flat bot."));
    }

    public async Task<decimal?> GetTrailingCloseAsync(PositionSide side, DateTime openedAt, CancellationToken ct)
    {
        var (closed, _) = await ReadHourAsync(ct);
        if (closed is null)
            return null;

        decimal? best = null;
        foreach (var candle in _history)
        {
            if (candle.CloseTimeUtc <= openedAt)
                continue;
            if (best is null || (side == PositionSide.Long ? candle.Close > best : candle.Close < best))
                best = candle.Close;
        }
        return best;
    }

    public async Task<(MarketCandle? Candle, CompressionBreakout.Entry? Entry)> ReadHourAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var now = clock.UtcNow;
            var end = now.Date.AddHours(now.Hour);
            if (_lastClosed?.OpenTimeUtc.AddHours(1) == end)
                return (_lastClosed, _entry);

            var history = (await candles.LoadLatestAsync(_options.Symbol, "1h", 500, ct))
                .Where(candle => candle.IsClosed && candle.CloseTimeUtc < now)
                .OrderBy(candle => candle.OpenTimeUtc)
                .ToArray();
            if (history.Length <= CompressionBreakout.WarmupHours
                || history[^1].OpenTimeUtc.AddHours(1) != end
                || history.Zip(history.Skip(1)).Any(pair => pair.First.OpenTimeUtc.AddHours(1) != pair.Second.OpenTimeUtc))
                return (null, null);

            var hours = history.Select(c => new CompressionBreakout.Hour(c.OpenTimeUtc.AddHours(1), c.High, c.Low, c.Close)).ToArray();
            _entry = CompressionBreakout.Find(hours, ct).LastOrDefault(candidate => candidate.End == end);
            _history = history;
            _lastClosed = history[^1];
            return (_lastClosed, _entry);
        }
        finally
        {
            _gate.Release();
        }
    }
}

