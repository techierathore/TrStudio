-- 1820_H3Talking.sql: the talking shots of an episode (owner brief of 4 Dec 2026, BRD-287 to BRD-290).
-- "Talking" is "h3" when an episode on Local makes its talking shots as film shots (null: the ComfyUI video model);
-- "TalkingSize" is the size of the shots (768x1344, 480x864 or 640x640); "BigShot" is the one shot made at 768x1344, or null.
-- No other table is needed for them.
ALTER TABLE "EpisodeRun" ADD COLUMN "Talking" TEXT NULL;
ALTER TABLE "EpisodeRun" ADD COLUMN "TalkingSize" TEXT NULL;
ALTER TABLE "EpisodeRun" ADD COLUMN "BigShot" INTEGER NULL;
