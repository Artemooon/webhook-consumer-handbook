const { performance } = require('node:perf_hooks');

async function bestEffort(report) {
  try {
    await report();
  } catch {
    // Telemetry outages must leave the persisted outcome intact.
  }
}

async function processWithObservability(delivery, process, logger, metrics) {
  const { provider, eventId } = delivery.event;
  await bestEffort(() => logger.info({ provider, deliveryId: delivery.id, eventId }, 'webhook.delivery.received'));
  const start = performance.now();
  try {
    if (await process()) {
      await bestEffort(() => metrics.increment('webhook.delivery.completed', { provider }));
    }
  } finally {
    await bestEffort(() => metrics.timing('webhook.processing.ms', performance.now() - start, { provider }));
  }
}

module.exports = { processWithObservability };
