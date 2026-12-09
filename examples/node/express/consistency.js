async function applySubscriptionUpdate(event, subscriptions) {
  await subscriptions.transaction(async (tx) => {
    const subscription = await tx.findForUpdate(event.resourceId);
    const { resource_version: version, status } = event.payload;
    if (!Number.isSafeInteger(version) || version < 1) throw new Error('Missing or invalid version');
    if (subscription.resourceVersion !== null && version <= subscription.resourceVersion) return;
    if (status !== subscription.status && !subscription.canTransitionTo(status)) {
      throw new Error('Subscription transition requires reconciliation');
    }
    await tx.updateStatusAndVersion(subscription.id, status, version);
  });
}

module.exports = { applySubscriptionUpdate };
