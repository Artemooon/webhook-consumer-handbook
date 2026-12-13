# ASP.NET Core / PostgreSQL

The example assumes Basic authentication, a stable event ID and a version
that increases per subscription. Adapt these to your sender's contract.
If events lack an ordering key, reconcile with the authoritative record.

Run a Minimal API and a hosted worker in one .NET 10 process. The example
receives `subscription.updated` events from a fictional subscription provider. PostgreSQL
is both the durable inbox and the work queue.

## Follow the request

1. [Program.cs](Program.cs) limits Kestrel request bodies to 1 MiB. For a public
   endpoint, terminate HTTPS with a trusted certificate at Kestrel or a reverse
   proxy. Enforce the same size limit at the proxy, forward Authorization over
   a protected connection and keep the demo credentials local.
2. [SubscriptionProviderAdapter.cs](SubscriptionProviderAdapter.cs) checks Basic credentials before
   parsing JSON. Bad credentials return 401. Invalid envelopes and malformed
   mapped events return 400. Other event types return 200. The adapter maps
   `content` to a typed `SubscriptionSnapshot`. Its trusted source
   identifies this integration. Assign a distinct source to each integration or account.
3. [Inbox.cs](Inbox.cs) stores only the normalized fields needed for replay.
   A unique key on `(source, event_id)` in [schema.sql](schema.sql) makes a
   concurrent insert safe. The insert commits before 202. A duplicate returns
   200, including while the original is pending. A database write error returns
   503. A sender can retry safely even if the original response was lost.
4. [SubscriptionWorker.cs](SubscriptionWorker.cs) claims due rows with
   `FOR UPDATE SKIP LOCKED`. A one-minute lease lets another process recover a
   crashed worker's job. Each claim gets a new token. Both completion and
   failure writes check that token, so a late worker cannot finish a newer claim.
5. The worker commits the completion marker and status update together.
   Only a higher version can change a given `(source, subscription_id)`.
   This projection mirrors provider status. Apply business transition rules
   separately before triggering side effects. For a source without a reliable
   version, serialize a refresh from its authoritative API instead of ordering
   snapshots by delivery time.

## Adapt the example to your application

Start with your existing endpoint, repository and worker. Replace the adapter's
credentials and field mapping with the sender's documented verification scheme
and event contract. Keep the rest of the pipeline working with a typed event.

For example, with EF Core, enforce the unique event key in a migration and
commit the inbox insert before returning 202. If your job runner uses a separate
broker, persist an outbox entry in that transaction and publish it asynchronously.
Test duplicate delivery, storage failure before acknowledgment and a worker
restart after a claim. The local setup below is optional for studying the code.

## Run locally

Use the .NET 10 SDK and a fresh PostgreSQL database. From this directory,
run the following with a local PostgreSQL account that can create tables.
This example assumes local peer or password-file authentication. Supply an
Npgsql connection string through your secret store if your setup differs.

```sh
createdb webhook_demo
psql -v ON_ERROR_STOP=1 -d webhook_demo -f schema.sql
export ConnectionStrings__Inbox="Host=/var/run/postgresql;Database=webhook_demo;Username=$(whoami)"
export SubscriptionProvider__Username=demo
export SubscriptionProvider__Password=local-test-only
dotnet run --urls http://127.0.0.1:5080
```

In a second shell, send this synthetic event twice:

```sh
curl -i -u demo:local-test-only http://127.0.0.1:5080/webhooks/subscriptions \
  -H 'Content-Type: application/json' \
  -d '{"id":"evt_1","event_type":"subscription.updated","content":{"id":"sub_1","customer_id":"cust_1","status":"active","version":18}}'
```

Expect 202 and then 200. After the worker runs, inspect the two tables:

```sh
psql -d webhook_demo -c 'SELECT source, event_id, state, attempts FROM subscription_inbox'
psql -d webhook_demo -c 'SELECT * FROM subscription_status'
```

The inbox has one completed row. The projection has one active subscription
at version 18. Send another event with ID `evt_2`, status `cancelled` and
version 17. Both deliveries complete and the projection stays active at 18.

To check string validation, send an event ID with an unpaired Unicode surrogate.
Expect HTTP 400 and no new inbox row.

```sh
curl -i -u demo:local-test-only http://127.0.0.1:5080/webhooks/subscriptions \
  -H 'Content-Type: application/json' \
  -d '{"id":"\uD800","event_type":"subscription.updated","content":{"id":"sub_1","customer_id":"cust_1","status":"active","version":19}}'
```

## Retry, inspect and replay

Transient database errors, including serialization failures and deadlocks,
schedule another attempt after 30, 60, 90 or 120 seconds. Five processing
attempts exhaust the budget. A permanent database error moves the delivery
directly to `failed`. If even recording the error fails, the lease expires.
A claim after the last interrupted attempt records `lease_expired`.

If the console queue fills, new log entries are dropped so a stalled collector
cannot block acknowledgments or the worker. Use the inbox to confirm outcomes
when logs are missing. A throwing metric listener loses the measurement and
the worker continues.

Collect JSON console output from each instance. Filter the structured log
state by `source` and `event_id` to trace acceptance, duplicates, retries and
completion. The `Webhooks` meter records `webhook.processing.duration` in ms
by outcome. Keep event IDs out of metric labels. Monitor the oldest pending
delivery and failed rows with these queries:

```sql
SELECT state, count(*), now() - min(received_at) AS oldest
FROM subscription_inbox WHERE state <> 'completed' GROUP BY state;

SELECT id, source, event_id, attempts, last_error
FROM subscription_inbox WHERE state = 'failed';
```

After fixing the cause, requeue one failed event. Reposting the original
request only acknowledges the duplicate. The conditional update keeps a
concurrent replay from resetting active work.

```sql
UPDATE subscription_inbox
SET state = 'pending', attempts = 0, due_at = now(), last_error = NULL
WHERE source = 'primary-billing' AND event_id = 'evt_1' AND state = 'failed'
RETURNING id;
```
