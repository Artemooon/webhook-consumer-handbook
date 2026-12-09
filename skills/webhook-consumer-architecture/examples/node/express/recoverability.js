class TemporaryWebhookError extends Error {}

// The worker has claimed this row. The store persists status and the next due time.
async function processDelivery(delivery, store, process) {
  try {
    await process(delivery);
  } catch (error) {
    const retryable = error instanceof TemporaryWebhookError || ['40001', '40P01'].includes(error.code);
    if (retryable && delivery.attempt < 5) {
      await store.markRetryable(delivery, error.message, 60 * delivery.attempt);
      return false;
    }
    await store.markFailed(delivery, error.message);
    throw error;
  }
  await store.markCompleted(delivery);
  return true;
}

module.exports = { TemporaryWebhookError, processDelivery };
