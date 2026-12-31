-- 1920_CharacterAge.sql: whether a character is an adult or under 18 is the owner's own choice (review of 31 Dec 2026, REQ-UI-212).
-- "AgeChoice" is NotChosen, Adult or Under18. A character from before starts at NotChosen, so its card asks; one already marked as a child
-- ("DepictsMinor") is Under18. "AgeChosenUtc" is when the choice last changed: a voice consent from before it no longer counts, and stays
-- in "ConsentEvidence" and "VoiceConsentEvidence" as history. No row of a character or a consent is removed.
ALTER TABLE "Character" ADD COLUMN "AgeChoice" TEXT NOT NULL DEFAULT 'NotChosen';
ALTER TABLE "Character" ADD COLUMN "AgeChosenUtc" TEXT NULL;
UPDATE "Character" SET "AgeChoice" = 'Under18' WHERE "DepictsMinor" = 1;
