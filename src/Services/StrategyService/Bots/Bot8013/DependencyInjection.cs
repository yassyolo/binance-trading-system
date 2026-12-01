using Microsoft.Extensions.Options;
using StrategyService.Bots.Bot8013.Configuration;
using StrategyService.Bots.Bot8013.NarrowRange;
using StrategyService.Bots.Common.Trailing;
using StrategyService.Bots.Common.TpOnlyGrid;
using TradingSystem.Application.Execution.Contracts;
using TradingSystem.Application.Healing.Contracts;
using TradingSystem.Application.Orders;
using TradingSystem.Application.Positions.Contracts;
using TradingSystem.Application.Strategies.Contracts;
using TradingSystem.Binance.Startup;
using TradingSystem.Signals.Abstractions;
using TradingSystem.Strategies.Grid;

namespace StrategyService.Bots.Bot8013;

public static class DependencyInjection
{
    public static IServiceCollection AddBot8013(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<Bot8013Options>().Bind(configuration.GetSection(Bot8013Options.SectionName))
            .Validate(options => !options.EnableNarrowRangeProduction ||
                (configuration.GetValue<bool>("CentralRisk:Enabled") && configuration.GetValue<bool>("Portfolio:Enabled")),
                "BOT8013 Production narrow-range entries require central risk management and portfolio tracking.")
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<Bot8013Options>, Bot8013OptionsValidator>();
        services.AddSingleton<IBinanceTradingConfiguration>(sp => sp.GetRequiredService<IOptions<Bot8013Options>>().Value);
        services.AddSingleton(sp => new TpOnlyGridGapPolicy<Bot8013Options>(
            sp.GetRequiredService<IOptions<Bot8013Options>>().Value,
            sp.GetRequiredService<GridSpacingPolicy>()));

        services.AddSingleton<TpOnlyTakeProfitRepairService>();

        services.AddSingleton<IBotActivePositionProvider, Bot8013ActivePositionProvider>();
        services.AddSingleton<IBotHealingService, Bot8013HealingService>();
        if (configuration.GetValue<bool>($"{Bot8013Options.SectionName}:EnableNarrowRangeDemo") ||
            configuration.GetValue<bool>($"{Bot8013Options.SectionName}:EnableNarrowRangeProduction"))
        {
            services.AddDemoTrailingBot<Bot8013NarrowRangeSignals, Bot8013TradeExecutor, Bot8013OrderEventHandler>("BOT8013");
        }
        else
        {
            services.AddSingleton<ITradingStrategy, Bot8013Strategy>();
            services.AddSingleton<IBotTradeExecutor, Bot8013TradeExecutor>();
            services.AddSingleton<IBotOrderEventHandler, Bot8013OrderEventHandler>();
            services.AddSingleton<ITradingSignalGenerator, Bot8013SignalGenerator>();
        }

        return services;
    }
}
