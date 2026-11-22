-- 1740_ProviderOffWithoutKey.sql — REQ-FN-119 (owner points 3.1, 22 Nov 2026).
-- A provider is off until its key is saved. Earlier builds listed HeyGen, fal.ai and RunPod as on
-- with no key entered. This switches off every ProviderKey row that has no stored key, and changes
-- nothing else: no row is deleted, no other column or table is touched. Rows with a key keep their
-- switch as it is. (Idempotent; "UpdatedUtc" is left alone on purpose.)
UPDATE "ProviderKey"
   SET "IsEnabled" = 0
 WHERE ("EncryptedKey" IS NULL OR "EncryptedKey" = '')
   AND "IsEnabled" <> 0;
