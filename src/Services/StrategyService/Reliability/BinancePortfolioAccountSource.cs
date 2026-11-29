using Microsoft.Extensions.Options;
using TradingSystem.Application.Time;
using TradingSystem.Binance.Configuration;
using TradingSystem.Binance.Orders.Contracts;
using TradingSystem.Domain.Enums;
using TradingSystem.Observability.Environment;
using TradingSystem.PortfolioManagement.Configuration;
using TradingSystem.PortfolioManagement.Models;
using TradingSystem.PortfolioManagement.Provider;

namespace StrategyService.Reliability;

public sealed class BinancePortfolioAccountSource(
    IBinanceFuturesOrderClient orders,
    IOptions<BinanceFuturesOptions> binance,
    IOptions<PortfolioOptions> portfolio,
    ITradingEnvironmentProvider environment,
    IClock clock) : IPortfolioAccountSource
{
    public string EnvironmentName => environment.EnvironmentName.ToUpperInvariant() switch
    {
        "DEMO" => "Demo",
        "PRODUCTION" => "Production",
        _ => throw new InvalidOperationException("Unsupported portfolio trading environment.")
    };
    public string Scope => $"{new Uri(binance.Value.BaseUrl).Authority}/{EnvironmentName}/{portfolio.Value.AccountId}";

    public async Task<PortfolioAccountSnapshot> GetAccountAsync(CancellationToken ct)
    {
        var endpoint = new Uri(binance.Value.BaseUrl);
        var expectedEnvironment = endpoint.Host switch
        {
            "demo-fapi.binance.com" or "testnet.binancefuture.com" => "Demo",
            "fapi.binance.com" => "Production",
            _ => throw new InvalidOperationException("The Binance portfolio endpoint is not recognized.")
        };
        if (endpoint.Scheme != Uri.UriSchemeHttps ||
            !expectedEnvironment.Equals(EnvironmentName, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The Binance endpoint does not match the configured trading environment.");

        var observedAt = clock.UtcNow;
        var account = await orders.GetAccountRiskAsync(portfolio.Value.CollateralAsset, ct);
        var scope = $"{Scope}/{account.Currency}";
        var positions = account.Positions.Select(position =>
        {
            var side = position.Side switch
            {
                "LONG" when position.Quantity > 0 => PositionSide.Long,
                "SHORT" when position.Quantity < 0 => PositionSide.Short,
                _ => throw new InvalidOperationException("Binance returned exposure incompatible with hedge mode.")
            };
            if (string.IsNullOrWhiteSpace(position.Symbol))
                throw new InvalidOperationException("Binance returned a position without a symbol.");
            return new PortfolioAccountPosition(position.Symbol, side, Math.Abs(position.Quantity));
        }).ToArray();

        return new(scope, observedAt, account.Equity, account.AvailableMargin,
            account.UnrealizedPnl, account.InitialMargin, account.OpenOrderInitialMargin, positions);
    }

    public async Task<IReadOnlyCollection<PortfolioProtectiveStop>> GetStopsAsync(string symbol, CancellationToken ct)
    {
        var open = await orders.GetOpenAlgoOrdersAsync(symbol, ct);
        return open.Where(o => o.Symbol == symbol && o.Status == "NEW" && o.OrderType == "STOP_MARKET"
                && o.WorkingType == "MARK_PRICE" && o.TriggerPrice > 0 && o.Quantity > 0
                && (o.PositionSide, o.Side) is ("LONG", "SELL") or ("SHORT", "BUY"))
            .Select(o => new PortfolioProtectiveStop(o.AlgoOrderId,
                o.PositionSide == "LONG" ? PositionSide.Long : PositionSide.Short, o.Quantity, o.TriggerPrice))
            .ToArray();
    }
}
