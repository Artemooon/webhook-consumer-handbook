class InvalidPayload extends Error {}

function requiredString(value, field) {
  if (typeof value !== 'string' || !value.trim()) {
    throw new InvalidPayload(`Expected a non-empty string for ${field}`);
  }
  return value;
}

function normalizeSubscriptionEvent(body, eventTypes) {
  const eventId = requiredString(body?.id, 'id');
  const eventName = requiredString(body.event_type, 'event_type');
  const eventType = eventTypes.get(eventName);
  if (!eventType) return null;

  const subscription = body.content?.subscription;
  const version = subscription?.resource_version;
  if (!Number.isSafeInteger(version) || version < 1) {
    throw new InvalidPayload('Expected a positive integer resource_version');
  }
  const payload = { resource_version: version };
  for (const field of ['id', 'customer_id', 'status']) {
    payload[field] = requiredString(subscription[field], field);
  }
  return { provider: 'chargebee', eventId, eventType, resourceId: payload.id, payload };
}

module.exports = { InvalidPayload, normalizeSubscriptionEvent };
