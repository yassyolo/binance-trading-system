BEGIN;

DELETE FROM trading_dashboard.bot_commands AS command
USING trading_dashboard.bot_configurations AS bot
WHERE command.bot_name = bot.bot_name
  AND bot.environment = 'Paper'
  AND command.status IN ('Pending', 'Processing');

DELETE FROM trading_dashboard.bot_configurations WHERE environment = 'Paper';

ALTER TABLE trading_dashboard.bot_configurations
    DROP CONSTRAINT IF EXISTS ck_bot_configuration_environment,
    DROP CONSTRAINT IF EXISTS bot_configurations_environment_check,
    ADD CONSTRAINT ck_bot_configuration_environment CHECK (environment IN ('Demo', 'Production'));

DELETE FROM trading_history.position_events AS event
USING trading_history.positions AS position
WHERE event.position_id = position.position_id AND position.environment = 'Paper';

DELETE FROM trading_history.positions WHERE environment = 'Paper';
DELETE FROM trading_history.order_events WHERE environment = 'Paper';
DELETE FROM trading_history.strategy_decisions WHERE environment = 'Paper';
DELETE FROM trading_history.signals WHERE environment = 'Paper';
DELETE FROM trading_event_store.events WHERE aggregate_type = 'PaperPosition';

DROP TABLE IF EXISTS trading_replay.results, trading_replay.steps, trading_replay.checkpoints, trading_replay.jobs;
DROP SCHEMA IF EXISTS trading_replay;
DROP TABLE IF EXISTS trading_paper.reset_events, trading_paper.positions;
DROP SCHEMA IF EXISTS trading_paper;

COMMENT ON TABLE trading_event_store.events IS
'Append-only domain and integration event log. Operational state tables remain the read-model source of truth; this table provides traceability and timeline reconstruction.';

COMMIT;
