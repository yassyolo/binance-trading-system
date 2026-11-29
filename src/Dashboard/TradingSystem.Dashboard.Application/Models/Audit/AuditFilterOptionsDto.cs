namespace TradingSystem.Dashboard.Application.Models.Audit;

public sealed record AuditFilterOptionsDto(
    IReadOnlyCollection<string> Actors,
    IReadOnlyCollection<string> Actions);
