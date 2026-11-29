using global::Prometheus;

namespace TradingSystem.Prometheus.PrometheusMetrics;

public sealed class TradingMetrics
{
    public Counter SignalsReceived { get; } = Metrics.CreateCounter(
        "trading_signals_received_total",
        "Trading signals received by the strategy service.",
        new CounterConfiguration { LabelNames = ["bot", "symbol", "side", "source"] });

    public Counter Decisions { get; } = Metrics.CreateCounter(
        "trading_strategy_decisions_total",
        "Strategy decisions.",
        new CounterConfiguration { LabelNames = ["bot", "symbol", "side", "decision"] });

    public Counter Executions { get; } = Metrics.CreateCounter(
        "trading_executions_total",
        "Trading execution outcomes.",
        new CounterConfiguration { LabelNames = ["bot", "symbol", "side", "result"] });

    public Counter OrderEvents { get; } = Metrics.CreateCounter(
        "trading_order_events_total",
        "Binance user-stream order events.",
        new CounterConfiguration { LabelNames = ["bot", "symbol", "role", "status"] });

    public Counter ProcessingFailures { get; } = Metrics.CreateCounter(
        "trading_processing_failures_total",
        "Signal or order processing failures.",
        new CounterConfiguration { LabelNames = ["component", "bot", "exception"] });

    public Gauge PortfolioSnapshotTimestamp { get; } = Metrics.CreateGauge(
        "trading_portfolio_snapshot_timestamp_seconds",
        "Unix timestamp of the Binance account data used by the exporter.");

    public Gauge PortfolioAvailableMargin { get; } = Metrics.CreateGauge(
        "trading_portfolio_available_margin",
        "Current free margin reported by Binance.");

    public Counter RiskBlocks { get; } = Metrics.CreateCounter(
        "trading_risk_blocks_total", "Entry attempts blocked by central risk.");

    public Gauge ReconciliationCriticalFindings { get; } = Metrics.CreateGauge(
        "trading_reconciliation_critical_findings", "Critical findings detected in the latest completed reconciliation cycle.",
        new GaugeConfiguration { SuppressInitialValue = true });

    public Counter ReconciliationAutoHealed { get; } = Metrics.CreateCounter(
        "trading_reconciliation_auto_healed_total", "Reconciliation findings corrected automatically.");

    public Gauge PortfolioOpenOrderMargin { get; } = Metrics.CreateGauge(
        "trading_portfolio_open_order_initial_margin", "Binance initial margin held by open orders.");

    public Gauge PortfolioEquity { get; } = Metrics.CreateGauge(
        "trading_portfolio_equity",
        "Current estimated portfolio equity.");

    public Gauge PortfolioUnrealizedPnl { get; } = Metrics.CreateGauge(
        "trading_portfolio_unrealized_pnl",
        "Current portfolio unrealized PnL.");

    public Gauge PortfolioDailyRealizedPnl { get; } = Metrics.CreateGauge(
        "trading_portfolio_daily_realized_pnl",
        "Current UTC-day realized PnL.");

    public Gauge PortfolioDrawdownPercent { get; } = Metrics.CreateGauge(
        "trading_portfolio_daily_drawdown_percent",
        "Current UTC-day drawdown percentage.");

    public Gauge OpenPositions { get; } = Metrics.CreateGauge(
        "trading_open_positions",
        "Open positions.",
        new GaugeConfiguration { LabelNames = ["bot", "symbol", "side"] });

    public Gauge GrossNotional { get; } = Metrics.CreateGauge(
        "trading_gross_notional",
        "Gross portfolio notional.");

    public Gauge NetNotionalBySymbol { get; } = Metrics.CreateGauge(
        "trading_symbol_net_notional",
        "Net notional by symbol.",
        new GaugeConfiguration { LabelNames = ["symbol"] });   
}