-- 1780_Episodes.sql: Make episode (BRD-259 to BRD-268, run of 29 Nov 2026). One row per episode run
-- (one Lekhak part made with one model, look and orientation) and one row per call to the video model
-- (a "take": one or more shots in a row). A take that finished keeps its clip, so pressing Make episode
-- again after a stop, an error or the money limit carries on from the first unfinished take and never
-- makes or pays for a finished one twice (BRD-266). EpisodeCharacter keeps the one reference picture of
-- each character of a series, so every part of the series reuses it (BRD-260). Every row carries its owner.
CREATE TABLE IF NOT EXISTS "EpisodeRun"
(
    "EpisodeRunId"   TEXT    NOT NULL,
    "UserId"         TEXT    NOT NULL,
    "RunKey"         TEXT    NOT NULL,
    "SeriesKey"      TEXT    NOT NULL,
    "Title"          TEXT    NOT NULL,
    "PartNumber"     INTEGER NOT NULL,
    "ScriptJson"     TEXT    NOT NULL,
    "Orientation"    TEXT    NOT NULL DEFAULT 'horizontal',
    "VideoModelId"   TEXT    NOT NULL,
    "PictureModelId" TEXT,
    "Resolution"     TEXT    NOT NULL DEFAULT '720p',
    "StyleName"      TEXT,
    "StyleText"      TEXT,
    "Captions"       INTEGER NOT NULL DEFAULT 0,
    "State"          TEXT    NOT NULL DEFAULT 'Pending',
    "Message"        TEXT,
    "CostUsd"        NUMERIC NOT NULL DEFAULT 0,
    "ResultAssetId"  TEXT,
    "OutputPath"     TEXT,
    "Width"          INTEGER,
    "Height"         INTEGER,
    "DurationSeconds" NUMERIC,
    "FileBytes"      INTEGER,
    "CreatedUtc"     TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ','now')),
    "StartedUtc"     TEXT,
    "FinishedUtc"    TEXT,
    CONSTRAINT "PkEpisodeRun" PRIMARY KEY ("EpisodeRunId")
);

CREATE INDEX IF NOT EXISTS "IXEpisodeRunUserKey" ON "EpisodeRun" ("UserId", "RunKey");

CREATE TABLE IF NOT EXISTS "EpisodeTake"
(
    "EpisodeRunId"  TEXT    NOT NULL,
    "TakeIndex"     INTEGER NOT NULL,
    "UserId"        TEXT    NOT NULL,
    "ShotsJson"     TEXT    NOT NULL,
    "Prompt"        TEXT    NOT NULL,
    "Seconds"       INTEGER NOT NULL,
    "ModelSeconds"  INTEGER NOT NULL,
    "CharactersJson" TEXT   NOT NULL DEFAULT '[]',
    "State"         TEXT    NOT NULL DEFAULT 'Pending',
    "Attempts"      INTEGER NOT NULL DEFAULT 0,
    "JobId"         TEXT,
    "AssetId"       TEXT,
    "CostUsd"       NUMERIC NOT NULL DEFAULT 0,
    "Note"          TEXT,
    "StartedUtc"    TEXT,
    "FinishedUtc"   TEXT,
    CONSTRAINT "PkEpisodeTake" PRIMARY KEY ("EpisodeRunId", "TakeIndex")
);

CREATE TABLE IF NOT EXISTS "EpisodeCharacter"
(
    "UserId"         TEXT NOT NULL,
    "SeriesKey"      TEXT NOT NULL,
    "Name"           TEXT NOT NULL,
    "Look"           TEXT NOT NULL,
    "CharacterId"    TEXT,
    "PictureAssetId" TEXT,
    "CostUsd"        NUMERIC NOT NULL DEFAULT 0,
    "CreatedUtc"     TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ','now')),
    CONSTRAINT "PkEpisodeCharacter" PRIMARY KEY ("UserId", "SeriesKey", "Name")
);
