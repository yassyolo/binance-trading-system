using Microsoft.Extensions.Options;

namespace TradingSystem.PortfolioManagement.Configuration;

public sealed class PortfolioOptionsValidator : IValidateOptions<PortfolioOptions>
{
    public ValidateOptionsResult Validate(string? name, PortfolioOptions options)
    {
        var e = new List<string>();

        if (string.IsNullOrWhiteSpace(options.AccountId) || options.AccountId.Contains('/'))
            e.Add("AccountId must be nonempty and cannot contain '/'.");
        if (options.CollateralAsset is not ("USDC" or "USDT"))
            e.Add("CollateralAsset must be USDC or USDT.");
        if (options.MaximumAccountSnapshotAgeSeconds is < 1 or > 60)
            e.Add("MaximumAccountSnapshotAgeSeconds must be between 1 and 60.");
        if (options.PositionQuantityTolerance is < 0 or > 0.00000001m)
            e.Add("PositionQuantityTolerance must be between 0 and 0.00000001.");

        if (options.SnapshotCacheMilliseconds < 0)
            e.Add("SnapshotCacheMilliseconds cannot be negative.");

        if (options.LoadRetryCount is < 0 or > 10)
            e.Add("LoadRetryCount must be between 0 and 10.");

        if (options.LoadRetryDelayMilliseconds is < 0 or > 30_000)
            e.Add("LoadRetryDelayMilliseconds must be between 0 and 30000.");

        if (options.Bots.Any(string.IsNullOrWhiteSpace))
            e.Add("Portfolio bot names cannot be empty.");

        if (options.Bots.Count != options.Bots.Distinct(StringComparer.OrdinalIgnoreCase).Count())
            e.Add("Portfolio bot names must be unique.");

        return e.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(e);
    }
}
