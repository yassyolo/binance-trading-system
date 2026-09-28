using Microsoft.Extensions.Options;
using TradingSystem.Application.Positions.Contracts;
using TradingSystem.BotRuntime.Configuration.Contracts;
using TradingSystem.Domain.Positions;
using TradingSystem.Reconciliation.Configuration;
using TradingSystem.Reconciliation.Contracts;
using TradingSystem.Reconciliation.Models;
using TradingSystem.Reconciliation.Models.Enums;

namespace TradingSystem.Reconciliation.Services;

public sealed class PositionReconciliationService(
    IOptions<ReconciliationOptions> options,
    IPositionStore positionStore,
    IExchangeStateProvider exchangeStateProvider,
    IHealingActionExecutor healerExecutor,
    IReconciliationFindingStore reconciliationFindingStore,
    IBotRuntimeConfigurationProvider configProvider)
{
    private readonly ReconciliationOptions _options = options.Value;

    public async Task<ReconciliationRunResult> RunAsync(CancellationToken ct)
    {
        var startedAtUtc = DateTime.UtcNow;
        var findings = new List<ReconciliationFinding>();
        var evaluatedSymbols = new List<string>();

        var liveBots = await ResolveLiveBotsAsync(ct);
        if (liveBots.Count == 0)
        {
            var emptyResult = new ReconciliationRunResult(startedAtUtc, DateTime.UtcNow, findings, 0)
            {
                EvaluatedSymbols = []
            };

            await reconciliationFindingStore.SaveRunAsync(emptyResult, ct);
            return emptyResult;
        }

        foreach (var symbol in _options.Symbols.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            ct.ThrowIfCancellationRequested();

            var remotePositions = await exchangeStateProvider.GetAsync(symbol, ct);
            var localPositions = await LoadLocalPositionsAsync(symbol, liveBots, ct);

            DetectPositionQuantityFindings(symbol, localPositions, remotePositions.Positions, findings);
            DetectLocalPositionAndProtectiveOrderFindings(localPositions, remotePositions, findings);
            DetectOrphanOrders(symbol, localPositions, remotePositions.Orders, findings);

            evaluatedSymbols.Add(symbol);
        }

        var healedCount = await ExecuteAllowedHealingActionsAsync(findings, ct);

        var result = new ReconciliationRunResult(startedAtUtc, DateTime.UtcNow, findings, healedCount)
        {
            EvaluatedSymbols = evaluatedSymbols
        };

        await reconciliationFindingStore.SaveRunAsync(result, ct);
        return result;
    }

    private async Task<IReadOnlyCollection<string>> ResolveLiveBotsAsync(CancellationToken ct)
    {
        var result = new List<string>();

        foreach (var bot in _options.Bots.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            ct.ThrowIfCancellationRequested();

            var config = await configProvider.GetAsync(bot, ct);
            if (config is null)
                continue;

            if (config.Environment.Equals("Demo", StringComparison.OrdinalIgnoreCase) ||
                config.Environment.Equals("Production", StringComparison.OrdinalIgnoreCase))
            {
                result.Add(bot);
            }
        }

        return result;
    }

    private async Task<IReadOnlyList<BotPosition>> LoadLocalPositionsAsync(
        string symbol,
        IReadOnlyCollection<string> liveBots,
        CancellationToken ct)
    {
        var result = new List<BotPosition>();

        foreach (var bot in liveBots)
        {
            ct.ThrowIfCancellationRequested();

            var positions = await positionStore.GetAllAsync(bot, ct);
            result.AddRange(positions.Where(p =>
                !p.Closed &&
                p.RemainingQuantity > 0 &&
                p.Symbol.Equals(symbol, StringComparison.OrdinalIgnoreCase)));
        }

        return result;
    }

    private void DetectPositionQuantityFindings(
        string symbol,
        IReadOnlyCollection<BotPosition> localPositions,
        IReadOnlyCollection<ExchangePositionSnapshot> remotePositions,
        ICollection<ReconciliationFinding> findings)
    {
        foreach (var side in new[] { "Long", "Short" })
        {
            var localForSide = localPositions
                .Where(p => p.Side.ToString().Equals(side, StringComparison.OrdinalIgnoreCase))
                .ToArray();

            var localQuantity = localForSide.Sum(p => Math.Abs(p.RemainingQuantity));
            var remoteQuantity = remotePositions
                .Where(p =>
                    p.Symbol.Equals(symbol, StringComparison.OrdinalIgnoreCase) &&
                    p.Side.Equals(side, StringComparison.OrdinalIgnoreCase))
                .Sum(p => Math.Abs(p.Quantity));

            if (localQuantity == 0 && remoteQuantity > _options.QuantityTolerance)
            {
                findings.Add(new ReconciliationFinding(
                    Guid.NewGuid(),
                    DateTime.UtcNow,
                    "UNKNOWN",
                    symbol,
                    null,
                    ReconciliationFindingType.OrphanExchangePosition,
                    ReconciliationSeverity.Critical,
                    $"Exchange {side} quantity {remoteQuantity} has no local owner.",
                    HealingActionType.RequestManualReview,
                    false));

                continue;
            }

            if (Math.Abs(remoteQuantity - localQuantity) <= _options.QuantityTolerance)
                continue;

            var botNames = string.Join(", ", localForSide
                .Select(x => x.BotName)
                .Distinct(StringComparer.OrdinalIgnoreCase));

            findings.Add(new ReconciliationFinding(
                Guid.NewGuid(),
                DateTime.UtcNow,
                string.IsNullOrWhiteSpace(botNames) ? "UNKNOWN" : botNames,
                symbol,
                null,
                ReconciliationFindingType.QuantityMismatch,
                ReconciliationSeverity.Critical,
                $"Aggregated {side} quantity mismatch. Local = {localQuantity}, exchangeStateProvider = {remoteQuantity}.",
                HealingActionType.RequestManualReview,
                false));
        }
    }

    private void DetectLocalPositionAndProtectiveOrderFindings(
        IReadOnlyCollection<BotPosition> localPositions,
        ExchangeStateSnapshot remote,
        ICollection<ReconciliationFinding> findings)
    {
        var ordersByClientId = remote.Orders
            .Where(o => !string.IsNullOrWhiteSpace(o.ClientOrderId))
            .GroupBy(o => o.ClientOrderId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        foreach (var position in localPositions)
        {
            var hasRelatedOrder = EnumerateClientOrderIds(position).Any(ordersByClientId.ContainsKey);

            // FIX: compare the REMOTE position to the CURRENT LOCAL position.
            // The previous code compared p.Symbol to p.Symbol and p.Side to itself,
            // which made this true whenever ANY remote position existed.
            var hasRemoteSidePosition = remote.Positions.Any(p =>
                p.Symbol.Equals(position.Symbol, StringComparison.OrdinalIgnoreCase) &&
                p.Side.Equals(position.Side.ToString(), StringComparison.OrdinalIgnoreCase) &&
                Math.Abs(p.Quantity) > _options.QuantityTolerance);

            if (!hasRemoteSidePosition && !hasRelatedOrder)
            {
                findings.Add(ReconciliationFinding.New(
                    position,
                    ReconciliationFindingType.StaleLocalPosition,
                    ReconciliationSeverity.Warning,
                    "Local position has no exchange position or related open orders.",
                    HealingActionType.DeleteStaleLocalPosition,
                    _options.AutoHealStaleLocalPositions));

                continue;
            }

            if (!position.TpExecuted &&
                !string.IsNullOrWhiteSpace(position.TpClientId) &&
                !ordersByClientId.ContainsKey(position.TpClientId))
            {
                findings.Add(ReconciliationFinding.New(
                    position,
                    ReconciliationFindingType.MissingTakeProfit,
                    ReconciliationSeverity.Critical,
                    "Expected take-profit order is missing.",
                    HealingActionType.RecreateTakeProfit,
                    _options.AutoHealProtectiveOrders));
            }

            if (!position.ProtectiveActive)
                continue;

            // For STOP3 positions, the initial SL is intentionally cancelled after
            // STOP3 becomes active. Reconciliation must validate the CURRENT
            // protective order, not always the original SlClientId.
            var expectedProtectionClientId =
                position.Stop3Created && !string.IsNullOrWhiteSpace(position.Stop3ClientId)
                    ? position.Stop3ClientId
                    : position.SlClientId;

            if (!string.IsNullOrWhiteSpace(expectedProtectionClientId) &&
                !ordersByClientId.ContainsKey(expectedProtectionClientId))
            {
                findings.Add(ReconciliationFinding.New(
                    position,
                    ReconciliationFindingType.MissingStopLoss,
                    ReconciliationSeverity.Critical,
                    position.Stop3Created
                        ? "Expected STOP3 protective order is missing."
                        : "Expected stop-loss order is missing.",
                    HealingActionType.RecreateStopLoss,
                    _options.AutoHealProtectiveOrders));
            }
        }
    }

    private static void DetectOrphanOrders(
        string symbol,
        IReadOnlyCollection<BotPosition> localPositions,
        IReadOnlyCollection<ExchangeOrderSnapshot> remoteOrders,
        ICollection<ReconciliationFinding> findings)
    {
        var knownClientOrderIds = localPositions
            .SelectMany(EnumerateClientOrderIds)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var order in remoteOrders.Where(o =>
                     o.ClientOrderId.StartsWith("BOT", StringComparison.OrdinalIgnoreCase) &&
                     !knownClientOrderIds.Contains(o.ClientOrderId)))
        {
            findings.Add(new ReconciliationFinding(
                Guid.NewGuid(),
                DateTime.UtcNow,
                ResolveBot(order.ClientOrderId),
                symbol,
                null,
                ReconciliationFindingType.OrphanExchangeOrder,
                ReconciliationSeverity.Critical,
                $"Exchange order '{order.ClientOrderId}' is not represented in active local state.",
                HealingActionType.RequestManualReview,
                false));
        }
    }

    private async Task<int> ExecuteAllowedHealingActionsAsync(
        IEnumerable<ReconciliationFinding> findings,
        CancellationToken ct)
    {
        var healedCount = 0;

        foreach (var finding in findings.Where(f => f.AutoHealAllowed))
        {
            ct.ThrowIfCancellationRequested();

            if (await healerExecutor.ExecuteAsync(finding, ct))
                healedCount++;
        }

        return healedCount;
    }

    public static IEnumerable<string> EnumerateClientOrderIds(BotPosition position)
    {
        var values = new[]
        {
            position.ParentClientId,
            position.TpClientId,
            position.SlClientId,
            position.Stop3ClientId,
            position.CloseClientId
        };

        return values.Where(v => !string.IsNullOrWhiteSpace(v))!;
    }

    private static string ResolveBot(string clientOrderId)
    {
        var separator = clientOrderId.IndexOf('_');

        return separator > 0
            ? clientOrderId[..separator]
            : clientOrderId.Length >= 7
                ? clientOrderId[..7]
                : "UNKNOWN";
    }
}
