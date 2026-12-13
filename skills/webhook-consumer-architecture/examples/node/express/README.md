# Node.js / Express

The example assumes Basic authentication, a stable event ID and a version
that increases per subscription. Adapt these to your sender's contract.
If events lack an ordering key, reconcile with the authoritative record.

Mount the route on an Express 5 app running Node.js 22 or later, before any
body parser. Supply configured credentials and an autocommit `pg.Pool`.

```js
const { mountWebhook } = require('./reliability');

mountWebhook(app, {
  username, password, db,
  eventTypes: new Map([['subscription.updated', 'subscription.snapshot']]),
});
```

Send the subscription in the fictional provider's envelope to `POST /webhooks/subscriptions`:

```json
{"id":"evt_demo","event_type":"subscription.updated","content":{"id":"sub_demo","customer_id":"cust_demo","status":"active","version":18}}
```

This status projection requires a positive, safely representable integer
`version`. A mapped event missing a usable version receives HTTP 400.
Reconcile such events from an authoritative subscription snapshot before replay.

Use a PostgreSQL inbox with a generated `id` primary key, `provider`, `event_id`, `raw_body`,
and `status` text columns, an `event` JSONB column, and a unique constraint on
`(provider, event_id)`. The receiver returns 202 after inserting a pending row
and 200 for a duplicate or an unmapped event type.

In the worker, pass a claimed delivery (`id`, claim token, normalized `event`,
one-based `attempt`) to `handleClaimedDelivery`. Supply your store, subscription repository,
logger, and metrics. The worker's claim should expire after a crash. Its store
must persist the outcome against the active claim and schedule retries in seconds.
Use one database transaction and connection for findForUpdate (SELECT FOR UPDATE)
and updateStatusAndVersion (one UPDATE setting status and resource_version).
Return resourceVersion as a number or null for a new row. Store it as BIGINT.
An equal or older version is a no-op. A newer same-status event advances the
version. Invalid transitions require reconciliation. Roll back on exceptions
and propagate database errors with their SQLSTATE intact. markCompleted must
commit the active claim or throw if the claim was lost.

- [architecture.js](./architecture.js)
- [authentication.js](./authentication.js)
- [consistency.js](./consistency.js)
- [idempotency.js](./idempotency.js)
- [observability.js](./observability.js)
- [recoverability.js](./recoverability.js)
- [reliability.js](./reliability.js)
- [validation.js](./validation.js)
