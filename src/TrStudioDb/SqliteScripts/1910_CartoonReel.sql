-- 1910_CartoonReel.sql: Cartoon reels (BRD-334 to BRD-346). One row per cartoon: the story as it was put in, the story with its
-- scenes, and every scene's state (its spoken lines and its clip), so a closed app goes on from the last finished scene and one
-- scene can be made again while the finished video stays. Owner-scoped by "UserId".
CREATE TABLE IF NOT EXISTS "CartoonReel"
(
    "CartoonReelId"   TEXT    NOT NULL,
    "UserId"          TEXT    NOT NULL,
    "StoryKey"        TEXT    NOT NULL,
    "Title"           TEXT    NOT NULL,
    "SourceText"      TEXT    NOT NULL,
    "FileName"        TEXT    NOT NULL DEFAULT '',
    "StoryJson"       TEXT    NOT NULL DEFAULT '',
    "ScenesJson"      TEXT    NOT NULL DEFAULT '[]',
    "State"           TEXT    NOT NULL,
    "Message"         TEXT    NOT NULL DEFAULT '',
    "TunePath"        TEXT    NULL,
    "ResultAssetId"   TEXT    NULL,
    "OutputPath"      TEXT    NULL,
    "DurationSeconds" REAL    NULL,
    "CreatedUtc"      TEXT    NOT NULL,
    "UpdatedUtc"      TEXT    NOT NULL,
    CONSTRAINT "PK_CartoonReel" PRIMARY KEY ("CartoonReelId")
);

CREATE INDEX IF NOT EXISTS "IX_CartoonReel_UserId" ON "CartoonReel" ("UserId", "CreatedUtc");
