<?php

namespace App\Jobs;

use App\Webhooks\SubscriptionSnapshot;
use Illuminate\Contracts\Queue\ShouldQueue;
use Illuminate\Foundation\Queue\Queueable;
use Illuminate\Support\Facades\DB;
use PDOException;

final class ProjectSubscription implements ShouldQueue
{
    use Queueable;

    public int $tries = 5;
    public array $backoff = [60, 120, 180, 240];

    // Previously queued jobs carried only an event ID from the original source.
    public string $source = 'primary-billing';

    public function __construct(public string $eventId, string $source)
    {
        $this->source = $source;
    }

    public function handle(): void
    {
        try {
            DB::transaction(function () {
                $inbox = DB::table('webhook_deliveries')
                    ->where('source', $this->source)->where('event_id', $this->eventId);
                $delivery = $inbox->lockForUpdate()->firstOrFail();
                if ($delivery->completed_at !== null) {
                    return;
                }

                $this->project(new SubscriptionSnapshot(
                    $delivery->source, $delivery->event_id, $delivery->subscription_id,
                    $delivery->subscription_status, $delivery->resource_version,
                ));
                $inbox->update(['completed_at' => now()]);
            });
        } catch (PDOException $error) {
            // Invalid data, overlong fields and check violations need correction.
            if (in_array($error->errorInfo[0] ?? (string) $error->getCode(), ['22P02', '22001', '23514'], true)) {
                $this->fail($error);
                return;
            }
            throw $error;
        }
    }

    private function project(SubscriptionSnapshot $event): void
    {
        DB::statement(
            'INSERT INTO webhook_subscription_status (source, subscription_id, status, resource_version)
             VALUES (?, ?, ?, ?)
             ON CONFLICT (source, subscription_id) DO UPDATE
             SET status = EXCLUDED.status, resource_version = EXCLUDED.resource_version
             WHERE webhook_subscription_status.resource_version < EXCLUDED.resource_version',
            [$event->source, $event->subscriptionId, $event->status, $event->version]
        );
    }
}
