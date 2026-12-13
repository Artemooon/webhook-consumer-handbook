<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    public function up(): void
    {
        Schema::create('webhook_deliveries', function (Blueprint $table) {
            $table->text('source');
            $table->text('event_id');
            $table->primary(['source', 'event_id']);
            $table->text('subscription_id');
            $table->text('subscription_status');
            $table->bigInteger('resource_version');
            $table->text('raw_body');
            $table->timestampTz('received_at');
            $table->timestampTz('completed_at')->nullable();
        });

        Schema::create('webhook_subscription_status', function (Blueprint $table) {
            $table->text('source');
            $table->text('subscription_id');
            $table->primary(['source', 'subscription_id']);
            $table->text('status');
            $table->bigInteger('resource_version');
        });
    }

    public function down(): void
    {
        Schema::dropIfExists('webhook_subscription_status');
        Schema::dropIfExists('webhook_deliveries');
    }
};
