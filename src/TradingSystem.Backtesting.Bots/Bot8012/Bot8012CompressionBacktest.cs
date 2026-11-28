
using TradingSystem.Backtesting.Bots.Common;
using TradingSystem.Backtesting.Bots.Configuration;
using TradingSystem.Backtesting.Bots.Models;
using TradingSystem.Backtesting.Bots.Models.Enums;
using TradingSystem.Domain.MarketData;
using TradingSystem.Domain.Enums;
using TradingSystem.Strategies.VolatilityCompression;
using static TradingSystem.Strategies.VolatilityCompression.CompressionBreakout;

namespace TradingSystem.Backtesting.Bots.Bot8012;

internal static class Bot8012CompressionBacktest
{
    public static BotBacktestResult<Bot8012BacktestOptions> Run(
        IReadOnlyList<MarketCandle> source, Bot8012BacktestOptions options, CancellationToken ct)
    {
        if (options.InitialBalance <= 0 || options.Quantity <= 0 || options.Leverage <= 0
            || options.EntryFeeRate < 0 || options.ExitFeeRate < 0 || options.SlippageBasisPoints < 0)
            throw new ArgumentException("Invalid compression backtest options.", nameof(options));

        var candles = source.OrderBy(c => c.OpenTimeUtc).ToArray();
        if (candles.Length <= WarmupHours * 60 || candles.Any(c => !c.IsClosed || c.Interval != "1m"))
            throw new ArgumentException("Compression breakout requires more than 60 hours of closed 1m candles.", nameof(source));

        for (var i = 1; i < candles.Length; i++)
            if (candles[i].OpenTimeUtc != candles[i - 1].OpenTimeUtc.AddMinutes(1))
                throw new ArgumentException("Compression breakout requires contiguous 1m candles.", nameof(source));

        var entries = FindEntries(candles, ct);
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
            if (entries.TryGetValue(candle.OpenTimeUtc, out var candidate))
            {
                var signal = candidate.Signal;
                var enabled = signal.Side == TradeSide.Long ? options.EnableLong : options.EnableShort;
                var entry = BotBacktestMath.EntrySlippage(candle.Open, signal.Side, options.SlippageBasisPoints);
                var fee = entry * options.Quantity * options.EntryFeeRate;
                var reason = !enabled ? "SIDE_DISABLED"
                    : position is not null ? "POSITION_OPEN"
                    : candle.OpenTimeUtc < availableAt ? "EXIT_COOLDOWN"
                    : entry * options.Quantity / options.Leverage + fee > balance ? "INSUFFICIENT_FREE_MARGIN"
                    : null;

                if (reason is null)
                {
                    var side = Direction(signal.Side);
                    var distance = candidate.Distance;
                    position = new(Guid.NewGuid().ToString("N"), signal.Side, candle.OpenTimeUtc,
                        entry, fee, distance, entry - side * distance);
                    balance -= fee;
                    executions.Add(new(position.Id, candle.OpenTimeUtc, "ENTRY", signal.Side, entry, options.Quantity, 0, fee, signal.Source));
                }

                decisions.Add(new(signal.TimeUtc, signal.Side, reason is null ? "Open" : "Block",
                    reason ?? "VOLATILITY_COMPRESSION_BREAKOUT", entry, signal.SignalId));
            }

            var currentEquity = balance;
            if (position is { } open)
            {
                var side = Direction(open.Side);
                var stopped = side > 0 ? candle.Low <= open.Stop : candle.High >= open.Stop;
                var expired = candle.OpenTimeUtc - open.OpenedAt >= MaximumHold;
                var ended = options.ForceCloseAtEnd && i == candles.Length - 1;
                var rawPrice = stopped
                    ? side > 0 ? Math.Min(candle.Open, open.Stop) : Math.Max(candle.Open, open.Stop)
                    : candle.Close;
                var price = BotBacktestMath.ExitSlippage(rawPrice, open.Side, options.SlippageBasisPoints);
                var exitFee = price * options.Quantity * options.ExitFeeRate;
                var gross = BotBacktestMath.UnrealizedPnl(open.Side, open.Entry, price, options.Quantity);
                currentEquity += gross - exitFee;

                if (stopped || expired || ended)
                {
                    var reason = stopped ? "TRAILING_STOP" : expired ? "TIME_LIMIT" : "BACKTEST_END";
                    balance = currentEquity;
                    availableAt = candle.OpenTimeUtc + Cooldown;
                    position = null;
                    executions.Add(new(open.Id, candle.CloseTimeUtc, "EXIT", open.Side, price, options.Quantity, gross, exitFee, reason));
                    positions.Add(new()
                    {
                        PositionId = open.Id, Side = open.Side, EntryTimeUtc = open.OpenedAt, EntryPrice = open.Entry,
                        ExitTimeUtc = candle.CloseTimeUtc, ExitPrice = price, Quantity = options.Quantity, GrossPnl = gross,
                        Fees = open.EntryFee + exitFee, NetPnl = gross - open.EntryFee - exitFee, ExitReason = reason,
                        PartialTakeProfitReached = false
                    });
                }
                else if (candle.OpenTimeUtc.Minute == 59)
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

    private static Dictionary<DateTime, Entry> FindEntries(MarketCandle[] candles, CancellationToken ct)
    {
        var hours = candles.GroupBy(c => c.OpenTimeUtc.Date.AddHours(c.OpenTimeUtc.Hour))
            .Where(g => g.Count() == 60)
            .Select(g => new Hour(g.Key.AddHours(1), g.Max(c => c.High), g.Min(c => c.Low), g.Last().Close))
            .ToArray();
        if (hours.Length <= WarmupHours)
            throw new ArgumentException("Compression breakout requires at least 61 complete hours.", nameof(candles));

        return CompressionBreakout.Find(hours, ct)
            .Where(entry => entry.End < candles[^1].CloseTimeUtc)
            .ToDictionary(entry => entry.End, entry => new Entry(
                new(entry.End.AddMilliseconds(-1), entry.Side == PositionSide.Long ? TradeSide.Long : TradeSide.Short, Source),
                entry.StopDistance));
    }

    private static int Direction(TradeSide side) => side == TradeSide.Long ? 1 : -1;

    private sealed record Entry(HistoricalBotSignal Signal, decimal Distance);
    private sealed record Position(string Id, TradeSide Side, DateTime OpenedAt, decimal Entry, decimal EntryFee, decimal Distance, decimal Stop);
}

