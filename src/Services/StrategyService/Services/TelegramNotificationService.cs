using Microsoft.Extensions.Options;
using StrategyService.Services.Configuration;

namespace StrategyService.Services;

public sealed class TelegramNotificationService(
    HttpClient http,
    IOptions<TelegramOptions> options,
    ILogger<TelegramNotificationService> logger)
{
    public async Task SendAsync(string message, CancellationToken ct)
        => await TrySendAsync(message, ct);

    public async Task<bool> TrySendAsync(string message, CancellationToken ct)
    {
        var settings = options.Value;
        if (!settings.Enabled || string.IsNullOrWhiteSpace(settings.BotToken) || string.IsNullOrWhiteSpace(settings.ChatId))
            return false;

        try
        {
            var length = Math.Min(message.Length, 4000);
            if (length < message.Length && length > 0 && char.IsHighSurrogate(message[length - 1]))
                length--;

            using var body = new FormUrlEncodedContent([new("chat_id", settings.ChatId), new("text", message[..length])]);
            using var response = await http.PostAsync($"https://api.telegram.org/bot{settings.BotToken}/sendMessage", body, ct);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Telegram returned HTTP {StatusCode}.", (int)response.StatusCode);
                return false;
            }

            return true;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {

            logger.LogWarning("Telegram delivery failed with {ExceptionType}.", ex.GetType().Name);
            return false;
        }
    }
}
