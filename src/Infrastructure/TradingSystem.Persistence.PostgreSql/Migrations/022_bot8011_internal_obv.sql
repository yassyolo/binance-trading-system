update trading_dashboard.bot_configurations
set strategy_type = 'ObvTrend',
    signal_source = 'Internal',
    version = version + 1,
    updated_at_utc = now(),
    updated_by = 'migration-022'
where bot_name = 'BOT8011'
  and symbol = 'BTCUSDC'
  and (strategy_type, signal_source) is distinct from ('ObvTrend', 'Internal');
