using Microsoft.Extensions.Options;
using TradingSystem.BotRuntime.Configuration.Contracts;
using TradingSystem.RiskManagement.Configuration;
using TradingSystem.RiskManagement.Contracts;
using TradingSystem.RiskManagement.Models;

namespace TradingSystem.RiskManagement.Services;

public sealed class ConfiguredRiskOrderSizingProvider(
    IBotRuntimeConfigurationProvider configProvider,
    IOptions<CentralRiskOptions> options) 
    : IRiskOrderSizingProvider
{
    private readonly CentralRiskOptions _options = options.Value;

    public async Task<RiskOrderSize?> GetAsync(string botName, CancellationToken ct)
    {
        _options.BotProfiles.TryGetValue(botName, out var profile);
        var config = await configProvider.GetAsync(botName, ct);
        if (config is not null)
            return config.Quantity > 0 && config.Leverage is >= 1 and <= 125
                ? new RiskOrderSize(config.Quantity, config.Leverage, profile?.MaximumNotional)
                : null;

        return profile is null ? null : new RiskOrderSize(profile.Quantity, profile.Leverage, profile.MaximumNotional);
    }
}
