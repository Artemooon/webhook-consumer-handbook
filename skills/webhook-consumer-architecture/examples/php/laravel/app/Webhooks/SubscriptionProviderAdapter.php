<?php

namespace App\Webhooks;

use Illuminate\Http\Request;
use Illuminate\Support\Facades\Validator;
use LogicException;

final class SubscriptionProviderAdapter
{
    public function snapshot(Request $request): ?SubscriptionSnapshot
    {
        $username = config('subscriptions.username');
        $password = config('subscriptions.password');
        if (!is_string($username) || $username === '' || !is_string($password) || $password === '') {
            throw new LogicException('Configure subscription provider webhook credentials.');
        }
        if (!hash_equals($username, (string) $request->getUser())
            || !hash_equals($password, (string) $request->getPassword())) {
            abort(401, '', ['WWW-Authenticate' => 'Basic realm="webhooks"']);
        }

        $limit = 1024 * 1024;
        $raw = stream_get_contents($request->getContent(true), $limit + 1);
        abort_if($raw === false, 500);
        abort_if(strlen($raw) > $limit, 413);
        $body = json_decode($raw, true);
        abort_unless(is_array($body) && Validator::make($body, [
            'id' => ['required', 'string'],
            'event_type' => ['required', 'string'],
        ])->passes(), 400);
        if ($body['event_type'] !== 'subscription.updated') {
            return null;
        }

        $subscription = $body['content'] ?? null;
        abort_unless(is_array($subscription) && Validator::make($subscription, [
            'id' => ['required', 'string'],
            'customer_id' => ['required', 'string'],
            'status' => ['required', 'string'],
        ])->passes(), 400);
        $version = $subscription['version'] ?? null;
        abort_unless(is_int($version) && $version > 0 && $version <= 9007199254740991, 400);

        return new SubscriptionSnapshot(
            source: 'primary-billing',
            eventId: $body['id'],
            subscriptionId: $subscription['id'],
            status: $subscription['status'],
            version: $version,
        );
    }
}
