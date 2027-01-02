-- 1620_JobCall.sql: the PostgreSQL twin of SqliteScripts/1940, so the shared JobRepository keeps working on the old server
-- head. The desktop app uses SQLite.
ALTER TABLE "GenerationJob" ADD COLUMN IF NOT EXISTS "CallId" UUID NULL;
ALTER TABLE "GenerationJob" ADD COLUMN IF NOT EXISTS "RunnerId" TEXT NULL;
ALTER TABLE "GenerationJob" ADD COLUMN IF NOT EXISTS "NothingOrdered" BOOLEAN NOT NULL DEFAULT FALSE;
