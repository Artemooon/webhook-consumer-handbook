<?php

namespace App\Http\Controllers;

use App\Webhooks\SubscriptionProviderAdapter;
use App\Webhooks\SubscriptionInbox;
use Illuminate\Database\QueryException;
use Illuminate\Http\Request;
use Illuminate\Http\Response;
use Illuminate\Support\Facades\Log;
use Throwable;

final class SubscriptionWebhookController
{
    public function __invoke(Request $request, SubscriptionProviderAdapter $adapter, SubscriptionInbox $inbox): Response
    {
        $event = $adapter->snapshot($request);
        if ($event === null) {
            return response('', 200);
        }
        try {
            $inserted = $inbox->accept($event, $request->getContent());
        } catch (QueryException $error) {
            // QueryException messages include bindings, including the original body.
            try {
                Log::error('Webhook inbox transaction failed', ['sqlstate' => $error->errorInfo[0] ?? null]);
            } catch (Throwable) {
                // Logging is best effort. The provider can retry the failed write.
            }
            return response('', 500);
        }

        return response('', $inserted ? 202 : 200);
    }
}
