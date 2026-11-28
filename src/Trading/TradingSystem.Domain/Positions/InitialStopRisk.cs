namespace TradingSystem.Domain.Positions;

public static class InitialStopRisk
{
    private const decimal EstimatedRoundTripCostRate = 0.001m;

    public static decimal LimitQuantity(decimal requested, decimal budget, decimal stopDistance, decimal tickSize, decimal price)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(budget);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(stopDistance);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(price);

        var costPerUnit = stopDistance + tickSize + price * EstimatedRoundTripCostRate;
        return Math.Min(requested, budget / costPerUnit);
    }
}
