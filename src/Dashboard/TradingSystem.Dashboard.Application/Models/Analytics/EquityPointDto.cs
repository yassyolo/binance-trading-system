namespace TradingSystem.Dashboard.Application.Models.Analytics;

public sealed record EquityPointDto(
    DateTime TimeUtc, 
    decimal Equity, 
    decimal DrawdownPercent);