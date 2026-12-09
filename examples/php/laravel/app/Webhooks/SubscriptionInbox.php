<?php

namespace App\Webhooks;

use App\Jobs\ProjectSubscription;
use Illuminate\Support\Facades\DB;
use LogicException;

final class SubscriptionInbox
{
    public function accept(SubscriptionSnapshot $event, string $rawBody): bool
    {
        $queue = config('queue.connections.database');
        if ($queue['driver'] !== 'database'
            || ($queue['connection'] ?? DB::getDefaultConnection()) !== DB::getDefaultConnection()) {
            throw new LogicException('The jobs table and inbox must share the default database connection.');
        }

        return DB::transaction(function () use ($event, $rawBody) {
            $inserted = DB::table('webhook_deliveries')->insertOrIgnore([
                'source' => $event->source,
                'event_id' => $event->eventId,
                'subscription_id' => $event->subscriptionId,
                'subscription_status' => $event->status,
                'resource_version' => $event->version,
                'raw_body' => $rawBody,
                'received_at' => now(),
            ]);
            if ($inserted) {
                ProjectSubscription::dispatch($event->eventId, $event->source)
                    ->onConnection('database')->onQueue('subscriptions')->beforeCommit();
            }
            return $inserted;
        });
    }
}
