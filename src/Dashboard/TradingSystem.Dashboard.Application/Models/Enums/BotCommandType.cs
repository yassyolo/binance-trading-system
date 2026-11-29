namespace TradingSystem.Dashboard.Application.Models.Enums;

public enum BotCommandType 
{ 
    Start,
    Stop, 
    Pause,
    Resume, 
    EmergencyStop,
    ClosePosition,
    CancelTakeProfit, 
    RecreateTakeProfit 
}