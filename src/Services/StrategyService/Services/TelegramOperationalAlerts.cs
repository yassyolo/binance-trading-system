using Microsoft.Extensions.Caching.Memory;
using TradingSystem.Reconciliation.Models;
using TradingSystem.Reconciliation.Models.Enums;

namespace StrategyService.Services;

public sealed class TelegramOperationalAlerts(TelegramNotificationService telegram) : IDisposable
{
    private readonly MemoryCache _recent = new(new MemoryCacheOptions { SizeLimit = 2048 });
    private readonly object _gate = new();

    public Task PositionClosedAsync(string environment, string bot, string symbol, string id, string? reason, CancellationToken ct)
        => SendOnceAsync($"close/{environment}/{bot}/{id}", TimeSpan.FromDays(1),
            $"POSITION CLOSED [{environment}]\nBot: {bot}\nSymbol: {symbol}\nPosition: {id}\nReason: {reason ?? "unknown"}", ct);

    public async Task ReconciliationAsync(ReconciliationRunResult result, CancellationToken ct)
    {
        var critical = result.Findings.Where(f => f.Severity == ReconciliationSeverity.Critical)
            .OrderBy(f => f.BotName).ThenBy(f => f.Symbol).ThenBy(f => f.ShortId).ThenBy(f => f.Type).ToArray();

        if (critical.Length == 0 && result.HealedCount == 0)
            return;

        var key = string.Join(';', critical.Select(f => $"{f.BotName}/{f.Symbol}/{f.ShortId}/{f.Type}"));
        var lines = string.Join('\n', critical.Take(8).Select(f => $"- {f.BotName} {f.Symbol} {f.ShortId} | {f.Type}"));
        await SendOnceAsync($"reconciliation/{key}/{result.HealedCount}", TimeSpan.FromMinutes(15),
            $"RECONCILIATION\nCritical findings: {critical.Length}\nAuto-healed: {result.HealedCount}\n{lines}".TrimEnd(), ct);
    }

    public Task ReconciliationFailedAsync(CancellationToken ct)
        => SendOnceAsync("reconciliation-failed", TimeSpan.FromMinutes(15),
            "RECONCILIATION FAILED\nSee StrategyService logs for details.", ct);

    private async Task SendOnceAsync(string key, TimeSpan expiration, string message, CancellationToken ct)
    {
        lock (_gate)
        {
            if (_recent.TryGetValue(key, out _))
                return;

            _recent.Set(key, true, new MemoryCacheEntryOptions { Size = 1, AbsoluteExpirationRelativeToNow = expiration });
        }

        var sent = false;
        try
        {
            sent = await telegram.TrySendAsync(message, ct);
        }
        finally
        {
            if (!sent)
            {
                lock (_gate)
                    _recent.Remove(key);
            }
        }
    }

    public void Dispose() => _recent.Dispose();
}
