namespace TradingSystem.PortfolioManagement.Configuration;

public sealed class PortfolioOptions
{
    public const string SectionName = "Portfolio";

    public bool Enabled { get; set; } = true;
    
    public string AccountId { get; set; } = "default";
    public string CollateralAsset { get; set; } = "USDC";
    public int MaximumAccountSnapshotAgeSeconds { get; set; } = 10;
    public decimal PositionQuantityTolerance { get; set; } = 0.00000001m;
    
    public int SnapshotCacheMilliseconds { get; set; } = 500;
    
    public int LoadRetryCount { get; set; } = 2;
    
    public int LoadRetryDelayMilliseconds { get; set; } = 250;
    
    public List<string> Bots { get; set; } = [];
}