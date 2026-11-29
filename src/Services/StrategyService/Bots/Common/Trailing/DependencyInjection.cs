using TradingSystem.Application.Execution.Contracts;
using TradingSystem.Application.Orders;
using TradingSystem.Application.Strategies.Contracts;
using TradingSystem.Signals.Abstractions;
using TradingSystem.Signals.Configuration;

namespace StrategyService.Bots.Common.Trailing;

internal static class DependencyInjection
{
    public static void AddDemoTrailingBot<TSignals, TLegacyExecutor, TLegacyEvents>(this IServiceCollection services, string botName, string candleInterval = "1h")
        where TSignals : HourlyTrailingSignals
        where TLegacyExecutor : class, IBotTradeExecutor
        where TLegacyEvents : class, IBotOrderEventHandler
    {
        services.AddSingleton<TSignals>();
        services.AddSingleton<TLegacyExecutor>();
        services.AddSingleton<TLegacyEvents>();
        services.AddSingleton<DemoTrailingExecutor<TSignals, TLegacyExecutor, TLegacyEvents>>();
        services.AddSingleton<ITradingStrategy>(sp => sp.GetRequiredService<TSignals>());
        services.AddSingleton<ITradingSignalGenerator>(sp => sp.GetRequiredService<TSignals>());
        services.AddSingleton<IBotTradeExecutor>(sp => sp.GetRequiredService<DemoTrailingExecutor<TSignals, TLegacyExecutor, TLegacyEvents>>());
        services.AddSingleton<IBotOrderEventHandler>(sp => sp.GetRequiredService<DemoTrailingExecutor<TSignals, TLegacyExecutor, TLegacyEvents>>());
        services.AddHostedService<DemoTrailingWorker<TSignals, TLegacyExecutor, TLegacyEvents>>();
        services.PostConfigure<SignalGenerationOptions>(settings =>
        {
            if (settings.Bots.TryGetValue(botName, out var signalOptions))
                signalOptions.Interval = candleInterval;
        });
    }
}
