-- 1770_ModelComparison.sql: Compare pictures and Compare video (REQ-FN-132, REQ-FN-133). One row per
-- comparison and one row per result slot (A to D). The model of a slot is kept here but the screen shows
-- it only after every slot is rated ("Revealed"). Every row carries its owner in "UserId".
CREATE TABLE IF NOT EXISTS "ModelComparison"
(
    "ComparisonId" TEXT    NOT NULL,
    "UserId"       TEXT    NOT NULL,
    "Kind"         TEXT    NOT NULL,
    "Prompt"       TEXT    NOT NULL,
    "TotalUsd"     NUMERIC NOT NULL DEFAULT 0,
    "Revealed"     INTEGER NOT NULL DEFAULT 0,
    "CreatedUtc"   TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ','now')),
    CONSTRAINT "PkModelComparison" PRIMARY KEY ("ComparisonId")
);

CREATE INDEX IF NOT EXISTS "IXModelComparisonUserKind"
    ON "ModelComparison" ("UserId", "Kind", "CreatedUtc");

CREATE TABLE IF NOT EXISTS "ModelComparisonSlot"
(
    "ComparisonId"   TEXT    NOT NULL,
    "Slot"           TEXT    NOT NULL,
    "ModelId"        TEXT    NOT NULL,
    "ModelName"      TEXT    NOT NULL,
    "JobId"          TEXT,
    "AssetId"        TEXT,
    "State"          TEXT    NOT NULL DEFAULT 'Running',
    "FailureMessage" TEXT,
    "Rating"         INTEGER,
    "PriceUsd"       NUMERIC,
    "DurationMs"     INTEGER,
    "StartedUtc"     TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ','now')),
    "FinishedUtc"    TEXT,
    CONSTRAINT "PkModelComparisonSlot" PRIMARY KEY ("ComparisonId", "Slot")
);
