// PostgreSQL inbox with UNIQUE (provider, event_id). Workers poll pending rows.
async function registerDelivery(db, event, rawBody) {
  const result = await db.query(
    `INSERT INTO webhook_inbox (provider, event_id, event, raw_body, status)
     VALUES ($1, $2, $3, $4, 'pending')
     ON CONFLICT (provider, event_id) DO NOTHING`,
    [event.provider, event.eventId, JSON.stringify(event), rawBody],
  );
  return result.rowCount === 1;
}

module.exports = { registerDelivery };
