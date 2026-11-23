-- 1750_AddedByUser.sql — BRD-211 (owner run of 22 Nov 2026, point 6).
-- A model the app ships is a catalogue entry the user can tick on the provider's screen; it enters the
-- user's own list (Registry & Providers, the studios' model lists) only when the user adds it. Before
-- this, the rows below were switched on for everybody, so saving a Venice key made the two Wan 3.0 rows
-- appear as if the user had added them. Rows a user or a test made keep AddedByUser = 1 (the default).
-- Nothing is deleted; the digital twin, multi-shot assembly and clip extension still use the Wan rows by id.
-- The two test rows (stub-echo, stub-voice) are not listed here: the shipped app never shows them at all.
ALTER TABLE "RegistryModel" ADD COLUMN "AddedByUser" INTEGER NOT NULL DEFAULT 1;

UPDATE "RegistryModel"
   SET "AddedByUser" = 0
 WHERE "RegistryModelId" IN (
       'avatar-runpod-high', 'gpt-4o-chat', 'heygen-premium', 'llama-3-70b-chat', 'musetalk-fast',
       'onnx-sdxl-local', 'venice-wan3-i2v', 'venice-wan3-r2v',
       'video-i2v-fast', 'video-i2v-high', 'video-i2v-premium', 'video-t2v-fast', 'video-t2v-high',
       'video-t2v-premium');
