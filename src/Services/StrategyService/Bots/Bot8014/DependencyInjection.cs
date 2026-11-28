using Microsoft.Extensions.Options;
using StrategyService.Bots.Bot8014.BollingerAdx;
using StrategyService.Bots.Bot8014.Configuration;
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

namespace StrategyService.Bots.Bot8014;

public static class DependencyInjection
{
    public static IServiceCollection AddBot8014(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<Bot8014Options>().Bind(configuration.GetSection(Bot8014Options.SectionName)).ValidateOnStart();
        services.AddSingleton<IValidateOptions<Bot8014Options>, Bot8014OptionsValidator>();
       
        services.AddSingleton<IBinanceTradingConfiguration>(sp => sp.GetRequiredService<IOptions<Bot8014Options>>().Value);

        services.AddSingleton(sp => new TpOnlyGridGapPolicy<Bot8014Options>(
            sp.GetRequiredService<IOptions<Bot8014Options>>().Value,
            sp.GetRequiredService<GridSpacingPolicy>()));

        services.AddSingleton<TpOnlyTakeProfitRepairService>();

        services.AddSingleton<IBotActivePositionProvider, Bot8014ActivePositionProvider>();
        services.AddSingleton<IBotHealingService, Bot8014HealingService>();
        if (configuration.GetValue<bool>($"{Bot8014Options.SectionName}:EnableBollingerAdxDemo"))
        {
            services.AddDemoTrailingBot<Bot8014BollingerAdxSignals, Bot8014TradeExecutor, Bot8014OrderEventHandler>("BOT8014");
        }
        else
        {
            services.AddSingleton<ITradingStrategy, Bot8014Strategy>();
            services.AddSingleton<IBotTradeExecutor, Bot8014TradeExecutor>();
            services.AddSingleton<IBotOrderEventHandler, Bot8014OrderEventHandler>();
            services.AddSingleton<ITradingSignalGenerator, Bot8014SignalGenerator>();
        }

        return services;
    }
}
