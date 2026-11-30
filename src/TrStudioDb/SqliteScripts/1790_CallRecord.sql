-- 1790_CallRecord.sql: the record of every call to a model (owner brief of 30 Nov 2026, BRD-269 to BRD-276,
-- ADR-036). A picture, video or voice call is a "GenerationLog" row; a chat call is an "LlmUsage" row. Each now
-- keeps, beside the price shown ("CostEstimate" / "PriceShownUsd") and the price paid ("ActualCost" / "CostUsd",
-- 0 for Local): the moment the request was sent, the moment the answer came, the time taken, and the provider's
-- balance in US dollars read just before and just after the call (null when the provider gives none).
-- "GenerationJob"."BalanceBeforeUsd" keeps the balance read before sending, so a call that is resumed after the
-- app closed still has it. "EpisodeCall" lists every call an episode run made (character pictures and every
-- attempt of every take), so Episodes can show the table of calls and write it beside the MP4 as a .csv.
ALTER TABLE "GenerationJob" ADD COLUMN "BalanceBeforeUsd" NUMERIC NULL;

ALTER TABLE "GenerationLog" ADD COLUMN "RequestSentUtc" TEXT NULL;
ALTER TABLE "GenerationLog" ADD COLUMN "AnswerReceivedUtc" TEXT NULL;
ALTER TABLE "GenerationLog" ADD COLUMN "BalanceBeforeUsd" NUMERIC NULL;
ALTER TABLE "GenerationLog" ADD COLUMN "BalanceAfterUsd" NUMERIC NULL;

ALTER TABLE "LlmUsage" ADD COLUMN "PriceShownUsd" NUMERIC NULL;
ALTER TABLE "LlmUsage" ADD COLUMN "RequestSentUtc" TEXT NULL;
ALTER TABLE "LlmUsage" ADD COLUMN "AnswerReceivedUtc" TEXT NULL;
ALTER TABLE "LlmUsage" ADD COLUMN "DurationMs" INTEGER NULL;
ALTER TABLE "LlmUsage" ADD COLUMN "BalanceBeforeUsd" NUMERIC NULL;
ALTER TABLE "LlmUsage" ADD COLUMN "BalanceAfterUsd" NUMERIC NULL;

CREATE TABLE IF NOT EXISTS "EpisodeCall"
(
    "EpisodeRunId" TEXT    NOT NULL,
    "CallIndex"    INTEGER NOT NULL,
    "UserId"       TEXT    NOT NULL,
    "JobId"        TEXT    NOT NULL,
    "Kind"         TEXT    NOT NULL,
    "TakeIndex"    INTEGER NULL,
    "Attempt"      INTEGER NOT NULL DEFAULT 1,
    "Label"        TEXT    NOT NULL DEFAULT '',
    "CreatedUtc"   TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ','now')),
    CONSTRAINT "PkEpisodeCall" PRIMARY KEY ("EpisodeRunId", "CallIndex")
);

CREATE INDEX IF NOT EXISTS "IXEpisodeCallUserRun" ON "EpisodeCall" ("UserId", "EpisodeRunId");
