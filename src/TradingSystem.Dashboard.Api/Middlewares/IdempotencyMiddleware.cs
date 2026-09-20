using System.Security.Cryptography;
using System.Text;
using Dapper;
using TradingSystem.Dashboard.Api.Exceptions;
using TradingSystem.Persistence.PostgreSql.Connections;

namespace TradingSystem.Dashboard.Api.Middlewares;

public sealed class IdempotencyMiddleware(RequestDelegate next)
{
    public const string HeaderName = "X-Idempotency-Key";
    private const int MaximumStoredResponseBytes = 1_048_576;

    public async Task InvokeAsync(HttpContext ctx, ITradingDbConnectionFactory connections, ILogger<IdempotencyMiddleware> logger)
    {
        if (!RequiresIdempotency(ctx.Request))
        {
            await next(ctx);
            return;
        }

        var key = ctx.Request.Headers[HeaderName].FirstOrDefault();
        if (!IsValidKey(key))
            throw new ApiValidationException(new Dictionary<string, string[]>
            {
                [HeaderName] = ["A 16-128 character idempotency key is required for this operation."]
            });

        ctx.Request.EnableBuffering();
        var requestBody = await ReadBodyAsync(ctx.Request, ctx.RequestAborted);
        ctx.Request.Body.Position = 0;

        var requestIdentity = string.Join('|', ctx.Request.Method, ctx.Request.Path.Value, ctx.Request.QueryString.Value, ctx.Request.ContentType, requestBody);
        var requestHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(requestIdentity)));
        var actor = ctx.User.Identity?.Name ?? ctx.User.FindFirst("sub")?.Value ?? "anonymous";

        await using var connection = await connections.OpenAsync(ctx.RequestAborted);
        
        await RemoveExpiredAsync(connection, key!, actor, ctx.RequestAborted);

        var inserted = await connection.ExecuteAsync(new CommandDefinition(@"
            insert into trading_dashboard.api_idempotency_keys
                (idempotency_key, 
                actor, 
                method, 
                path, 
                request_hash, 
                status, 
                created_at_utc,
                expires_at_utc)
            values (@key, @actor, @method, @path, @requestHash, 'Processing', now(), now() + interval '24 hours')
            on conflict (idempotency_key, actor) do nothing;",
            new { key, actor, method = ctx.Request.Method, path = ctx.Request.Path.Value, requestHash },
            cancellationToken: ctx.RequestAborted));

        if (inserted == 0)
        {
            var existing = await connection.QuerySingleAsync<ExistingRequest>(new CommandDefinition(@"
                select 
                    request_hash RequestHash,
                    status Status, 
                    response_status_code ResponseStatusCode,
                    response_content_type ResponseContentType, 
                    response_body ResponseBody
                from trading_dashboard.api_idempotency_keys
                where idempotency_key = @key and actor = @actor;",
                new { key, actor },
                cancellationToken: ctx.RequestAborted));

            if (!string.Equals(existing.RequestHash, requestHash, StringComparison.Ordinal))
                throw new ApiConflictException("The idempotency key was already used with a different request.");

            if (existing.Status == "Completed" && existing.ResponseStatusCode.HasValue)
            {
                ctx.Response.StatusCode = existing.ResponseStatusCode.Value;
                
                if (!string.IsNullOrWhiteSpace(existing.ResponseContentType))
                    ctx.Response.ContentType = existing.ResponseContentType;
               
                ctx.Response.Headers["X-Idempotent-Replay"] = "true";
               
                if (existing.ResponseBody is { Length: > 0 })
                    await ctx.Response.Body.WriteAsync(existing.ResponseBody, ctx.RequestAborted);
                
                return;
            }

            throw new ApiConflictException("An identical request is already being processed.");
        }

        var originalBody = ctx.Response.Body;
       
        await using var responseBuffer = new MemoryStream();
        ctx.Response.Body = responseBuffer;

        try
        {
            await next(ctx);

            if (responseBuffer.Length <= MaximumStoredResponseBytes)
            {
                var responseBytes = responseBuffer.ToArray();
              
                await connection.ExecuteAsync(new CommandDefinition(@"
                    update trading_dashboard.api_idempotency_keys
                    set status = 'Completed', 
                        response_status_code = @statusCode,
                        response_content_type = @contentType, 
                        response_body = @responseBody,
                        completed_at_utc = now()
                    where idempotency_key = @key and actor = @actor and status = 'Processing';",
                    new
                    {
                        key,
                        actor,
                        statusCode = ctx.Response.StatusCode,
                        contentType = ctx.Response.ContentType,
                        responseBody = responseBytes
                    },
                    cancellationToken: ctx.RequestAborted));
            }
            else
            {
                await ReleaseAsync(connection, key!, actor, CancellationToken.None);
                
                logger.LogWarning("Response for idempotency key {IdempotencyKey} was {Length} bytes and was not cached.", key, responseBuffer.Length);
            }

            responseBuffer.Position = 0;
            await responseBuffer.CopyToAsync(originalBody, ctx.RequestAborted);
        }
        catch
        {
            try
            {
                await ReleaseAsync(connection, key!, actor, CancellationToken.None);
            }
            catch (Exception cleanupEx)
            {
                logger.LogWarning(cleanupEx,"Could not release idempotency key {IdempotencyKey}.", key);
            }
            throw;
        }
        finally
        {
            ctx.Response.Body = originalBody;
        }
    }

    private static bool RequiresIdempotency(HttpRequest request) 
        => request.Method == HttpMethods.Post 
        && (request.Path.StartsWithSegments("/api/v1/bots") 
        || request.Path.StartsWithSegments("/api/v1/backtests") 
        || request.Path.StartsWithSegments("/api/v1/optimizations") 
        || request.Path.StartsWithSegments("/api/v1/replays") 
        || request.Path.StartsWithSegments("/api/v1/paper"));

    private static bool IsValidKey(string? key) 
        => key is { Length: >= 16 and <= 128 } 
        && key.All(character => char.IsLetterOrDigit(character) 
        || character is '-' or '_' or '.');

    private static async Task<string> ReadBodyAsync(HttpRequest request, CancellationToken ct)
    {
        using var reader = new StreamReader(request.Body, Encoding.UTF8, false, 4096, true);
        
        return await reader.ReadToEndAsync(ct);
    }

    private static Task RemoveExpiredAsync(System.Data.Common.DbConnection connection, string key, string actor, CancellationToken ct)
        => connection.ExecuteAsync(new CommandDefinition(@"
            delete from trading_dashboard.api_idempotency_keys
            where idempotency_key = @key and actor = @actor and expires_at_utc <= now();",
            new { key, actor }, cancellationToken: ct));

    private static Task ReleaseAsync(System.Data.Common.DbConnection connection, string key, string actor, CancellationToken ct) 
        => connection.ExecuteAsync(new CommandDefinition(@"
            delete from trading_dashboard.api_idempotency_keys
            where idempotency_key = @key and actor = @actor and status = 'Processing';",
            new { key, actor }, cancellationToken: ct));

    private sealed record ExistingRequest(
        string RequestHash,
        string Status,
        int? ResponseStatusCode,
        string? ResponseContentType,
        byte[]? ResponseBody);
}
