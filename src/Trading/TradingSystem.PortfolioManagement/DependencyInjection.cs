using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TradingSystem.PortfolioManagement.Configuration;
using TradingSystem.PortfolioManagement.Provider;

namespace TradingSystem.PortfolioManagement;

public static class DependencyInjection
{
    public static IServiceCollection AddPortfolioManagement(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<PortfolioOptions>().Bind(configuration.GetSection(PortfolioOptions.SectionName)).ValidateOnStart();
        services.AddSingleton<IValidateOptions<PortfolioOptions>, PortfolioOptionsValidator>();

        services.AddSingleton<IPortfolioSnapshotProvider, PortfolioSnapshotProvider>();

        return services;
    }
}