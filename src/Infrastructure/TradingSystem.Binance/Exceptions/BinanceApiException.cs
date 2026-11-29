using System.Text.Json;
using System.Net;

namespace TradingSystem.Binance.Exceptions;

public sealed class BinanceApiException : Exception
{
    public BinanceApiException(HttpStatusCode statusCode,  string responseBody, string? operation = null)
        : base($"Binance request failed. Operation: {operation}, Status = {statusCode}, Body = {responseBody}")
    {
        StatusCode = statusCode;
        ResponseBody = responseBody;
    }

    public HttpStatusCode StatusCode { get; }
    
    public string ResponseBody { get; }

    public bool HasErrorCode(int expected)
    {
        try
        {
            using var payload = JsonDocument.Parse(ResponseBody);
            return payload.RootElement.ValueKind == JsonValueKind.Object &&
                payload.RootElement.TryGetProperty("code", out var code) &&
                (code.ValueKind == JsonValueKind.Number && code.TryGetInt32(out var actual) && actual == expected ||
                 code.ValueKind == JsonValueKind.String && code.GetString() == expected.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
