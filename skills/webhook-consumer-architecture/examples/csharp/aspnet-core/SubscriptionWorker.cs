using System.Diagnostics;
using System.Diagnostics.Metrics;
using Npgsql;

sealed class SubscriptionWorker(Inbox inbox, ILogger<SubscriptionWorker> log, IMeterFactory factory)
    : BackgroundService
{
    private const int MaxAttempts = 5;
    private readonly Histogram<double> duration = factory.Create("Webhooks")
        .CreateHistogram<double>("webhook.processing.duration", "ms");

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var delivery = await inbox.ClaimAsync(ct);
                if (delivery is null) await Task.Delay(500, ct);
                else await ProcessAsync(delivery, ct);
            }
            catch (NpgsqlException)
            {
                // If the store itself is down, the lease makes interrupted work visible again.
                log.LogError("Inbox unavailable, polling again in five seconds");
                await Task.Delay(5000, ct);
            }
        }
    }

    private async Task ProcessAsync(Delivery delivery, CancellationToken ct)
    {
        var started = Stopwatch.GetTimestamp();
        var snapshot = delivery.Snapshot;
        var outcome = "completed";
        var delay = 0;
        string? error = null;
        if (delivery.Attempt > MaxAttempts)
        {
            error = "lease_expired";
        }
        else
        {
            try
            {
                if (!await inbox.ApplyAsync(delivery, ct)) return;
            }
            catch (NpgsqlException ex)
            {
                error = (ex as PostgresException)?.SqlState ?? "database";
                if (delivery.Attempt < MaxAttempts && (ex.IsTransient || error is "40001" or "40P01"))
                    delay = 30 * delivery.Attempt;
            }
        }
        if (error is not null)
        {
            if (!await inbox.RecordErrorAsync(delivery, error, delay, ct)) return;
            outcome = delay > 0 ? "retry_scheduled" : "failed";
        }

        var elapsed = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        log.LogInformation(
            "{source} {event_id} {delivery_id} {outcome} {attempt} {duration_ms} {error_type} {retry_in_seconds}",
            snapshot.Source, snapshot.EventId, delivery.Id, outcome, delivery.Attempt, elapsed, error, delay);
        try
        {
            duration.Record(elapsed, new KeyValuePair<string, object?>("outcome", outcome));
        }
        catch (Exception)
        {
            // A listener runs synchronously. Its failure must not stop the worker.
            log.LogWarning("Could not record webhook processing duration");
        }
    }
}
