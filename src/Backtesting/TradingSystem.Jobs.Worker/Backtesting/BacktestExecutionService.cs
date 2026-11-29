using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using TradingSystem.Analytics.Contracts;
using TradingSystem.Backtesting.Bots.Bot8011;
using TradingSystem.Backtesting.Bots.Bot8012;
using TradingSystem.Backtesting.Bots.Bot8013;
using TradingSystem.Backtesting.Bots.Bot8014;
using TradingSystem.Backtesting.Bots.Bot8015;
using TradingSystem.Backtesting.Bots.Bot8016;
using TradingSystem.Backtesting.Bots.Bot8016.Models;
using TradingSystem.Backtesting.Bots.Configuration;
using TradingSystem.Backtesting.Bots.Common;
using TradingSystem.Backtesting.Bots.Models;
using TradingSystem.Dashboard.Application.Models.Backtesting;
using TradingSystem.Domain.MarketData;
using TradingSystem.JobOrchestration.Contracts;
using TradingSystem.Indicators.Alligator.Configuration;
using TradingSystem.Indicators.Alligator.Models;

namespace TradingSystem.Jobs.Worker.Backtesting;

public sealed class BacktestExecutionService(
    IServiceProvider services,
    IHistoricalMarketDataStore historicalMarketData,
    IHistoricalSignalStore historicalSignalStore,
    IPerformanceAnalyticsStore performanceAnalyticsStore)
{
    private static readonly JsonSerializerOptions OptionJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    public async Task<Guid> ExecuteAsync(BacktestRequest request, string interval, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.BotName);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Symbol);
        ArgumentException.ThrowIfNullOrWhiteSpace(interval);

        if (request.ToUtc <= request.FromUtc)
            throw new ArgumentException("Backtest ToUtc must be after FromUtc.");

        var botName = request.BotName.Trim().ToUpperInvariant();
        var symbol = request.Symbol.Trim().ToUpperInvariant();
        if (!BotMarketRestrictions.Allows(botName, symbol))
            throw new ArgumentException("BOT8012 and BOT8013 support only BTCUSDC.", nameof(request));

        var parameters = request.Parameters ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!BotMarketRestrictions.AllowsBacktestIdentity(botName, parameters))
            throw new ArgumentException("BotName and Symbol parameters must match the selected bot and BTCUSDC.", nameof(request));

        var fromUtc = NormalizeUtc(request.FromUtc);
        var toUtc = NormalizeUtc(request.ToUtc);

        if (await historicalMarketData.HasGapsAsync(symbol, interval, fromUtc, toUtc, ct))
            throw new HistoricalDataUnavailableException("Historical data contains unresolved candle gaps for the requested period.");

        var candles = await historicalMarketData.LoadCandlesAsync(symbol, interval, fromUtc, toUtc, ct);
        if (candles.Count < 2)
            throw new HistoricalDataUnavailableException("Historical candles are missing for the requested period.");

        var bot8012Options = botName == "BOT8012"
            ? ApplyOptions(new Bot8012BacktestOptions
            {
                Symbol = symbol,
                InitialBalance = request.InitialBalance,
                EntryFeeRate = request.CommissionPercent / 100m,
                ExitFeeRate = request.CommissionPercent / 100m,
                SlippageBasisPoints = request.SlippagePercent * 100m
            }, parameters)
            : null;
        var bot8013Options = botName == "BOT8013"
            ? ApplyOptions(new Bot8013BacktestOptions
            {
                Symbol = symbol,
                InitialBalance = request.InitialBalance,
                EntryFeeRate = request.CommissionPercent / 100m,
                ExitFeeRate = request.CommissionPercent / 100m,
                SlippageBasisPoints = request.SlippagePercent * 100m
            }, parameters)
            : null;
        var bot8014Options = botName == "BOT8014"
            ? ApplyOptions(new Bot8014BacktestOptions
            {
                Symbol = symbol,
                InitialBalance = request.InitialBalance,
                EntryFeeRate = request.CommissionPercent / 100m,
                ExitFeeRate = request.CommissionPercent / 100m,
                SlippageBasisPoints = request.SlippagePercent * 100m
            }, parameters)
            : null;
        var compression = string.Equals(bot8012Options?.EntryMode, Bot8012BacktestOptions.CompressionMode, StringComparison.OrdinalIgnoreCase);
        var narrowRange = string.Equals(bot8013Options?.EntryMode, Bot8013BacktestOptions.NarrowRangeMode, StringComparison.OrdinalIgnoreCase);
        var bollingerAdx = string.Equals(bot8014Options?.EntryMode, Bot8014BacktestOptions.BollingerAdxMode, StringComparison.OrdinalIgnoreCase);
        var legacyBot11 = botName == "BOT8011" && parameters.Any(pair =>
            pair.Key.Equals("EntryMode", StringComparison.OrdinalIgnoreCase)
            && pair.Value.Equals("Stop3", StringComparison.OrdinalIgnoreCase));
        IReadOnlyList<HistoricalBotSignal> signals = [];
        if (legacyBot11 || (botName is not ("BOT8011" or "BOT8015" or "BOT8016") && !compression && !narrowRange && !bollingerAdx))
        {
            signals = await historicalSignalStore.LoadAsync(botName, symbol, fromUtc, toUtc, ct);
            if (signals.Count == 0)
                throw new HistoricalDataUnavailableException("No historical signals were found for the requested bot and period.");
        }

        return botName switch
        {
            "BOT8011" when legacyBot11 => await SaveAsync(
                await Get<Bot8011BacktestEngine>().RunAsync(
                    request.InitialBalance,
                    ApplyOptions(
                        new Bot8011BacktestOptions
                        {
                            Symbol = symbol
                        },
                        parameters),
                    candles,
                    signals,
                    ct),
                "1.0.0",
                interval,
                ct),

            "BOT8011" => await SaveAsync(
                Bot8011ObvBacktest.Run(candles, ApplyOptions(new FourHourBracketBacktestOptions
                {
                    Symbol = symbol,
                    InitialBalance = request.InitialBalance,
                    EntryFeeRate = request.CommissionPercent / 100m,
                    ExitFeeRate = request.CommissionPercent / 100m,
                    SlippageBasisPoints = request.SlippagePercent * 100m
                }, parameters), ct),
                TradingSystem.Strategies.Reversion.Bot8011ObvTrend.Version, interval, ct),

            "BOT8012" => await SaveAsync(
                Get<Bot8012BacktestEngine>().Run(
                    candles,
                    signals,
                    bot8012Options!,
                    ct),
                compression ? "compression-backtest-v1" : "1.0.0",
                interval,
                ct),

            "BOT8013" => await SaveAsync(
                Get<Bot8013BacktestEngine>().Run(candles, signals, bot8013Options!, ct),
                narrowRange ? "narrow-range-backtest-v1" : "1.0.0",
                interval,
                ct),

            "BOT8014" => await SaveAsync(
                Get<Bot8014BacktestEngine>().Run(candles, signals, bot8014Options!, ct),
                bollingerAdx ? "bollinger-adx-backtest-v1" : "1.0.0",
                interval,
                ct),

            "BOT8015" => await SaveAsync(
                Bot8015RsiBacktest.Run(candles, ApplyOptions(new FourHourBracketBacktestOptions
                {
                    Symbol = symbol,
                    InitialBalance = request.InitialBalance,
                    EntryFeeRate = request.CommissionPercent / 100m,
                    ExitFeeRate = request.CommissionPercent / 100m,
                    SlippageBasisPoints = request.SlippagePercent * 100m
                }, parameters), ct),
                TradingSystem.Strategies.Reversion.Bot8015RsiReversion.Version,
                interval,
                ct),

            "BOT8016" when parameters.Any(pair => pair.Key.Equals("EntryMode", StringComparison.OrdinalIgnoreCase)
                && pair.Value.Equals("Alligator", StringComparison.OrdinalIgnoreCase)) => await SaveAsync(
                Get<Bot8016BacktestEngine>().Run(
                    candles,
                    BuildIndicators(candles),
                    ApplyOptions(
                        new Bot8016BacktestOptions
                        {
                            Symbol = symbol,
                            EntryTimeframe = interval,
                            ExitTimeframe = interval,
                            InitialBalance = request.InitialBalance,
                            TakerFeeRate = request.CommissionPercent / 100m,
                            SlippageBasisPoints = request.SlippagePercent * 100m
                        },
                        parameters)),
                "1.0.0",
                interval,
                ct),

            "BOT8016" => await SaveAsync(
                Bot8016KeltnerBacktest.Run(candles, ApplyOptions(new FourHourBracketBacktestOptions
                {
                    Symbol = symbol,
                    InitialBalance = request.InitialBalance,
                    EntryFeeRate = request.CommissionPercent / 100m,
                    ExitFeeRate = request.CommissionPercent / 100m,
                    SlippageBasisPoints = request.SlippagePercent * 100m
                }, parameters), ct),
                TradingSystem.Strategies.Reversion.Bot8016KeltnerReversion.Version, interval, ct),

            _ => throw new NotSupportedException("Supported bots are BOT8011-BOT8016.")
        };
    }

    private T Get<T>() where T : notnull
        => services.GetRequiredService<T>();

    private async Task<Guid> SaveAsync<T>(BotBacktestResult<T> result, string version, string interval, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(result);

        var mapped = BacktestPerformanceMapper.Map(result, version, interval);

        await performanceAnalyticsStore.SaveCompletedBacktestAsync(mapped.Run, mapped.Snapshot, mapped.Trades, ct);

        return mapped.Run.RunId;
    }

    private static T ApplyOptions<T>(T seed, IReadOnlyDictionary<string, string> values)
    {
        var json = JsonSerializer.SerializeToNode(seed)?.AsObject()
            ?? throw new InvalidOperationException($"Could not serialize options of type {typeof(T).Name}.");

        foreach (var pair in values)
        {
            if (string.IsNullOrWhiteSpace(pair.Key))
                continue;

            var key = json.Select(x => x.Key).FirstOrDefault(x => x.Equals(pair.Key, StringComparison.OrdinalIgnoreCase));
            if (key is null)
                continue;

            json[key] = JsonValue.Create(pair.Value);
        }

        return JsonSerializer.Deserialize<T>(json.ToJsonString(), OptionJsonOptions)
               ?? throw new InvalidOperationException($"Could not deserialize options of type {typeof(T).Name}.");
    }

    private static DateTime NormalizeUtc(DateTime value)
        => value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };

    private static IReadOnlyList<HistoricalAlligatorSnapshot> BuildIndicators(IReadOnlyList<MarketCandle> candles)
    {
        var rows = new List<HistoricalAlligatorSnapshot>(candles.Count);

        var state = new AlligatorState(new AlligatorOptions());
        foreach (var candle in candles.OrderBy(x => x.CloseTimeUtc))
        {
            if (candle.IsClosed && state.Add(candle) is { } values)
                rows.Add(new HistoricalAlligatorSnapshot(candle.CloseTimeUtc, candle.Symbol, candle.Interval,
                    values.jaw, values.teeth, values.lips, values.sma));
        }

        return rows;
    }
}
