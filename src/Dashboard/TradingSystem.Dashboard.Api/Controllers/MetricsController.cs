using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TradingSystem.Dashboard.Api.Monitoring;

namespace TradingSystem.Dashboard.Api.Controllers;

[ApiController]
[Route("api/v1/health/metrics")]
[Authorize(Policy = "Viewer")]
[EnableRateLimiting("read")]
public sealed class MetricsController(PrometheusMetricsClient metrics, ILogger<MetricsController> logger) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAsync([FromQuery] int hours = 6, CancellationToken ct = default)
    {
        if (hours is not (1 or 6 or 24))
            return BadRequest(new ProblemDetails { Title = "Select a 1, 6 or 24 hour range." });

        try
        {
            return Ok(await metrics.GetAsync(hours, ct));
        }
        catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException or InvalidOperationException
            || ex is OperationCanceledException && !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Prometheus query failed.");
            return Problem(statusCode: 503, title: "Metrics are temporarily unavailable.");
        }
    }
}
