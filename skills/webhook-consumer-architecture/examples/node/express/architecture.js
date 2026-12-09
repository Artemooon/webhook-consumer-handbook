const { applySubscriptionUpdate } = require('./consistency');
const { processWithObservability } = require('./observability');
const { processDelivery } = require('./recoverability');

// The provider adapter has already normalized delivery.event at the HTTP boundary.
function handleClaimedDelivery(delivery, { store, subscriptions, logger, metrics }) {
  const applyEvent = (event) => applySubscriptionUpdate(event, subscriptions);
  const run = () => processDelivery(delivery, store, (claimed) => applyEvent(claimed.event));
  return processWithObservability(delivery, run, logger, metrics);
}

module.exports = { handleClaimedDelivery };
