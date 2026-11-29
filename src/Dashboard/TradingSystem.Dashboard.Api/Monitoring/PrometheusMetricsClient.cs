using System.Globalization;
using System.Text.Json;

namespace TradingSystem.Dashboard.Api.Monitoring;

public sealed class PrometheusMetricsClient(HttpClient http)
{
    private const string FreshPortfolio = """(time() - trading_portfolio_snapshot_timestamp_seconds{job="strategy"} < 45)""";
    private static readonly (string Key, string Query)[] Metrics =
    [
        ("equity", Portfolio("trading_portfolio_equity")),
        ("availableMargin", Portfolio("trading_portfolio_available_margin")),
        ("openOrderMargin", Portfolio("trading_portfolio_open_order_initial_margin")),
        ("unrealizedPnl", Portfolio("trading_portfolio_unrealized_pnl")),
        ("grossNotional", Portfolio("trading_gross_notional")),
        ("realizedPnl", Portfolio("trading_portfolio_daily_realized_pnl")),
        ("drawdown", Portfolio("trading_portfolio_daily_drawdown_percent")),
        ("openPositions", Portfolio("sum by (job, instance) (trading_open_positions{job=\"strategy\"}) or (trading_portfolio_equity{job=\"strategy\"} * 0)")),
        ("signals", """sum(rate(trading_signals_received_total{job="strategy"}[5m])) * 60"""),
        ("executionFailures", """sum(rate(trading_executions_total{job="strategy",result="failure"}[5m])) * 60"""),
        ("riskBlocks", """sum(rate(trading_risk_blocks_total{job="strategy"}[5m])) * 60"""),
        ("criticalFindings", """max(trading_reconciliation_critical_findings{job="strategy"} and on (job, instance) (up{job="strategy"} == 1))"""),
        ("autoHealed", """sum(increase(trading_reconciliation_auto_healed_total{job="strategy"}[1h]))"""),
        ("failures", """sum(rate(trading_processing_failures_total{job="strategy"}[5m])) * 60"""),
        ("scrape", """min(up{job="strategy"})""")
    ];

    public async Task<object> GetAsync(int hours, CancellationToken ct)
    {
        var step = hours == 1 ? 15 : hours == 6 ? 60 : 300;
        var end = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / step * step;
        var start = end - hours * 3600L;
        var query = string.Join(" or ", Metrics.Select(m =>
            $"""label_replace(({m.Query}), "dashboard_metric", "{m.Key}", "__name__", ".*")"""));
        using var form = new FormUrlEncodedContent([
            new("query", query),
            new("start", start.ToString(CultureInfo.InvariantCulture)),
            new("end", end.ToString(CultureInfo.InvariantCulture)),
            new("step", step.ToString(CultureInfo.InvariantCulture))
        ]);
        using var response = await http.PostAsync("api/v1/query_range", form, ct);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var json = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        var root = json.RootElement;
        if (!root.TryGetProperty("status", out var status) || status.GetString() != "success" ||
            !root.TryGetProperty("data", out var data) ||
            !data.TryGetProperty("resultType", out var type) || type.GetString() != "matrix" ||
            !data.TryGetProperty("result", out var results))
            throw new JsonException("Unexpected Prometheus response.");

        var samples = results.EnumerateArray().ToDictionary(
            series => series.GetProperty("metric").GetProperty("dashboard_metric").GetString()!,
            series => series.GetProperty("values").EnumerateArray()
                .Where(point => point.GetArrayLength() == 2 && point[0].TryGetInt64(out _))
                .ToDictionary(point => point[0].GetInt64(), point =>
                    double.TryParse(point[1].GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
                        && double.IsFinite(value) ? (double?)value : null));
        return Metrics.Select(metric => new
        {
            metric.Key,
            Points = Enumerable.Range(0, checked((int)((end - start) / step + 1))).Select(index =>
            {
                var timestamp = start + index * step;
                return new { Timestamp = timestamp, Value = samples.GetValueOrDefault(metric.Key)?.GetValueOrDefault(timestamp) };
            }).ToArray()
        }).ToArray();
    }

    private static string Portfolio(string metric)
    {
        var expression = metric.Contains('{') ? metric : metric + """{job="strategy"}""";
        return $"max(({expression}) and on (job, instance) {FreshPortfolio})";
    }
}
