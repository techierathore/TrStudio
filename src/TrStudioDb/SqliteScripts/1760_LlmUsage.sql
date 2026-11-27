-- 1760_LlmUsage.sql: one row for every text-chat call (REQ-UI-140). The top bar's "tokens this month"
-- adds these rows up for the signed-in user over the current calendar month (UTC), so the total
-- survives a restart of the app. Each row carries its owner in "UserId".
CREATE TABLE IF NOT EXISTS "LlmUsage"
(
    "UsageId"      TEXT    NOT NULL,
    "UserId"       TEXT    NOT NULL,
    "ModelId"      TEXT    NOT NULL,
    "InputTokens"  INTEGER NOT NULL DEFAULT 0,
    "OutputTokens" INTEGER NOT NULL DEFAULT 0,
    "CostUsd"      NUMERIC NOT NULL DEFAULT 0,
    "CreatedUtc"   TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ','now')),
    CONSTRAINT "PkLlmUsage" PRIMARY KEY ("UsageId")
);

CREATE INDEX IF NOT EXISTS "IXLlmUsageUserCreated"
    ON "LlmUsage" ("UserId", "CreatedUtc");
