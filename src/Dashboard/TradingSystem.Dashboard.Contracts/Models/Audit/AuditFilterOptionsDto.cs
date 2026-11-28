namespace TradingSystem.Dashboard.Contracts.Models.Audit;

public sealed record AuditFilterOptionsDto(
    IReadOnlyCollection<string> Actors,
    IReadOnlyCollection<string> Actions);
