<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    public function up(): void
    {
        Schema::create('chargebee_deliveries', function (Blueprint $table) {
            $table->text('event_id')->primary();
            $table->text('subscription_id');
            $table->text('subscription_status');
            $table->bigInteger('resource_version');
            $table->text('raw_body');
            $table->timestampTz('received_at');
            $table->timestampTz('completed_at')->nullable();
        });

        Schema::create('chargebee_subscription_status', function (Blueprint $table) {
            $table->text('subscription_id')->primary();
            $table->text('status');
            $table->bigInteger('resource_version');
        });
    }

    public function down(): void
    {
        Schema::dropIfExists('chargebee_subscription_status');
        Schema::dropIfExists('chargebee_deliveries');
    }
};
