# PHP / Laravel

The example assumes Basic authentication, a stable event ID and a version
that increases per subscription. Adapt these to your sender's contract.
If events lack an ordering key, reconcile with the authoritative record.

This example handles `subscription.updated` from a fictional subscription provider.

1. [SubscriptionProviderAdapter](app/Webhooks/SubscriptionProviderAdapter.php) verifies Basic auth, validates the envelope and maps the subscription to a [SubscriptionSnapshot](app/Webhooks/SubscriptionSnapshot.php).
2. [SubscriptionInbox](app/Webhooks/SubscriptionInbox.php) atomically persists the snapshot and enqueues its job. The raw body is retained for inspection.
3. [ProjectSubscription](app/Jobs/ProjectSubscription.php) loads the stored snapshot and updates the subscription status. Processing and replay use normalized fields.

The adapter assigns the trusted source name `primary-billing` to this integration. Assign
each integration/account its own stable source name. The inbox keys deliveries by
`(source, event_id)`; the projection keys records by `(source, subscription_id)`.
The version comparison applies within one such record.

## Install in a Laravel app

Start with a Laravel 12 application, PHP 8.2+ with PDO_PGSQL, and PostgreSQL.
From the application root, set `example` to the absolute path of this folder
and copy the example files:

```sh
cp -R "$example/app/." app/
cp "$example/config/subscriptions.php" config/
cp "$example/routes/webhooks.php" routes/
cp "$example"/database/migrations/*.php database/migrations/
```

Register the route in the existing `withRouting(...)` call in `bootstrap/app.php`:

```php
then: function () {
    require base_path('routes/webhooks.php');
},
```

This registers a stateless POST endpoint outside the browser session and CSRF
middleware. Configure the PostgreSQL connection in the application's environment:

```dotenv
DB_CONNECTION=pgsql
DB_HOST=127.0.0.1
DB_PORT=5432
DB_DATABASE=webhooks
QUEUE_CONNECTION=database
```

Set `DB_USERNAME`, `DB_PASSWORD`, `SUBSCRIPTION_WEBHOOK_USERNAME`, and
`SUBSCRIPTION_WEBHOOK_PASSWORD` in the environment. Forward the Authorization header
to PHP. Enforce a 1 MiB request body limit at the reverse proxy or web server
before forwarding to PHP (for example, Nginx `client_max_body_size 1m;`).
Laravel can read and decode JSON while constructing the request, before the
controller checks its size. Use the same default database connection for the inbox and the Laravel
database queue. The standard Laravel jobs migration supplies `jobs` and
`failed_jobs`. Run the migrations and start a worker:

```sh
php artisan migrate
php artisan queue:work database --queue=subscriptions
```

The migration is for fresh installs. If you already have the source-scoped
`webhook_deliveries` and `webhook_subscription_status` tables, keep your existing
migration history and skip copying the baseline migration. Keep the original
source identifier for existing data. Drain any older queues before retiring them.

For a local check, run `php artisan serve` in another terminal and send a
synthetic event with the configured credentials:

```sh
curl -i -u "$SUBSCRIPTION_WEBHOOK_USERNAME:$SUBSCRIPTION_WEBHOOK_PASSWORD" \
  -H 'Content-Type: application/json' http://127.0.0.1:8000/webhooks/subscriptions \
  -d '{"id":"evt_demo","event_type":"subscription.updated","content":{"id":"sub_demo","customer_id":"cust_demo","status":"active","version":18}}'
```

## Delivery and recovery

The first accepted event returns 202. Repeating its ID returns 200. The unique
inbox insert and the queue insert commit together. An unmapped event type returns
200 after envelope validation. A mapped event with a missing or invalid version
returns 400 and needs reconciliation before replay. Use HTTPS for Basic auth
outside a local test.

The worker records the projection and `completed_at` in one transaction. An
atomic conditional upsert accepts only a strictly newer resource version.
This table mirrors provider status. Apply application-specific transition rules
separately when deriving business actions.

Laravel retries processing failures up to five attempts with increasing delays.
This includes serialization failures, deadlocks, disconnects and database
restarts. Known data errors (SQLSTATE 22P02, 22001 and 23514) go directly to
failed jobs for correction. Inspect `php artisan queue:failed`, fix the cause, and run
`php artisan queue:retry <uuid>`. Source names and event IDs in job payloads link failures to
the stored raw delivery and receipt time. Replayed completed jobs are harmless.

Monitor aged inbox rows where `completed_at IS NULL`, allowing for worker
backlog and retry delays. Provider redelivery deduplicates the event without
creating another job. If both the active job and failed-job record are missing,
inspect the cause, then dispatch the known event ID and source from an application console:

```php
App\Jobs\ProjectSubscription::dispatch($eventId, $source)->onConnection('database')->onQueue('subscriptions');
```

The job locks its inbox row, so even an overlapping repair skips completed work.
Keep `APP_DEBUG=false` in production and restrict access to inbox rows, queue
payloads, failed jobs and worker logs. They can contain identifiers, raw events
or database diagnostics. Ingress logs only the SQLSTATE on a query failure.
