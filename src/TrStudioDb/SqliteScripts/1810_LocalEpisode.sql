-- 1810_LocalEpisode.sql: Make episode on Local (owner brief of 2 Dec 2026, BRD-279 to BRD-284). On Local an episode is
-- many small calls (a character's picture, a shot's picture, each clip part, each spoken line), so "EpisodeCall" now
-- also keeps the step each call made ("StepKey", e.g. "clip:3:1") and the file it made ("AssetId"): a run that is stopped
-- or closed carries on from the first step with no file and never makes a finished step again. A spoken line is not a
-- ComfyUI job, so it keeps its own record in the same row (model, sent, received, time taken, memory, outcome, note,
-- and the seconds of speech). "EpisodeRun" keeps the keep-the-face model and the voice choice ("local" or "none").
ALTER TABLE "EpisodeRun" ADD COLUMN "KeepFaceModelId" TEXT NULL;
ALTER TABLE "EpisodeRun" ADD COLUMN "Voice" TEXT NULL;

ALTER TABLE "EpisodeCall" ADD COLUMN "StepKey" TEXT NULL;
ALTER TABLE "EpisodeCall" ADD COLUMN "AssetId" TEXT NULL;
ALTER TABLE "EpisodeCall" ADD COLUMN "ModelId" TEXT NULL;
ALTER TABLE "EpisodeCall" ADD COLUMN "SentUtc" TEXT NULL;
ALTER TABLE "EpisodeCall" ADD COLUMN "ReceivedUtc" TEXT NULL;
ALTER TABLE "EpisodeCall" ADD COLUMN "DurationMs" INTEGER NULL;
ALTER TABLE "EpisodeCall" ADD COLUMN "PeakMemoryGb" NUMERIC NULL;
ALTER TABLE "EpisodeCall" ADD COLUMN "Outcome" TEXT NULL;
ALTER TABLE "EpisodeCall" ADD COLUMN "Note" TEXT NULL;
ALTER TABLE "EpisodeCall" ADD COLUMN "AudioSeconds" NUMERIC NULL;
