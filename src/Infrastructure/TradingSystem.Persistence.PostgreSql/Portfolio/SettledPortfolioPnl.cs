
namespace TradingSystem.Persistence.PostgreSql.Portfolio;

internal static class SettledPortfolioPnl
{
    // Live position projections may arrive before the final fill economics.
    public const string ClosedToday = """
        with closed_today as (
            select p.position_id, p.closed_at_utc,
                   coalesce(p.realized_pnl, fills.net_pnl) as realized_pnl
            from trading_history.positions p
            left join lateral (
                select sum(
                    (fill.data->>'rp')::numeric
                    - case when fill.data->>'N' in ('USDC', 'USDT')
                        and fill.data->>'n' ~ '^[0-9]+([.][0-9]+)?$'
                        then (fill.data->>'n')::numeric
                        else 0 end
                ) as net_pnl
                from (
                    select e.order_type, coalesce(e.raw_payload #> '{binance,o}', e.raw_payload->'o') as data
                    from trading_history.order_events e
                    where e.bot_name = p.bot_name
                      and e.position_id = p.position_id
                      and e.environment = p.environment
                      and e.symbol = p.symbol
                      and e.occurred_at_utc >= p.opened_at_utc - interval '5 minutes'
                      and e.occurred_at_utc <= @AsOfUtc
                ) fill
                where p.realized_pnl is null
                  and fill.data->>'x' = 'TRADE'
                  and fill.data->>'rp' ~ '^-?[0-9]+([.][0-9]+)?$'
                  and fill.data->>'l' ~ '^[0-9]+([.][0-9]+)?$'
                having sum(case when fill.order_type in ('TP', 'SL', 'S3', 'STOP3', 'CL')
                                then (fill.data->>'l')::numeric else 0 end) >= p.quantity
                   and p.quantity > 0
            ) fills on p.realized_pnl is null
            where p.status = 'Closed'
              and p.environment = @Environment
              and p.closed_at_utc >= @DayStartUtc
              and p.closed_at_utc <= @AsOfUtc
        )
        """;
}

