using Microsoft.Extensions.Logging.Console;
using System.Text.Json;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(server => server.Limits.MaxRequestBodySize = 1024 * 1024);
builder.Logging.ClearProviders().AddJsonConsole(options =>
{
    options.TimestampFormat = "O";
    options.UseUtcTimestamp = true;
});
builder.Services.Configure<ConsoleLoggerOptions>(options =>
    options.QueueFullMode = ConsoleLoggerQueueFullMode.DropWrite);
builder.Services.AddSingleton(new SubscriptionProviderAdapter(builder.Configuration));
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(
    builder.Configuration.GetConnectionString("Inbox")
    ?? throw new InvalidOperationException("Configure ConnectionStrings__Inbox")));
builder.Services.AddSingleton<Inbox>();
builder.Services.AddHostedService<SubscriptionWorker>();

var app = builder.Build();
app.MapPost("/webhooks/subscriptions", async (HttpContext http, SubscriptionProviderAdapter adapter,
    Inbox inbox, ILogger<Program> log, CancellationToken ct) =>
{
    if (!adapter.Authenticate(http.Request))
    {
        http.Response.Headers.WWWAuthenticate = "Basic realm=\"webhooks\"";
        return Results.Unauthorized();
    }

    SubscriptionSnapshot? snapshot;
    try
    {
        snapshot = await adapter.ReadAsync(http.Request.Body, ct);
    }
    catch (JsonException)
    {
        return Results.BadRequest();
    }
    if (snapshot is null) return Results.Ok();

    try
    {
        var inserted = await inbox.AcceptAsync(snapshot, ct);
        log.LogInformation("{source} {event_id} {outcome}", snapshot.Source, snapshot.EventId,
            inserted ? "accepted" : "duplicate");
        return inserted ? Results.Accepted() : Results.Ok();
    }
    catch (NpgsqlException)
    {
        log.LogError("{source} {event_id} acceptance_failed", snapshot.Source, snapshot.EventId);
        return Results.StatusCode(503);
    }
});
app.Run();

record SubscriptionSnapshot(string Source, string EventId, string SubscriptionId, string Status, long Version);
