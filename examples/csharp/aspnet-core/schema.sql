BEGIN;
CREATE TABLE subscription_inbox (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    source text NOT NULL,
    event_id text NOT NULL,
    subscription_id text NOT NULL,
    status text NOT NULL,
    version bigint NOT NULL,
    received_at timestamptz NOT NULL DEFAULT now(),
    state text NOT NULL DEFAULT 'pending'
        CHECK (state IN ('pending', 'processing', 'retry', 'completed', 'failed')),
    attempts integer NOT NULL DEFAULT 0,
    due_at timestamptz NOT NULL DEFAULT now(),
    claim uuid,
    last_error text,
    completed_at timestamptz,
    UNIQUE (source, event_id)
);
CREATE INDEX subscription_due ON subscription_inbox (due_at, id)
    WHERE state IN ('pending', 'retry', 'processing');

CREATE TABLE subscription_status (
    source text NOT NULL,
    subscription_id text NOT NULL,
    status text NOT NULL,
    version bigint NOT NULL,
    PRIMARY KEY (source, subscription_id)
);
COMMIT;
