<?php

use App\Http\Controllers\ChargebeeWebhookController;
use Illuminate\Support\Facades\Route;

Route::post('/webhooks/chargebee', ChargebeeWebhookController::class);
