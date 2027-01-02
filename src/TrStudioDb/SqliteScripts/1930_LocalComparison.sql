-- 1930_LocalComparison.sql: Compare two versions on this Mac (BRD-383, REQ-UI-217). One row for a comparison with its
-- frozen inputs, and one row for every run of a side. A retry adds a run; it never changes one that has a result.
-- The results themselves stay in "GeneratedAsset". Every comparison carries its owner in "UserId".
CREATE TABLE IF NOT EXISTS "LocalComparison"
(
    "LocalComparisonId" TEXT    NOT NULL,
    "UserId"            TEXT    NOT NULL,
    "RequestId"         TEXT    NOT NULL,
    "Kind"              TEXT    NOT NULL,
    "Source"            TEXT    NOT NULL,
    "Prompt"            TEXT    NOT NULL,
    "InputsJson"        TEXT    NOT NULL,
    "VersionsJson"      TEXT    NOT NULL,
    "SettingsJson"      TEXT    NOT NULL,
    "Choice"            TEXT,
    "NoteA"             TEXT,
    "NoteB"             TEXT,
    "CreatedUtc"        TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ','now')),
    CONSTRAINT "PkLocalComparison" PRIMARY KEY ("LocalComparisonId"),
    CONSTRAINT "UcLocalComparisonUserRequest" UNIQUE ("UserId", "RequestId")
);

CREATE INDEX IF NOT EXISTS "IXLocalComparisonUserKind"
    ON "LocalComparison" ("UserId", "Kind", "CreatedUtc");

CREATE TABLE IF NOT EXISTS "LocalComparisonRun"
(
    "LocalComparisonRunId" TEXT    NOT NULL,
    "LocalComparisonId"    TEXT    NOT NULL,
    "Side"                 TEXT    NOT NULL,
    "RunNumber"            INTEGER NOT NULL,
    "RequestId"            TEXT    NOT NULL,
    "JobId"                TEXT,
    "AssetId"              TEXT,
    "State"                TEXT    NOT NULL,
    "Message"              TEXT,
    "JobJson"              TEXT,
    "LoggedSeconds"        REAL,
    "AskedUtc"             TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ','now')),
    "EndedUtc"             TEXT,
    CONSTRAINT "PkLocalComparisonRun" PRIMARY KEY ("LocalComparisonRunId"),
    CONSTRAINT "FkLocalComparisonRunLocalComparison" FOREIGN KEY ("LocalComparisonId") REFERENCES "LocalComparison" ("LocalComparisonId"),
    CONSTRAINT "UcLocalComparisonRunSideNumber" UNIQUE ("LocalComparisonId", "Side", "RunNumber")
);

CREATE INDEX IF NOT EXISTS "IXLocalComparisonRunAsset"
    ON "LocalComparisonRun" ("AssetId");
