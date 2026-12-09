<?php

namespace App\Webhooks;

final readonly class SubscriptionSnapshot
{
    public function __construct(
        public string $source,
        public string $eventId,
        public string $subscriptionId,
        public string $status,
        public int $version,
    ) {}
}
