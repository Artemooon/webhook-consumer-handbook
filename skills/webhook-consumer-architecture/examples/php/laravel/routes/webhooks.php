<?php

use App\Http\Controllers\SubscriptionWebhookController;
use Illuminate\Support\Facades\Route;

Route::post('/webhooks/subscriptions', SubscriptionWebhookController::class);
