namespace TradingSystem.Dashboard.Contracts.Models.Optimization;

public sealed record WalkForwardWindowDto(
    int WindowNumber,
    DateTime TrainFromUtc,
    DateTime TrainToUtc,
    DateTime TestFromUtc,
    DateTime TestToUtc,
    IReadOnlyDictionary<string, string> SelectedParameters,
    decimal InSampleScore,
    decimal OutOfSampleScore,
    decimal InSampleNetProfit,
    decimal OutOfSampleNetProfit,
    decimal InSampleDrawdownPercent,
    decimal OutOfSampleDrawdownPercent,
    decimal InSampleWinRatePercent,
    decimal OutOfSampleWinRatePercent,
    int InSampleTrades,
    int OutOfSampleTrades);
