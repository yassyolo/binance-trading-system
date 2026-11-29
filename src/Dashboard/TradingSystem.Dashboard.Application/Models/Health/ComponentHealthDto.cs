namespace TradingSystem.Dashboard.Application.Models.Health;

public sealed record ComponentHealthDto(string Component, string Status, DateTime? LastSeenUtc, string? Details);

