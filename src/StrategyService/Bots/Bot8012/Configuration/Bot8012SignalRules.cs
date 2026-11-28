namespace StrategyService.Bots.Bot8012.Configuration;

public sealed class Bot8012SignalRules
{
    public bool Enabled { get; set; } = true;

    public bool RequireBollingerBreakout { get; set; } = true;

    public bool RequireSmmaAlignment { get; set; } = false;

    public bool RequireAlligatorAlignment { get; set; } = true;
}
