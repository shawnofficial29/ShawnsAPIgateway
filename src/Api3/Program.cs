var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var serviceId = "Api3";

app.MapGet("/api/health", () => Results.Ok(new { service = serviceId, status = "healthy" }));
app.MapGet("/api/whoami", () => Results.Ok(new { service = serviceId }));

app.MapPost("/api/echo", async (HttpRequest request, CancellationToken cancellationToken) =>
{
    using var reader = new StreamReader(request.Body);
    var body = await reader.ReadToEndAsync(cancellationToken);
    return Results.Ok(new { service = serviceId, body });
});

app.MapPut("/api/echo", async (HttpRequest request, CancellationToken cancellationToken) =>
{
    using var reader = new StreamReader(request.Body);
    var body = await reader.ReadToEndAsync(cancellationToken);
    return Results.Ok(new { service = serviceId, method = "PUT", body });
});

app.Run();
