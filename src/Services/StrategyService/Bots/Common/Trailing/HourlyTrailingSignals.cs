
using TradingSystem.Application.MarketData;
using TradingSystem.Application.Strategies.Contracts;
using TradingSystem.Application.Strategies.Models;
using TradingSystem.Application.Time;
using TradingSystem.Domain.Enums;
using TradingSystem.Domain.MarketData;
using TradingSystem.Signals.Abstractions;
using TradingSystem.Signals.Models;

namespace StrategyService.Bots.Common.Trailing;

public abstract class HourlyTrailingSignals(IHistoricalCandleSource candles, IClock clock)
    : ITradingSignalGenerator, ITradingStrategy
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private MarketCandle[] _history = [];
    private MarketCandle? _lastClosed;
    private TrailingEntry? _entry;
    protected IHistoricalCandleSource CandleSource { get; } = candles;
    protected IClock Clock { get; } = clock;

    public abstract string BotName { get; }
    public abstract string Symbol { get; }
    public abstract string StrategyVersion { get; }
    public abstract string SignalSource { get; }
    public abstract PositionMode Mode { get; }
    public virtual decimal? InitialRiskBudget => null;
    public virtual int CandleHours => 1;
    public virtual bool AllowsProduction => false;
    public virtual decimal? RewardMultiple => null;
    public virtual TimeSpan MaximumPositionHold => TimeSpan.FromDays(7);
    public string CandleInterval => $"{CandleHours}h";
    protected abstract string EntryReason { get; }
    protected abstract TrailingEntry? FindEntry(MarketCandle[] history, DateTime end, CancellationToken ct);

    public IReadOnlyCollection<string> SupportedSymbols => [Symbol];
    public StrategyMetadata Metadata => new(BotName, StrategyVersion, Mode, SupportedSymbols);

    public async ValueTask<GeneratedTradingSignal?> GenerateAsync(MarketIndicatorSnapshot snapshot, CancellationToken ct)
    {
        if (snapshot.Interval != CandleInterval)
            return null;

        var (last, entry) = await ReadHourAsync(ct);
        if (last?.OpenTimeUtc != snapshot.CandleOpenTimeUtc || entry is null)
            return null;

        return new(Guid.NewGuid().ToString("N"), BotName, StrategyVersion, last.Symbol,
            entry.Side == PositionSide.Long ? "LONG" : "SHORT", SignalSource,
            last.CloseTimeUtc, last.OpenTimeUtc, CandleInterval, last.Close,
            EntryReason, new Dictionary<string, object?>());
    }

    public Task<StrategyDecision> DecideAsync(StrategyContext context, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var side = context.Signal.Side;
        var config = context.RuntimeConfiguration;
        var allowed = config is not null && (config.Environment.Equals("Demo", StringComparison.OrdinalIgnoreCase)
            || (AllowsProduction && config.Environment.Equals("Production", StringComparison.OrdinalIgnoreCase)))
            && config.SignalSource.Equals("Internal", StringComparison.OrdinalIgnoreCase)
            && context.Signal.Source == SignalSource && context.ActivePositions.Count == 0
            && (side == PositionSide.Long ? config.EnableLong : config.EnableShort);
        return Task.FromResult(allowed
            ? StrategyDecision.Open(side, EntryReason)
            : StrategyDecision.Block(side, "Trailing-stop entry requires an internal Demo signal and a flat bot."));
    }

    public virtual async Task<decimal?> GetTrailingCloseAsync(
        PositionSide side, DateTime openedAt, decimal entryPrice, decimal stopDistance, CancellationToken ct)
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

    public async Task<(MarketCandle? Candle, TrailingEntry? Entry)> ReadHourAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var now = Clock.UtcNow;
            var end = now.Date.AddHours(now.Hour / CandleHours * CandleHours);
            if (_lastClosed?.OpenTimeUtc.AddHours(CandleHours) == end)
                return (_lastClosed, _entry);

            var history = (await CandleSource.LoadLatestAsync(Symbol, CandleInterval, 500, ct))
                .Where(candle => candle.IsClosed && candle.CloseTimeUtc < now)
                .OrderBy(candle => candle.OpenTimeUtc)
                .ToArray();
            if (history.Length == 0
                || history[^1].OpenTimeUtc.AddHours(CandleHours) != end
                || history.Zip(history.Skip(1)).Any(pair => pair.First.OpenTimeUtc.AddHours(CandleHours) != pair.Second.OpenTimeUtc))
                return (null, null);

            _entry = FindEntry(history, end, ct);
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

public sealed record TrailingEntry(
    DateTime End, PositionSide Side, decimal StopDistance,
    decimal? BreakoutPrice = null, decimal? MaximumBreakoutExtension = null, decimal? MaximumSpreadBasisPoints = null);
