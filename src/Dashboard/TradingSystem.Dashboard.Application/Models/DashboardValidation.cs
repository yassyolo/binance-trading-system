using TradingSystem.Dashboard.Application.Models.Backtesting;
using TradingSystem.Dashboard.Application.Models.Bots;
using TradingSystem.Dashboard.Application.Models.Enums;

namespace TradingSystem.Dashboard.Application.Models;

public static class DashboardValidation
{
    public static void Validate(BotCommandRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.Reason)) 
            throw new ArgumentException("A command reason is required.");
       
        if (r.Command is not (BotCommandType.Start or BotCommandType.Stop))
            throw new ArgumentException("Only Start and Stop are supported.");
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
