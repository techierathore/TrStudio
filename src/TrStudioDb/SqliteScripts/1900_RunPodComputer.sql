-- 1900_RunPodComputer.sql: a RunPod computer running ComfyUI, started and stopped from TrStudio (BRD-321 to BRD-324, BRD-326).
-- A ComfyUI server can be a RunPod computer: its ComfyUI answers only with a password TrStudio makes (kept encrypted, like a
-- provider's key), and a stopped one stays in the list as Stopped. One row per computer TrStudio started, so its time and cost
-- are known after it is gone and counted in the month's spend once. No address, card name or price is written here.
ALTER TABLE "ComfyServer" ADD COLUMN "PasswordEnc" TEXT NULL;
ALTER TABLE "ComfyServer" ADD COLUMN "RunPodPodId" TEXT NOT NULL DEFAULT '';
ALTER TABLE "ComfyServer" ADD COLUMN "StoppedNote" TEXT NOT NULL DEFAULT '';

CREATE TABLE IF NOT EXISTS "RunPodComputer"
(
    "PodId"          TEXT    NOT NULL,
    "CardId"         TEXT    NOT NULL,
    "CardName"       TEXT    NOT NULL,
    "PricePerHour"   REAL    NOT NULL DEFAULT 0,
    "PasswordEnc"    TEXT    NULL,
    "ServerId"       TEXT    NULL,
    "StartedUtc"     TEXT    NOT NULL,
    "LastUsedUtc"    TEXT    NOT NULL,
    "EndedUtc"       TEXT    NULL,
    "EndNote"        TEXT    NOT NULL DEFAULT '',
    "CostUsd"        REAL    NOT NULL DEFAULT 0,
    "SpendRecorded"  INTEGER NOT NULL DEFAULT 0,
    CONSTRAINT "PkRunPodComputer" PRIMARY KEY ("PodId")
);
