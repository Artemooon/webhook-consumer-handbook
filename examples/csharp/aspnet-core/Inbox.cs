using Npgsql;

record Delivery(long Id, Guid Claim, int Attempt, SubscriptionSnapshot Snapshot);

sealed class Inbox(NpgsqlDataSource db)
{
    public async Task<bool> AcceptAsync(SubscriptionSnapshot snapshot, CancellationToken ct)
    {
        await using var command = db.CreateCommand("""
            INSERT INTO subscription_inbox (source, event_id, subscription_id, status, version)
            VALUES ($1, $2, $3, $4, $5) ON CONFLICT (source, event_id) DO NOTHING
            """);
        command.Parameters.AddWithValue(snapshot.Source);
        command.Parameters.AddWithValue(snapshot.EventId);
        command.Parameters.AddWithValue(snapshot.SubscriptionId);
        command.Parameters.AddWithValue(snapshot.Status);
        command.Parameters.AddWithValue(snapshot.Version);
        return await command.ExecuteNonQueryAsync(ct) == 1;
    }

    public async Task<Delivery?> ClaimAsync(CancellationToken ct)
    {
        await using var command = db.CreateCommand("""
            UPDATE subscription_inbox SET claim = $1, state = 'processing',
                attempts = attempts + 1, due_at = now() + interval '1 minute'
            WHERE id = (
                SELECT id FROM subscription_inbox
                WHERE state IN ('pending', 'retry', 'processing') AND due_at <= now()
                ORDER BY due_at, id LIMIT 1 FOR UPDATE SKIP LOCKED
            )
            RETURNING id, attempts, source, event_id, subscription_id, status, version
            """);
        var claim = Guid.NewGuid();
        command.Parameters.AddWithValue(claim);
        await using var row = await command.ExecuteReaderAsync(ct);
        if (!await row.ReadAsync(ct)) return null;
        var snapshot = new SubscriptionSnapshot(row.GetString(2), row.GetString(3),
            row.GetString(4), row.GetString(5), row.GetInt64(6));
        return new Delivery(row.GetInt64(0), claim, row.GetInt32(1), snapshot);
    }

    public async Task<bool> ApplyAsync(Delivery delivery, CancellationToken ct)
    {
        await using var connection = await db.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        // Lock and check ownership before updating the projection. Both writes commit together.
        await using var finish = new NpgsqlCommand("""
            UPDATE subscription_inbox SET state = 'completed', completed_at = now(), claim = NULL
            WHERE id = $1 AND claim = $2
            """, connection, transaction);
        finish.Parameters.AddWithValue(delivery.Id);
        finish.Parameters.AddWithValue(delivery.Claim);
        if (await finish.ExecuteNonQueryAsync(ct) == 0) return false;

        var snapshot = delivery.Snapshot;
        await using var update = new NpgsqlCommand("""
            INSERT INTO subscription_status (source, subscription_id, status, version)
            VALUES ($1, $2, $3, $4)
            ON CONFLICT (source, subscription_id) DO UPDATE
            SET status = excluded.status, version = excluded.version
            WHERE subscription_status.version < excluded.version
            """, connection, transaction);
        update.Parameters.AddWithValue(snapshot.Source);
        update.Parameters.AddWithValue(snapshot.SubscriptionId);
        update.Parameters.AddWithValue(snapshot.Status);
        update.Parameters.AddWithValue(snapshot.Version);
        await update.ExecuteNonQueryAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    public async Task<bool> RecordErrorAsync(Delivery delivery, string category, int delay, CancellationToken ct)
    {
        await using var command = db.CreateCommand("""
            UPDATE subscription_inbox SET state = $3, claim = NULL, last_error = $4,
                due_at = now() + make_interval(secs => $5)
            WHERE id = $1 AND claim = $2
            """);
        command.Parameters.AddWithValue(delivery.Id);
        command.Parameters.AddWithValue(delivery.Claim);
        command.Parameters.AddWithValue(delay > 0 ? "retry" : "failed");
        command.Parameters.AddWithValue(category);
        command.Parameters.AddWithValue(delay);
        return await command.ExecuteNonQueryAsync(ct) == 1;
    }
}
