using TradingSystem.Domain.Enums;

namespace TradingSystem.RiskManagement.Models;

public sealed record RiskAdmissionReservation(
    string SignalId,
    string BotName,
    string Symbol,
    PositionSide Side,
    decimal Quantity,
    decimal Notional,
    DateTime ExpiresAtUtc,
    decimal RequiredMargin = 0,
    decimal StopRisk = 0);

public sealed record EntryStopRisk(decimal StopDistance, decimal? ExecutorQuantity = null, int ExchangeLeverage = 0);
