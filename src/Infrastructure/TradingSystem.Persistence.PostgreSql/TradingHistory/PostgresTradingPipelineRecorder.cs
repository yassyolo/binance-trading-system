using System.Text.Json;
using Dapper;
using TradingSystem.Observability.History.Models;
using TradingSystem.Observability.Pipeline;
using TradingSystem.Persistence.PostgreSql.Connections;

namespace TradingSystem.Persistence.PostgreSql.TradingHistory;

public sealed class PostgresTradingPipelineRecorder(
    ITradingDbConnectionFactory factory)
    : ITradingPipelineRecorder
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task RecordSignalAsync(SignalHistoryRecord S, CancellationToken ct)
        => Exec("""
            insert into trading_history.signals
                (signal_id, bot_name, strategy_version, symbol, side, source,
                 environment, signal_time_utc, reference_price, candle_open_time_utc,
                 interval, reason, raw_payload, metadata)
            values
                (@SignalId, @BotName, @StrategyVersion, @Symbol, @Side, @Source,
                 @Environment, @SignalTimeUtc, @ReferencePrice, @CandleOpenTimeUtc,
                 @Interval, @Reason, cast(@Raw as jsonb), cast(@Meta as jsonb))
            on conflict(signal_id) do nothing;
            """,
        new
        {
            S.SignalId,
            S.BotName,
            S.StrategyVersion,
            S.Symbol,
            S.Side,
            S.Source,
            S.Environment,
            S.SignalTimeUtc,
            S.ReferencePrice,
            S.CandleOpenTimeUtc,
            S.Interval,
            S.Reason,
            Raw = Normalize(S.RawPayload),
            Meta = Serialize(S.Metadata)
        },
        ct);

    public Task RecordDecisionAsync(DecisionHistoryRecord d, CancellationToken ct)
        => Exec("""
            insert into trading_history.strategy_decisions
                (signal_id, bot_name, strategy_version, symbol, side, decision, reason,
                 environment, decided_at_utc, mark_price, parameters, metadata)
            values
                (@SignalId, @BotName, @StrategyVersion, @Symbol, @Side, @Decision,
                 @Reason, @Environment, @DecidedAtUtc, @MarkPrice,
                 cast(@Params as jsonb), cast(@Meta as jsonb));
            """,
            new
            {
                d.SignalId,
                d.BotName,
                d.StrategyVersion,
                d.Symbol,
                d.Side,
                d.Decision,
                d.Reason,
                d.Environment,
                d.DecidedAtUtc,
                d.MarkPrice,
                Params = Serialize(d.Parameters),
                Meta = Serialize(d.Metadata)
            },
            ct);

    public Task UpsertPositionAsync(PositionHistoryRecord p, CancellationToken ct)
        => Exec("""
            insert into trading_history.positions
                (position_id, signal_id, bot_name, strategy_version, symbol, side, source,
                 environment, status, quantity, entry_price, take_profit_price,
                 opened_at_utc, closed_at_utc, realized_pnl, fees, close_reason, metadata)
            values
                (@PositionId, @SignalId, @BotName, @StrategyVersion, @Symbol, @Side,
                 @Source, @Environment, @Status, @Quantity, @EntryPrice,
                 @TakeProfitPrice, @OpenedAtUtc, @ClosedAtUtc, @RealizedPnl, @Fees,
                 @CloseReason, cast(@Meta as jsonb))
            on conflict(position_id) do update set
                signal_id = coalesce(excluded.signal_id, trading_history.positions.signal_id),
                strategy_version =
                    case
                    when excluded.strategy_version is not null
                         and excluded.strategy_version <> 'unknown'
                    then excluded.strategy_version
                    else trading_history.positions.strategy_version
                    end,
                source = coalesce(excluded.source, trading_history.positions.source),
                environment = excluded.environment,
                status = excluded.status,
                quantity = excluded.quantity,
                entry_price = coalesce(excluded.entry_price, trading_history.positions.entry_price),
                take_profit_price = coalesce(excluded.take_profit_price, trading_history.positions.take_profit_price),
                opened_at_utc = least(excluded.opened_at_utc, trading_history.positions.opened_at_utc),
                closed_at_utc = excluded.closed_at_utc,

                realized_pnl = coalesce(
                    excluded.realized_pnl,
                    case when excluded.closed_at_utc is not null then (
                        select sum(
                            coalesce(
                                nullif(oe.raw_payload #>> '{binance,o,rp}', '')::numeric,
                                nullif(oe.raw_payload #>> '{o,rp}', '')::numeric,
                                0
                            )
                        )
                        from trading_history.order_events oe
                        where oe.bot_name = excluded.bot_name
                          and oe.position_id = excluded.position_id
                          and oe.status = 'FILLED'
                    ) end,
                    trading_history.positions.realized_pnl
                ),

                fees = coalesce(
                    excluded.fees,
                    case when excluded.closed_at_utc is not null then (
                        select sum(
                            coalesce(
                                nullif(oe.raw_payload #>> '{binance,o,n}', '')::numeric,
                                nullif(oe.raw_payload #>> '{o,n}', '')::numeric,
                                0
                            )
                        )
                        from trading_history.order_events oe
                        where oe.bot_name = excluded.bot_name
                          and oe.position_id = excluded.position_id
                          and oe.status = 'FILLED'
                    ) end,
                    trading_history.positions.fees
                ),

                close_reason = coalesce(excluded.close_reason, trading_history.positions.close_reason),

                metadata =
                    trading_history.positions.metadata
                    || excluded.metadata
                    || case
                        when excluded.closed_at_utc is not null then
                            jsonb_strip_nulls(
                                jsonb_build_object(
                                    'exitPrice',
                                    (
                                        select coalesce(
                                            nullif(oe.raw_payload #>> '{binance,o,ap}', '')::numeric,
                                            nullif(oe.raw_payload #>> '{o,ap}', '')::numeric,
                                            nullif(oe.raw_payload #>> '{binance,o,L}', '')::numeric,
                                            nullif(oe.raw_payload #>> '{o,L}', '')::numeric,
                                            nullif(oe.raw_payload #>> '{binance,o,p}', '')::numeric,
                                            nullif(oe.raw_payload #>> '{o,p}', '')::numeric
                                        )
                                        from trading_history.order_events oe
                                        where oe.bot_name = excluded.bot_name
                                          and oe.position_id = excluded.position_id
                                          and oe.status = 'FILLED'
                                          and oe.order_type <> 'P'
                                        order by oe.occurred_at_utc desc
                                        limit 1
                                    )
                                )
                            )
                        else '{}'::jsonb
                       end;
            """,
            new
            {
                p.PositionId,
                p.SignalId,
                p.BotName,
                p.StrategyVersion,
                p.Symbol,
                p.Side,
                p.Source,
                p.Environment,
                p.Status,
                p.Quantity,
                p.EntryPrice,
                p.TakeProfitPrice,
                p.OpenedAtUtc,
                p.ClosedAtUtc,
                p.RealizedPnl,
                p.Fees,
                p.CloseReason,
                Meta = Serialize(p.Metadata)
            },
            ct);

    public Task RecordPositionEventAsync(PositionEventHistoryRecord p, CancellationToken ct)
        => Exec("""
            insert into trading_history.position_events
                (position_id, bot_name, event_type, status, occurred_at_utc,
                 price, quantity, details)
            values
                (@PositionId, @BotName, @EventType, @Status, @OccurredAtUtc,
                 @Price, @Quantity, cast(@Details as jsonb));
            """,
            new
            {
                p.PositionId,
                p.BotName,
                p.EventType,
                p.Status,
                p.OccurredAtUtc,
                p.Price,
                p.Quantity,
                Details = Serialize(p.Details)
            },
            ct);

    public Task RecordOrderEventAsync(OrderEventHistoryRecord o, CancellationToken ct)
        => Exec("""
            insert into trading_history.order_events
                (event_key, bot_name, position_id, client_order_id, exchange_order_id,
                 order_type, status, side, symbol, environment, occurred_at_utc, price,
                 quantity, executed_quantity, raw_payload)
            values
                (@EventKey, @BotName, @PositionId, @ClientOrderId, @ExchangeOrderId,
                 @OrderType, @Status, @Side, @Symbol, @Environment, @OccurredAtUtc,
                 @Price, @Quantity, @ExecutedQuantity, cast(@Raw as jsonb))
            on conflict(event_key) do nothing;
            """,
            new
            {
                o.EventKey,
                o.BotName,
                o.PositionId,
                o.ClientOrderId,
                o.ExchangeOrderId,
                o.OrderType,
                o.Status,
                o.Side,
                o.Symbol,
                o.Environment,
                o.OccurredAtUtc,
                o.Price,
                o.Quantity,
                o.ExecutedQuantity,
                Raw = Normalize(o.RawPayload)
            },
            ct);

    private async Task Exec(string sql, object args, CancellationToken ct)
    {
        await using var connection = await factory.OpenAsync(ct);

        await connection.ExecuteAsync(
            new CommandDefinition(
                sql,
                args,
                commandTimeout: factory.CommandTimeoutSeconds,
                cancellationToken: ct));
    }

    private static string Serialize(object? value)
        => JsonSerializer.Serialize(value ?? new { }, Json);

    private static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "{}";

        try
        {
            using var _ = JsonDocument.Parse(value);
            return value;
        }
        catch (JsonException)
        {
            return JsonSerializer.Serialize(new { value }, Json);
        }
    }
}
