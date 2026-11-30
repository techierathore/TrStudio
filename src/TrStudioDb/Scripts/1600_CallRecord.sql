-- 1600_CallRecord.sql: the PostgreSQL twin of SqliteScripts/1790 for the generation log only (ADR-036), so the
-- shared GenerationLogRepository keeps working on the old server head. The desktop app uses SQLite.
ALTER TABLE "GenerationJob" ADD COLUMN IF NOT EXISTS "BalanceBeforeUsd" NUMERIC NULL;
ALTER TABLE "GenerationLog" ADD COLUMN IF NOT EXISTS "RequestSentUtc" TIMESTAMPTZ NULL;
ALTER TABLE "GenerationLog" ADD COLUMN IF NOT EXISTS "AnswerReceivedUtc" TIMESTAMPTZ NULL;
ALTER TABLE "GenerationLog" ADD COLUMN IF NOT EXISTS "BalanceBeforeUsd" NUMERIC NULL;
ALTER TABLE "GenerationLog" ADD COLUMN IF NOT EXISTS "BalanceAfterUsd" NUMERIC NULL;
