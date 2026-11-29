using TradingSystem.RiskManagement.Models;

namespace TradingSystem.RiskManagement.Contracts;

public interface IRiskAdmissionReservationStore
{
    Task<IAsyncDisposable?> AcquireAsync(bool wait, CancellationToken ct);
    Task<IReadOnlyCollection<RiskAdmissionReservation>> GetActiveAsync(DateTime nowUtc, CancellationToken ct);
    Task AddAsync(RiskAdmissionReservation reservation, CancellationToken ct);
    Task<bool> RemoveBySignalIdAsync(string signalId, CancellationToken ct);
}
