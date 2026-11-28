namespace TradingSystem.Application.Risk.Contracts;

public interface IRiskAdmissionLifecycle
{
    Task CompleteAsync(string signalId, bool executionSucceeded, bool executionAttempted, CancellationToken ct);
}
