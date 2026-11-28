using TradingSystem.Dashboard.Contracts.Models.Backtesting;
using TradingSystem.Dashboard.Contracts.Models.Bots;
using TradingSystem.Dashboard.Contracts.Models.Enums;

namespace TradingSystem.Dashboard.Application.Models;

public static class DashboardValidation
{
    public static void Validate(BotCommandRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.Reason)) 
            throw new ArgumentException("A command reason is required.");
       
        if (r.Command is BotCommandType.EmergencyStop 
            or BotCommandType.ClosePosition 
            or BotCommandType.CancelTakeProfit 
            or BotCommandType.RecreateTakeProfit 
            && !r.Confirmed)
            throw new ArgumentException("This trading action requires explicit confirmation.");
        
        if (r.Command is BotCommandType.ClosePosition 
            or BotCommandType.CancelTakeProfit 
            or BotCommandType.RecreateTakeProfit 
            && string.IsNullOrWhiteSpace(r.PositionId))
            throw new ArgumentException("PositionId is required.");
    }
    
    public static void Validate(BacktestRequest r)
    {
        if (r.ToUtc <= r.FromUtc) 
            throw new ArgumentException("Backtest period is invalid.");
        
        if (r.InitialBalance <= 0) 
            throw new ArgumentException("Initial balance must be positive.");
        
        if (r.CommissionPercent < 0 || r.SlippagePercent < 0) 
            throw new ArgumentException("Costs cannot be negative.");
    }
}
