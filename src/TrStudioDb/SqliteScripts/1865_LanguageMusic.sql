-- 1865_LanguageMusic.sql: a second language of the same episode and music under the episode (owner brief of 9 Dec 2026, REQ-FN-163, REQ-UI-188).
-- "Language" is the language of the run's spoken lines when it is not the script's own (e.g. Bhojpuri beside Hindi); null for the script's own.
-- "Music" is 1 when the run puts a tune made by ACE-Step in ComfyUI under the whole episode.
ALTER TABLE "EpisodeRun" ADD COLUMN "Language" TEXT NULL;
ALTER TABLE "EpisodeRun" ADD COLUMN "Music" INTEGER NOT NULL DEFAULT 0;
