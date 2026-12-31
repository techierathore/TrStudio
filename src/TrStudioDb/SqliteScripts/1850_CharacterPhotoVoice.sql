-- 1850_CharacterPhotoVoice.sql: a character made from a real person's photo and its voice sample (owner brief of 9 Dec 2026, BRD-301, BRD-302).
-- "PhotoAssetId" is the photo the character was made from (null: made from words); such a character stays on Local providers (BRD-313).
-- "VoiceSampleAssetId" is the 2 to 15 second clip the Local voice copies for the character's lines; "VoiceSampleSeconds" is its length.
ALTER TABLE "Character" ADD COLUMN "PhotoAssetId" TEXT NULL;
ALTER TABLE "Character" ADD COLUMN "VoiceSampleAssetId" TEXT NULL;
ALTER TABLE "Character" ADD COLUMN "VoiceSampleSeconds" REAL NULL;
