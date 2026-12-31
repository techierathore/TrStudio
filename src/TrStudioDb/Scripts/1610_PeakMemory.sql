-- 1610_PeakMemory.sql: the PostgreSQL twin of SqliteScripts/1800 for the generation log only, so the shared
-- GenerationLogRepository keeps working on the old server head. The desktop app uses SQLite.
ALTER TABLE "GenerationLog" ADD COLUMN IF NOT EXISTS "PeakMemoryGb" NUMERIC NULL;
ALTER TABLE "GenerationLog" ADD COLUMN IF NOT EXISTS "PeakVramGb" NUMERIC NULL;
