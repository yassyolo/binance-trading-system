using TradingSystem.Backtesting.Bots.Models;
using TradingSystem.Backtesting.Bots.Models.Enums;
using TradingSystem.Domain.MarketData;
using TradingSystem.Domain.Positions;

namespace TradingSystem.Backtesting.Bots.Common;

internal static class SinglePositionTrailingBacktest
{
    private static readonly TimeSpan Cooldown = TimeSpan.FromHours(2);
    private static readonly TimeSpan MaximumHold = TimeSpan.FromDays(7);

    public static BotBacktestResult<TOptions> Run<TOptions>(
        IReadOnlyList<MarketCandle> source,
        TOptions options,
        Func<MarketCandle[], CancellationToken, Dictionary<DateTime, Entry>> findEntries,
        CancellationToken ct,
        decimal? initialRiskBudget = null,
        decimal minimumNotional = 0m,
        decimal? rewardMultiple = null,
        TimeSpan? maximumHold = null,
        decimal? budgetCostRate = null,
        IReadOnlyDictionary<DateTime, decimal>? fundingRates = null,
        bool fastTrailing = false)
        where TOptions : ITpOnlyGridBacktestOptions
    {
        if (initialRiskBudget is <= 0)
            throw new ArgumentOutOfRangeException(nameof(initialRiskBudget));

        if (options.InitialBalance <= 0 || options.Quantity <= 0 || options.Leverage <= 0
            || options.EntryFeeRate < 0 || options.ExitFeeRate < 0 || options.SlippageBasisPoints < 0)
            throw new ArgumentException("Invalid trailing-stop backtest options.", nameof(options));

        var candles = source.OrderBy(c => c.OpenTimeUtc).ToArray();
        if (candles.Length < 2 || candles.Any(c => !c.IsClosed || c.Interval != "1m"))
            throw new ArgumentException("Trailing-stop backtests require at least two closed 1m candles.", nameof(source));

        for (var i = 1; i < candles.Length; i++)
            if (candles[i].OpenTimeUtc != candles[i - 1].OpenTimeUtc.AddMinutes(1))
                throw new ArgumentException("Trailing-stop backtests require contiguous 1m candles.", nameof(source));

        var entries = findEntries(candles, ct);
        var positions = new List<BotPositionResult>();
        var executions = new List<BotExecution>();
        var decisions = new List<BotSignalDecision>();
        var equity = new List<BotEquityPoint>(candles.Length);
        var availableAt = DateTime.MinValue;
        var balance = options.InitialBalance;
        var peak = balance;
        Position? position = null;

        for (var i = 0; i < candles.Length; i++)
        {
            ct.ThrowIfCancellationRequested();
            var candle = candles[i];
            if (position is { } held && fundingRates?.TryGetValue(candle.OpenTimeUtc, out var rate) == true)
                position = held with { Funding = held.Funding - Direction(held.Side) * rate * candle.Open * held.Quantity };

            if (entries.TryGetValue(candle.OpenTimeUtc, out var candidate))
            {
                var signal = candidate.Signal;
                var enabled = signal.Side == TradeSide.Long ? options.EnableLong : options.EnableShort;
                var entry = BotBacktestMath.EntrySlippage(candle.Open, signal.Side, options.SlippageBasisPoints);
                var quantity = initialRiskBudget is { } budget
                    ? BotBacktestMath.RoundDown(budgetCostRate is { } costRate
                        ? Math.Min(options.Quantity, budget / (candidate.Distance + options.TickSize + entry * costRate))
                        : InitialStopRisk.LimitQuantity(options.Quantity, budget, candidate.Distance, options.TickSize, entry), 0.001m)
                    : options.Quantity;
                var fee = entry * quantity * options.EntryFeeRate;
                var reason = !enabled ? "SIDE_DISABLED"
                    : position is not null ? "POSITION_OPEN"
                    : candle.OpenTimeUtc < availableAt ? "EXIT_COOLDOWN"
                    : quantity <= 0 || quantity * candle.Open < minimumNotional ? "ORDER_BELOW_EXCHANGE_MINIMUM"
                    : entry * quantity / options.Leverage + fee > balance ? "INSUFFICIENT_FREE_MARGIN"
                    : candidate.MaximumBreakoutExtension is { } extension && candidate.BreakoutPrice is { } breakout
                        && Direction(signal.Side) * (entry - breakout) > extension ? "BREAKOUT_ENTRY_TOO_LATE"
                    : null;

                if (reason is null)
                {
                    var side = Direction(signal.Side);
                    var distance = candidate.Distance;
                    position = new(Guid.NewGuid().ToString("N"), signal.Side, candle.OpenTimeUtc,
                        entry, fee, distance,
                        rewardMultiple.HasValue ? BotBacktestMath.RoundDown(entry - side * distance, options.TickSize) : entry - side * distance,
                        quantity);
                    balance -= fee;
                    executions.Add(new(position.Id, candle.OpenTimeUtc, "ENTRY", signal.Side, entry, quantity, 0, fee, signal.Source));
                }

                decisions.Add(new(signal.TimeUtc, signal.Side, reason is null ? "Open" : "Block",
                    reason ?? candidate.Reason, entry, signal.SignalId));
            }

            var currentEquity = balance;
            if (position is { } open)
            {
                var side = Direction(open.Side);
                var stopped = side > 0 ? candle.Low <= open.Stop : candle.High >= open.Stop;
                var target = rewardMultiple is { } multiple
                    ? BotBacktestMath.RoundDown(open.Entry + side * open.Distance * multiple, options.TickSize)
                    : (decimal?)null;
                var targetReached = target is { } trigger && (side > 0 ? candle.High >= trigger : candle.Low <= trigger);
                var expired = candle.OpenTimeUtc - open.OpenedAt >= (maximumHold ?? MaximumHold);
                var ended = options.ForceCloseAtEnd && i == candles.Length - 1;
                var rawPrice = stopped
                    ? side > 0 ? Math.Min(candle.Open, open.Stop) : Math.Max(candle.Open, open.Stop)
                    : targetReached ? target!.Value : candle.Close;
                var price = BotBacktestMath.ExitSlippage(rawPrice, open.Side, options.SlippageBasisPoints);
                var exitFee = price * open.Quantity * options.ExitFeeRate;
                var gross = BotBacktestMath.UnrealizedPnl(open.Side, open.Entry, price, open.Quantity);
                gross += open.Funding;
                currentEquity += gross - exitFee;

                if (stopped || targetReached || expired || ended)
                {
                    var reason = stopped ? (rewardMultiple.HasValue ? "STOP_LOSS" : "TRAILING_STOP")
                        : targetReached ? "TAKE_PROFIT" : expired ? "TIME_LIMIT" : "BACKTEST_END";
                    balance = currentEquity;
                    availableAt = candle.OpenTimeUtc + Cooldown;
                    position = null;
                    executions.Add(new(open.Id, candle.CloseTimeUtc, "EXIT", open.Side, price, open.Quantity, gross, exitFee, reason));
                    positions.Add(new()
                    {
                        PositionId = open.Id, Side = open.Side, EntryTimeUtc = open.OpenedAt, EntryPrice = open.Entry,
                        ExitTimeUtc = candle.CloseTimeUtc, ExitPrice = price, Quantity = open.Quantity, GrossPnl = gross,
                        Fees = open.EntryFee + exitFee, NetPnl = gross - open.EntryFee - exitFee, ExitReason = reason,
                        PartialTakeProfitReached = false
                    });
                }
                else if (!rewardMultiple.HasValue && (candle.OpenTimeUtc.Minute == 59
                    || (fastTrailing && (candle.OpenTimeUtc.Minute + 1) % 15 == 0
                        && side * (candle.Close - open.Entry) >= 1.5m * open.Distance)))
                {
                    // The revised stop becomes effective on the next minute.
                    var revised = candle.Close - side * open.Distance;
                    position = open with { Stop = side > 0 ? Math.Max(open.Stop, revised) : Math.Min(open.Stop, revised) };
                }
            }

            peak = Math.Max(peak, currentEquity);
            var drawdown = peak - currentEquity;
            equity.Add(new(candle.CloseTimeUtc, balance, currentEquity, peak, drawdown, drawdown / peak * 100m));
        }

        return new()
        {
            RunId = Guid.NewGuid().ToString("N"),
            BotName = options.BotName,
            Options = options,
            StartedAtUtc = candles[0].OpenTimeUtc,
            CompletedAtUtc = DateTime.UtcNow,
            Metrics = BotBacktestMath.Metrics(entries.Count, decisions.Count(d => d.Decision == "Block"),
                options.InitialBalance, balance, positions, equity) with { OpenedPositions = decisions.Count(d => d.Decision == "Open") },
            Positions = positions, Executions = executions, Decisions = decisions, EquityCurve = equity,
            Candles = candles, Signals = entries.Values.Select(e => e.Signal).ToArray()
        };
    }

    private static int Direction(TradeSide side) => side == TradeSide.Long ? 1 : -1;

    internal sealed record Entry(HistoricalBotSignal Signal, decimal Distance, string Reason,
        decimal? BreakoutPrice = null, decimal? MaximumBreakoutExtension = null);
    private sealed record Position(string Id, TradeSide Side, DateTime OpenedAt, decimal Entry, decimal EntryFee, decimal Distance, decimal Stop, decimal Quantity, decimal Funding = 0);
}
