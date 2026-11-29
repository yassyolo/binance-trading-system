using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using StrategyService.Bots.Bot8011;
using StrategyService.Bots.Bot8012;
using StrategyService.Bots.Bot8013;
using StrategyService.Bots.Bot8014;
using StrategyService.Bots.Bot8015;
using StrategyService.Bots.Bot8016;
using StrategyService.Reliability;
using StrategyService.Runtime;
using StrategyService.Services.Configuration;
using StrategyService.Signals;
using StrategyService.Subscribers;
using TradingSystem.Application;
using TradingSystem.Application.Engine.Contracts;
using TradingSystem.Application.Execution;
using TradingSystem.Application.Execution.Contracts;
using TradingSystem.Application.Positions.Contracts;
using TradingSystem.Binance;
using TradingSystem.HistoricalDatabase;
using TradingSystem.Infrastructure;
using TradingSystem.Observability;
using TradingSystem.Operations;
using TradingSystem.Persistence.PostgreSql;
using TradingSystem.Persistence.PostgreSql.Portfolio;
using TradingSystem.PortfolioManagement.Provider;
using TradingSystem.RiskManagement.Contracts;
using TradingSystem.Prometheus;
using TradingSystem.Reconciliation;
using TradingSystem.Reconciliation.Contracts;
using TradingSystem.Redis;
using TradingSystem.RiskManagement;
using TradingSystem.Signals;
using TradingSystem.Strategies.Alligator;
using TradingSystem.Strategies.Grid;
using TradingSystem.Strategies.Protection;
using TradingSystem.StrategyPlugins.Loading;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddTradingInfrastructure();
builder.Services.AddTradingObservability(builder.Configuration);
builder.Services.AddTradingApplication(builder.Configuration);
builder.Services.AddSingleton<ITradingSignalHandler, TradingSignalHandler>();
builder.Services.AddStrategyPluginSystem(builder.Configuration);
builder.Services.TryAddSingleton<ITradingSignalContextAccessor, TradingSignalContextAccessor>();
builder.Services.RemoveAll<ITradeExecutor>();
builder.Services.AddSingleton<ITradeExecutor, EnvironmentAwareTradeExecutor>();
builder.Services.RemoveAll<IActivePositionProvider>();
builder.Services.AddSingleton<IActivePositionProvider, EnvironmentAwareActivePositionProvider>();
builder.Services.AddTradingRedis(builder.Configuration, subscribeToSignals: true);
builder.Services.AddBinanceFutures(builder.Configuration);
builder.Services.AddTradingSignals(builder.Configuration);
builder.Services.AddPostgresTradingHistory(builder.Configuration);
builder.Services.AddServiceHeartbeat(builder.Configuration, "StrategyService");
builder.Services.AddBotRuntimeOrchestration(builder.Configuration);
builder.Services.AddCentralRiskManagement(builder.Configuration);
builder.Services.AddSingleton<IPortfolioAccountSource, BinancePortfolioAccountSource>();
builder.Services.AddSingleton<IPortfolioEquityPeakStore, PostgresPortfolioEquityPeakStore>();
builder.Services.AddSingleton<IEntryStopRiskSource, BotEntryStopRiskSource>();
builder.Services.AddSingleton<IRiskAdmissionReservationStore, PostgresRiskAdmissionReservationStore>();
builder.Services.AddTradingReconciliation(builder.Configuration);
builder.Services.AddHostedService<ReconciliationWorker>();

builder.Services.AddOptions<TelegramOptions>().Bind(builder.Configuration.GetSection(TelegramOptions.SectionName)).ValidateOnStart();
builder.Services.AddSingleton<IValidateOptions<TelegramOptions>, TelegramOptionsValidator>();
builder.Services.AddHttpClient<TelegramNotificationService>(client => client.Timeout = TimeSpan.FromSeconds(3))
    .RemoveAllLoggers();
builder.Services.AddSingleton<TelegramOperationalAlerts>();
builder.Services.AddSingleton<TelegramTradingEngineNotifier>();
builder.Services.AddSingleton<ITradingEngineNotifier, TradingEngineHistoryNotifier>();

builder.Services.AddSingleton<IExchangeStateProvider, BinanceExchangeStateProvider>();
builder.Services.AddSingleton<IHealingActionExecutor, SafeHealingActionExecutor>();
builder.Services.AddSingleton<LivePositionLifecycleRecorder>();
builder.Services.AddHostedService<PositionHistoryProjectionRepairWorker>();

builder.Services.AddSingleton<GridSpacingPolicy>();
builder.Services.AddSingleton<Stop3Policy>();
builder.Services.AddSingleton<AlligatorEntryPolicy>();

builder.Services.AddBot8011(builder.Configuration);
builder.Services.AddBot8012(builder.Configuration);
builder.Services.AddBot8013(builder.Configuration);
builder.Services.AddBot8014(builder.Configuration);
builder.Services.AddBot8015(builder.Configuration);
builder.Services.AddBot8016(builder.Configuration);

builder.Services.AddHostedService<UserStreamOrderSubscriber>();
builder.Services.AddHostedService<HealingSnapshotSubscriber>();
builder.Services.AddHostedService<InternalSignalMarketSubscriber>();

builder.Services.AddHistoricalDatabase(builder.Configuration);
builder.Services.AddTradingPrometheus(builder.Configuration);

await builder.Build().RunAsync();
