CREATE INDEX IF NOT EXISTS ix_order_events_position_fills
    ON trading_history.order_events (bot_name, position_id, environment, symbol, occurred_at_utc)
    WHERE position_id IS NOT NULL;
