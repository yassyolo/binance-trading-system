using System.Collections.Concurrent;
using TradingSystem.RiskManagement.Contracts;
using TradingSystem.RiskManagement.Models;

namespace TradingSystem.RiskManagement.Services;

public sealed class InMemoryRiskAdmissionReservationStore : IRiskAdmissionReservationStore
{
    private readonly ConcurrentDictionary<string, RiskAdmissionReservation> _reservations = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyCollection<RiskAdmissionReservation> GetActive(DateTime nowUtc)
    {
        var active = new List<RiskAdmissionReservation>();
        foreach (var item in _reservations)
        {
            if (item.Value.ExpiresAtUtc > nowUtc)
                active.Add(item.Value);
            else
                _reservations.TryRemove(item);
        }
        return active;
    }

    public void Add(RiskAdmissionReservation reservation)
    {
        ArgumentNullException.ThrowIfNull(reservation);
        ArgumentException.ThrowIfNullOrWhiteSpace(reservation.SignalId);
        _reservations[reservation.SignalId] = reservation;
    }

    public bool RemoveBySignalId(string signalId)
        => !string.IsNullOrWhiteSpace(signalId) && _reservations.TryRemove(signalId, out _);
}
