namespace TradingSystem.Dashboard.Application.Models.Jobs;

public sealed record JobAcceptedDto(Guid JobId, string Type, string Status, DateTime CreatedAtUtc);
