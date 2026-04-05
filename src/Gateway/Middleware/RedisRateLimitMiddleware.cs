using Microsoft.Extensions.Options;
using Shawn.Gateway.Options;
using StackExchange.Redis;

namespace Shawn.Gateway.Middleware;

public sealed class RedisRateLimitMiddleware
{
    private readonly RequestDelegate _next;
    private readonly IConnectionMultiplexer _redis;
    private readonly RateLimitOptions _options;

    public RedisRateLimitMiddleware(
        RequestDelegate next,
        IConnectionMultiplexer redis,
        IOptions<RateLimitOptions> options)
    {
        _next = next;
        _redis = redis;
        _options = options.Value;
    }

    public async Task Invoke(HttpContext context)
    {
        var path = context.Request.Path;
        if (path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase))
        {
            await _next(context);
            return;
        }

        var partitionKey = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        var db = _redis.GetDatabase();
        var key = $"ratelimit:{partitionKey}";

        var count = await db.StringIncrementAsync(key);
        if (count == 1)
            await db.KeyExpireAsync(key, TimeSpan.FromSeconds(_options.WindowSeconds));

        if (count > _options.PermitLimit)
        {
            context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            context.Response.Headers.RetryAfter = _options.WindowSeconds.ToString();
            return;
        }

        await _next(context);
    }
}
