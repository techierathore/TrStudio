-- 1890_ComfyServer.sql: the list of ComfyUI servers (REQ-UI-192, BRD-314, ADR-054) and model installs onto a server (REQ-FN-166, BRD-316).
-- One row per server: the name, the address the owner typed, an optional TrStudio helper address and its key (kept encrypted,
-- like a provider's key), whether it is the default, and what its last Test read. No address is written here: the one address
-- the app kept before ("ComfyUI:BaseUrl" in AppSetting) becomes the first row and the default.
CREATE TABLE IF NOT EXISTS "ComfyServer"
(
    "ComfyServerId"   TEXT    NOT NULL,
    "Name"            TEXT    NOT NULL,
    "Address"         TEXT    NOT NULL,
    "HelperAddress"   TEXT    NOT NULL DEFAULT '',
    "HelperKeyEnc"    TEXT,
    "IsDefault"       INTEGER NOT NULL DEFAULT 0,
    "LastTestedUtc"   TEXT,
    "LastTestJson"    TEXT,
    "CreatedUtc"      TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ','now')),
    CONSTRAINT "PkComfyServer" PRIMARY KEY ("ComfyServerId")
);

INSERT INTO "ComfyServer" ("ComfyServerId", "Name", "Address", "IsDefault")
SELECT lower(hex(randomblob(4))) || '-' || lower(hex(randomblob(2))) || '-4' || substr(lower(hex(randomblob(2))), 2) || '-a' || substr(lower(hex(randomblob(2))), 2) || '-' || lower(hex(randomblob(6))),
       'ComfyUI', "SettingValue", 1
FROM "AppSetting"
WHERE "SettingKey" = 'ComfyUI:BaseUrl' AND trim("SettingValue") <> ''
  AND NOT EXISTS (SELECT 1 FROM "ComfyServer");

-- The server a run of Episodes was made on (null: the default).
ALTER TABLE "EpisodeRun" ADD COLUMN "ComfyServerId" TEXT NULL;

-- A model install onto a server: the helper downloads into the server's ComfyUI models folder.
ALTER TABLE "ModelInstall" ADD COLUMN "ServerId" TEXT NULL;
ALTER TABLE "ModelInstall" ADD COLUMN "ServerName" TEXT NULL;
ALTER TABLE "ModelInstall" ADD COLUMN "Folder" TEXT NULL;
ALTER TABLE "ModelInstall" ADD COLUMN "FileName" TEXT NULL;
ALTER TABLE "ModelInstall" ADD COLUMN "HelperJobId" TEXT NULL;
