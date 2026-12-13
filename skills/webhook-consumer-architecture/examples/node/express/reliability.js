const { isUtf8 } = require('node:buffer');
const express = require('express');
const { basicAuth } = require('./authentication');
const { registerDelivery } = require('./idempotency');
const { InvalidPayload, normalizeSubscriptionEvent } = require('./validation');

function mountWebhook(app, { username, password, eventTypes, db }) {
  app.post('/webhooks/subscriptions', basicAuth(username, password),
    express.raw({ type: () => true, limit: '1mb', inflate: false }),
    async (req, res, next) => {
      let event;
      if (!req.body || !isUtf8(req.body)) return res.sendStatus(400);
      const rawBody = req.body.toString('utf8');
      try {
        event = normalizeSubscriptionEvent(JSON.parse(rawBody), eventTypes);
      } catch (error) {
        if (error instanceof SyntaxError || error instanceof InvalidPayload) {
          return res.sendStatus(400);
        }
        return next(error);
      }
      if (!event) return res.sendStatus(200);

      // db is an autocommit pool. Await the insert before acknowledging receipt.
      const inserted = await registerDelivery(db, event, rawBody);
      res.sendStatus(inserted ? 202 : 200);
    });
}

module.exports = { mountWebhook };
