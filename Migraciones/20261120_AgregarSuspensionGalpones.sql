-- Migración: agrega control de suspensión reversible para galpones / dueños de gallos.
ALTER TABLE "Galpones"
    ADD COLUMN IF NOT EXISTS "Suspendida" BOOLEAN NOT NULL DEFAULT FALSE;

ALTER TABLE "Galpones"
    ADD COLUMN IF NOT EXISTS "MotivoSuspension" VARCHAR(300) NULL;

ALTER TABLE "Galpones"
    ADD COLUMN IF NOT EXISTS "FechaSuspension" TIMESTAMPTZ NULL;
