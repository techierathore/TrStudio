-- 1940_JobCall.sql (1 January 2027, REQ-NFR-007), SQLite.
-- "CallId": the number of the call to the provider a job is in, written down before the call goes out. What the call costs and the
-- files it makes carry it, so that nothing is paid, counted or stored twice. A job from before this script has none.
-- "RunnerId": the open copy of TrStudio that works on the job, so that a second copy on the same library leaves it alone.
-- "NothingOrdered": 1 when the provider took no order for the present call, so that nothing is paid for it.
ALTER TABLE "GenerationJob" ADD COLUMN "CallId" TEXT NULL;
ALTER TABLE "GenerationJob" ADD COLUMN "RunnerId" TEXT NULL;
ALTER TABLE "GenerationJob" ADD COLUMN "NothingOrdered" INTEGER NOT NULL DEFAULT 0;
