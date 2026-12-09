<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Support\Facades\DB;

return new class extends Migration
{
    public function up(): void
    {
        DB::statement('ALTER TABLE chargebee_deliveries RENAME TO webhook_deliveries');
        DB::statement('ALTER TABLE chargebee_subscription_status RENAME TO webhook_subscription_status');
        foreach (['webhook_deliveries' => 'event_id', 'webhook_subscription_status' => 'subscription_id'] as $table => $id) {
            $oldKey = str_replace('webhook_', 'chargebee_', $table).'_pkey';
            DB::statement("ALTER TABLE $table ADD COLUMN source text NOT NULL DEFAULT 'primary-billing',
                DROP CONSTRAINT $oldKey, ADD PRIMARY KEY (source, $id)");
            DB::statement("ALTER TABLE $table ALTER COLUMN source DROP DEFAULT");
        }
    }

    public function down(): void
    {
        foreach (['webhook_deliveries' => 'event_id', 'webhook_subscription_status' => 'subscription_id'] as $table => $id) {
            if (DB::table($table)->where('source', '<>', 'primary-billing')->exists()) {
                throw new RuntimeException('Cannot remove source identity while another source has rows.');
            }
            $oldTable = str_replace('webhook_', 'chargebee_', $table);
            DB::statement("ALTER TABLE $table DROP CONSTRAINT {$table}_pkey, DROP COLUMN source,
                ADD CONSTRAINT {$oldTable}_pkey PRIMARY KEY ($id)");
            DB::statement("ALTER TABLE $table RENAME TO $oldTable");
        }
    }
};
