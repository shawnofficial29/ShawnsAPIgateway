using System.Threading.RateLimiting;
using HealthChecks.Redis;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Serilog;
using Serilog.Formatting.Compact;
using Shawn.Gateway.Middleware;
using Shawn.Gateway.Options;
using StackExchange.Redis;
using Yarp.ReverseProxy.Transforms;

Log.Logger = new LoggerConfiguration()
    .Enrich.FromLogContext()
    .WriteTo.Console(new RenderedCompactJsonFormatter())
    .CreateLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);
    builder.Host.UseSerilog();

    builder.Services.Configure<RateLimitOptions>(
        builder.Configuration.GetSection(RateLimitOptions.SectionName));

    var auth0Domain = builder.Configuration["Auth0:Domain"];
    var auth0Audience = builder.Configuration["Auth0:Audience"];
    var auth0Configured = !string.IsNullOrWhiteSpace(auth0Domain)
                          && !string.IsNullOrWhiteSpace(auth0Audience);

    if (auth0Configured)
    {
        var domain = auth0Domain!.Trim().TrimEnd('/');
        var authority = domain.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            ? $"{domain}/"
            : $"https://{domain}/";

        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.Authority = authority;
                options.Audience = auth0Audience;
            });
        builder.Services.AddAuthorization();
    }
    else
    {
        Log.Warning("Auth0:Domain or Auth0:Audience is not set; reverse proxy routes allow anonymous access.");
    }

    var corsOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
    builder.Services.AddCors(options =>
    {
        options.AddDefaultPolicy(policy =>
        {
            if (corsOrigins.Length > 0)
                policy.WithOrigins(corsOrigins).AllowAnyHeader().AllowAnyMethod();
            else
                policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod();
        });
    });

    var rateSection = builder.Configuration.GetSection(RateLimitOptions.SectionName);
    var permitLimit = rateSection.GetValue("PermitLimit", 100);
    var windowSeconds = rateSection.GetValue("WindowSeconds", 60);

    builder.Services.AddRateLimiter(options =>
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.OnRejected = async (context, cancellationToken) =>
        {
            if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                context.HttpContext.Response.Headers.RetryAfter = ((int)retryAfter.TotalSeconds).ToString();

            await context.HttpContext.Response.WriteAsync(
                "Too many requests. Please try again later.",
                cancellationToken);
        };

        options.AddPolicy("perIp", httpContext =>
            RateLimitPartition.GetFixedWindowLimiter(
                httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = permitLimit,
                    Window = TimeSpan.FromSeconds(windowSeconds),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0
                }));
    });

    var redisConnection = builder.Configuration.GetConnectionString("Redis");
    var useRedisRateLimit = !string.IsNullOrWhiteSpace(redisConnection);
    if (useRedisRateLimit)
        builder.Services.AddSingleton<IConnectionMultiplexer>(
            _ => ConnectionMultiplexer.Connect(redisConnection!));

    var healthChecks = builder.Services.AddHealthChecks()
        .AddCheck("self", () => HealthCheckResult.Healthy(), tags: ["live"]);

    if (useRedisRateLimit)
        healthChecks.AddRedis(redisConnection!, name: "redis", tags: ["ready"]);

    var api1Base = builder.Configuration["Backends:Api1"]?.TrimEnd('/');
    var api2Base = builder.Configuration["Backends:Api2"]?.TrimEnd('/');
    var api3Base = builder.Configuration["Backends:Api3"]?.TrimEnd('/');
    if (!string.IsNullOrEmpty(api1Base))
        healthChecks.AddAsyncCheck(
            "api1",
            async cancellationToken =>
            {
                try
                {
                    using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
                    using var response = await client.GetAsync(
                        new Uri($"{api1Base}/api/health"),
                        cancellationToken);
                    return response.IsSuccessStatusCode
                        ? HealthCheckResult.Healthy()
                        : HealthCheckResult.Unhealthy($"Status {(int)response.StatusCode}");
                }
                catch (Exception ex)
                {
                    return HealthCheckResult.Unhealthy("Unreachable", ex);
                }
            },
            tags: ["ready"]);
    if (!string.IsNullOrEmpty(api2Base))
        healthChecks.AddAsyncCheck(
            "api2",
            async cancellationToken =>
            {
                try
                {
                    using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
                    using var response = await client.GetAsync(
                        new Uri($"{api2Base}/api/health"),
                        cancellationToken);
                    return response.IsSuccessStatusCode
                        ? HealthCheckResult.Healthy()
                        : HealthCheckResult.Unhealthy($"Status {(int)response.StatusCode}");
                }
                catch (Exception ex)
                {
                    return HealthCheckResult.Unhealthy("Unreachable", ex);
                }
            },
            tags: ["ready"]);
    if (!string.IsNullOrEmpty(api3Base))
        healthChecks.AddAsyncCheck(
            "api3",
            async cancellationToken =>
            {
                try
                {
                    using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
                    using var response = await client.GetAsync(
                        new Uri($"{api3Base}/api/health"),
                        cancellationToken);
                    return response.IsSuccessStatusCode
                        ? HealthCheckResult.Healthy()
                        : HealthCheckResult.Unhealthy($"Status {(int)response.StatusCode}");
                }
                catch (Exception ex)
                {
                    return HealthCheckResult.Unhealthy("Unreachable", ex);
                }
            },
            tags: ["ready"]);

    builder.Services.AddReverseProxy()
        .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"))
        .AddTransforms(transformBuilderContext =>
        {
            transformBuilderContext.AddRequestTransform(transformContext =>
            {
                if (transformContext.HttpContext.Items.TryGetValue(CorrelationMiddleware.ItemKey, out var cidObj)
                    && cidObj is string correlationId)
                {
                    transformContext.ProxyRequest.Headers.Remove(CorrelationMiddleware.HeaderName);
                    transformContext.ProxyRequest.Headers.TryAddWithoutValidation(
                        CorrelationMiddleware.HeaderName,
                        correlationId);
                }

                return ValueTask.CompletedTask;
            });
        });

    var app = builder.Build();

    app.UseMiddleware<CorrelationMiddleware>();

    app.UseSerilogRequestLogging(options =>
    {
        options.EnrichDiagnosticContext = (diagnosticContext, httpContext) =>
        {
            if (httpContext.Items.TryGetValue(CorrelationMiddleware.ItemKey, out var cid))
                diagnosticContext.Set("CorrelationId", cid?.ToString());
        };
    });

    app.UseMiddleware<SecurityHeadersMiddleware>();

    if (app.Environment.IsDevelopment())
        app.UseDeveloperExceptionPage();

    app.UseCors();

    if (useRedisRateLimit)
        app.UseMiddleware<RedisRateLimitMiddleware>();
    else
        app.UseRateLimiter();

    if (auth0Configured)
    {
        app.UseAuthentication();
        app.UseAuthorization();
    }

    app.MapGet("/health", () => Results.Ok(new { status = "live" }))
        .AllowAnonymous()
        .DisableRateLimiting();

    app.MapHealthChecks("/health/ready", new HealthCheckOptions
    {
        Predicate = check => check.Tags.Contains("ready"),
        ResponseWriter = WriteHealthReport
    }).AllowAnonymous().DisableRateLimiting();

    var reverseProxy = app.MapReverseProxy();
    if (auth0Configured)
        reverseProxy.RequireAuthorization();
    if (!useRedisRateLimit)
        reverseProxy.RequireRateLimiting("perIp");

    await app.RunAsync();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Gateway stopped unexpectedly");
    throw;
}
finally
{
    Log.CloseAndFlush();
}

static Task WriteHealthReport(HttpContext context, HealthReport report)
{
    context.Response.ContentType = "application/json";
    var payload = new
    {
        status = report.Status.ToString(),
        checks = report.Entries.Select(e => new
        {
            name = e.Key,
            status = e.Value.Status.ToString(),
            description = e.Value.Description,
            duration = e.Value.Duration.TotalMilliseconds
        })
    };
    return context.Response.WriteAsJsonAsync(payload);
}
