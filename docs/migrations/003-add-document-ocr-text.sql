ALTER TABLE "Documents"
    ADD COLUMN IF NOT EXISTS "OcrText" text NULL;
