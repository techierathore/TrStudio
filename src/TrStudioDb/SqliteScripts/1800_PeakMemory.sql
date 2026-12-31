-- 1800_PeakMemory.sql: the call record of a local ComfyUI call keeps how much memory the Mac used while it ran (owner
-- brief of 1 Dec 2026). "PeakMemoryGb" is the most RAM used (total minus free) and "PeakVramGb" the most graphics memory
-- torch held, both in gigabytes and sampled every 2 seconds from the send to the result. Null for every other call.
ALTER TABLE "GenerationLog" ADD COLUMN "PeakMemoryGb" NUMERIC NULL;
ALTER TABLE "GenerationLog" ADD COLUMN "PeakVramGb" NUMERIC NULL;
