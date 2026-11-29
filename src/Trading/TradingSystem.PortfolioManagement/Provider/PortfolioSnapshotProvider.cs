using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TradingSystem.Application.Engine.Contracts;
using TradingSystem.Application.Positions.Contracts;
using TradingSystem.Application.Time;
using TradingSystem.BotRuntime.Configuration.Contracts;
using TradingSystem.Domain.Enums;
using TradingSystem.Domain.Positions;
using TradingSystem.PortfolioManagement.Configuration;
using TradingSystem.PortfolioManagement.Models;
using TradingSystem.PortfolioManagement.Performance;

namespace TradingSystem.PortfolioManagement.Provider;

public sealed class PortfolioSnapshotProvider(
    IOptions<PortfolioOptions> options,
    IPositionStore positionStore,
    IMarketPriceProvider markPriceProvider,
    IPortfolioPerformanceSource performanceSource,
    IPortfolioAccountSource accountSource,
    IPortfolioEquityPeakStore equityPeakStore,
    IBotRuntimeConfigurationProvider runtimeConfigurations,
    IClock clock,
    ILogger<PortfolioSnapshotProvider> logger) 
    : IPortfolioSnapshotProvider
{
    private readonly PortfolioOptions _options = options.Value;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private CacheEntry? _cache;
    private long _cacheGeneration;

    public async Task<PortfolioSnapshot> GetSnapshotAsync(CancellationToken ct)
    {
        if (ReadCache(clock.UtcNow) is { } cached)
            return cached;

        await _gate.WaitAsync(ct);
        try
        {
            var now = clock.UtcNow;
            if (ReadCache(now) is { } fresh)
                return fresh;

            var generation = Volatile.Read(ref _cacheGeneration);
            var snapshot = await ExecuteWithRetryAsync(() => BuildAsync(clock.UtcNow, ct), "portfolio snapshot", ct);
            Volatile.Write(ref _cache, new CacheEntry(snapshot, generation,
                clock.UtcNow.AddMilliseconds(_options.SnapshotCacheMilliseconds)));
            return snapshot;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Invalidate() => Interlocked.Increment(ref _cacheGeneration);

    private PortfolioSnapshot? ReadCache(DateTime now)
    {
        var cached = Volatile.Read(ref _cache);
        return cached is not null && cached.Generation == Volatile.Read(ref _cacheGeneration) && now < cached.ExpiresAtUtc
            ? cached.Snapshot
            : null;
    }

    private async Task<PortfolioSnapshot> BuildAsync(DateTime now, CancellationToken ct)
    {
        if (!_options.Enabled)
            return Empty(now);

        var botNames = _options.Bots.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();


        var accountTask = accountSource.GetAccountAsync(ct);
        var localTask = LoadRedisPositionsAsync(botNames, ct);
        await Task.WhenAll(accountTask, localTask);
        var account = await accountTask;
        EnsureFresh(account.ObservedAtUtc, now.Date);
        var local = await localTask;
        var pendingEntries = local.Count(p => p.RemainingQuantity <= 0 && !string.IsNullOrEmpty(p.ParentClientId));
        var redisPositions = local.Where(p => p.RemainingQuantity > 0)
            .DistinctBy(p => (p.BotName, p.ShortId)).ToArray();
        EnsureQuantitiesMatch(redisPositions, account.Positions);

        var symbols = redisPositions.Select(x => x.Symbol)
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var pricesTask = LoadPricesAsync(symbols, ct);
        var leverageTask = LoadLeverageAsync(redisPositions, ct);
        var stopsTask = LoadStopsAsync(symbols, ct);
        var performanceTask = performanceSource.GetAsync(accountSource.EnvironmentName, now, ct);
        var equityTask = equityPeakStore.ObserveAsync(account.Scope, now.Date, account.Equity, ct);
        await Task.WhenAll(pricesTask, leverageTask, stopsTask, performanceTask, equityTask);
        EnsureFresh(account.ObservedAtUtc, now.Date);
        var prices = await pricesTask;
        var leverage = await leverageTask;
        var stops = await stopsTask;
        var claimedStops = new HashSet<(string Symbol, string OrderId)>();

        var positions = redisPositions.Select(p => MapLivePosition(
            p, prices[p.Symbol], leverage[p.BotName], stops[p.Symbol], claimedStops)).ToArray();

        var performance = await performanceTask;
        var dailyEquity = await equityTask;
        var equity = account.Equity;
        var peak = dailyEquity.PeakEquity;
        var drawdown = Math.Max(peak - equity, 0m);
        var drawdownPercent = peak <= 0 ? 0m : drawdown / peak * 100m;

        var symbolSnapshots = positions.GroupBy(x => x.Symbol, StringComparer.OrdinalIgnoreCase)
            .Select(g => new SymbolExposureSnapshot(
                g.Key,
                g.Count(),
                g.Where(x => x.Side == PositionSide.Long).Sum(x => x.Notional),
                g.Where(x => x.Side == PositionSide.Short).Sum(x => x.Notional),
                g.Sum(x => x.Notional),
                g.Sum(x => x.SignedNotional),
                g.Sum(x => x.UnrealizedPnl)))
            .OrderBy(x => x.Symbol, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var botSnapshots = positions.GroupBy(x => x.BotName, StringComparer.OrdinalIgnoreCase)
            .Select(g => new BotExposureSnapshot(
                g.Key,
                g.Count(),
                g.Sum(x => x.Notional),
                g.Sum(x => x.SignedNotional),
                g.Sum(x => x.UnrealizedPnl),
                g.Sum(x => x.EstimatedInitialMargin)))
            .OrderBy(x => x.BotName, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        logger.LogInformation("Portfolio snapshot built. RedisPositions = {RedisPositions}, TotalPositions = {TotalPositions}, GrossNotional = {GrossNotional}, NetNotional = {NetNotional}, Equity = {Equity}",
            redisPositions.Length,
            positions.Length,
            positions.Sum(x => x.Notional),
            positions.Sum(x => x.SignedNotional),
            equity);

        return new PortfolioSnapshot(
            now,
            dailyEquity.StartingEquity,
            performance.RealizedPnlToday,
            account.UnrealizedPnl,
            equity,
            peak,
            drawdown,
            drawdownPercent,
            performance.ConsecutiveLosses,
            positions.Length,
            positions.Sum(x => x.Notional),
            positions.Sum(x => x.SignedNotional),
            positions.Sum(x => x.EstimatedInitialMargin),
            positions,
            symbolSnapshots,
            botSnapshots,
            account.ObservedAtUtc,
            account.AvailableMargin,
            pendingEntries,
            account.OpenOrderInitialMargin,
            account.InitialMargin);
    }

    private async Task<IReadOnlyCollection<BotPosition>> LoadRedisPositionsAsync(IReadOnlyCollection<string> botNames, CancellationToken ct)
    {
        var tasks = botNames.Select(async botName =>
        {
            var positions = await positionStore.GetAllAsync(botName, ct);
            return positions.Where(x => !x.Closed).ToArray();
        });

        var positionsByBot = await Task.WhenAll(tasks);
        
        return positionsByBot.SelectMany(x => x).ToArray();
    }

    private void EnsureFresh(DateTime observedAt, DateTime day)
    {
        var now = clock.UtcNow;
        if (observedAt.Date != day || now.Date != day || observedAt > now ||
            now - observedAt > TimeSpan.FromSeconds(_options.MaximumAccountSnapshotAgeSeconds))
            throw new InvalidOperationException("Binance account snapshot is stale.");
    }

    private void EnsureQuantitiesMatch(
        IReadOnlyCollection<BotPosition> local,
        IReadOnlyCollection<PortfolioAccountPosition> exchange)
    {
        var quantities = local.Select(p => (p.Symbol, p.Side, Quantity: p.RemainingQuantity))
            .Concat(exchange.Select(p => (p.Symbol, p.Side, Quantity: -p.Quantity)));
        if (quantities.GroupBy(p => (p.Symbol.ToUpperInvariant(), p.Side))
            .Any(group => Math.Abs(group.Sum(p => p.Quantity)) > _options.PositionQuantityTolerance))
            throw new InvalidOperationException("Binance exposure differs from the tracked portfolio.");
    }

    private async Task<Dictionary<string, IReadOnlyCollection<PortfolioProtectiveStop>>> LoadStopsAsync(
        IEnumerable<string> symbols, CancellationToken ct)
    {
        var stops = await Task.WhenAll(symbols.Select(async symbol =>
            (Symbol: symbol, Orders: await accountSource.GetStopsAsync(symbol, ct))));
        return stops.ToDictionary(x => x.Symbol, x => x.Orders, StringComparer.OrdinalIgnoreCase);
    }

    private async Task<IReadOnlyDictionary<string, int>> LoadLeverageAsync(
        IReadOnlyCollection<BotPosition> positions, CancellationToken ct)
    {
        var bots = positions.Select(position => position.BotName).Distinct(StringComparer.OrdinalIgnoreCase);
        var values = await Task.WhenAll(bots.Select(async bot =>
        {
            var config = await runtimeConfigurations.GetAsync(bot, ct);
            if (config?.Leverage is not (>= 1 and <= 125))
                throw new InvalidOperationException($"Open positions for '{bot}' require a valid configured leverage.");

            return (Bot: bot, config.Leverage);
        }));

        return values.ToDictionary(entry => entry.Bot, entry => entry.Leverage, StringComparer.OrdinalIgnoreCase);
    }

    private async Task<IReadOnlyDictionary<string, decimal>> LoadPricesAsync(IReadOnlyCollection<string> symbols, CancellationToken ct)
    {
        if (symbols.Count == 0)
            return new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);

        var tasks = symbols.ToDictionary(s => s, s => markPriceProvider.GetMarkPriceAsync(s, ct), StringComparer.OrdinalIgnoreCase);

        await Task.WhenAll(tasks.Values);

        var prices = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        foreach (var (symbol, task) in tasks)
        {
            var price = await task;
            if (price <= 0)
                throw new InvalidOperationException($"Invalid mark price '{price}' for portfolio s '{symbol}'.");

            prices[symbol] = price;
        }

        return prices;
    }

    private async Task<T> ExecuteWithRetryAsync<T>(Func<Task<T>> action, string operation, CancellationToken ct)
    {
        Exception? lastError = null;
        var attempts = _options.LoadRetryCount + 1;

        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                return await action();
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                lastError = ex;

                if (attempt == attempts)
                    break;

                logger.LogWarning(ex, "Transient {Operation} failure. Attempt = {Attempt}/{Attempts}. Retrying.", operation, attempt, attempts);

                if (_options.LoadRetryDelayMilliseconds > 0)
                    await Task.Delay(TimeSpan.FromMilliseconds(_options.LoadRetryDelayMilliseconds), ct);
            }
        }

        throw new InvalidOperationException($"Could not build {operation} after {attempts} attempt(s). Risk evaluation must fail closed.", lastError);
    }

    private static PortfolioPositionSnapshot MapLivePosition(
        BotPosition p, decimal markPrice, int leverage, IReadOnlyCollection<PortfolioProtectiveStop> stops,
        HashSet<(string Symbol, string OrderId)> claimedStops)
    {
        var entryPrice = p.EntryPrice.GetValueOrDefault();
        if (entryPrice <= 0)
            throw new InvalidOperationException($"Open position '{p.BotName}/{p.ShortId}' has no valid entry price.");
        var candidates = stops.Where(stop => !string.IsNullOrEmpty(stop.OrderId) &&
            (stop.OrderId == p.SlOrderId || stop.OrderId == p.Stop3OrderId) && stop.Side == p.Side &&
            stop.Quantity >= p.RemainingQuantity &&
            (p.Side == PositionSide.Long ? stop.TriggerPrice < markPrice : stop.TriggerPrice > markPrice));
        var best = candidates.OrderBy(stop => Math.Abs(markPrice - stop.TriggerPrice)).FirstOrDefault();
        if (best is not null && !claimedStops.Add((p.Symbol.ToUpperInvariant(), best.OrderId)))
            throw new InvalidOperationException("One Binance stop is assigned to multiple tracked positions.");

        var quantity = p.RemainingQuantity;
        var notional = markPrice * quantity;
        var direction = p.Side == PositionSide.Long ? 1m : -1m;
        var unrealizedPnl = (markPrice - entryPrice) * quantity * direction;

        return new PortfolioPositionSnapshot(
            p.BotName,
            p.ShortId,
            p.Symbol,
            p.Side,
            quantity,
            entryPrice,
            markPrice,
            notional,
            notional * direction,
            unrealizedPnl,
            notional / leverage,
            p.ParentFilledAtUtc ?? p.CreatedAtUtc,
            best?.TriggerPrice);
    }

    private sealed record CacheEntry(PortfolioSnapshot Snapshot, long Generation, DateTime ExpiresAtUtc);

    private PortfolioSnapshot Empty(DateTime now) => new(
        now,
        0m,
        0m,
        0m,
        0m,
        0m,
        0m,
        0m,
        0,
        0,
        0m,
        0m,
        0m,
        [],
        [],
        []);
}
