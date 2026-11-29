using TradingSystem.Dashboard.Application.Models.Enums;

namespace TradingSystem.Dashboard.Application.Models.Bots;

public sealed record BotCommandRequest(
    BotCommandType Command,
    string Reason);
