BEGIN;

DELETE FROM trading_dashboard.jobs WHERE type IN ('Optimization', 'WalkForward');
DELETE FROM trading.performance_runs WHERE run_type IN ('Optimization', 'WalkForward');

DROP TABLE IF EXISTS trading.optimization_trials, trading.walk_forward_windows;

COMMIT;
