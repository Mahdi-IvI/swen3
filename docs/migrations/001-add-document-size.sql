BEGIN;

-- Ergänzt optionale Dateigröße in Bytes; IF NOT EXISTS macht die Änderung wiederholbar.
ALTER TABLE public."Documents"
    ADD COLUMN IF NOT EXISTS "SizeBytes" bigint;

COMMIT;
