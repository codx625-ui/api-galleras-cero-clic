ALTER TABLE "PeleasCombate"
    ADD COLUMN IF NOT EXISTS "FechaInicioReloj" TIMESTAMPTZ NULL;

ALTER TABLE "PeleasCombate"
    ADD COLUMN IF NOT EXISTS "VersionRegistro" INTEGER NOT NULL DEFAULT 1;

UPDATE "PeleasCombate"
SET "FechaInicioReloj" = "FechaInicio"
WHERE "Estado" = 1
  AND "FechaInicioReloj" IS NULL
  AND "FechaInicio" IS NOT NULL;

CREATE TABLE IF NOT EXISTS "DictamenesPelea" (
    "Id" SERIAL PRIMARY KEY,
    "PeleaId" INTEGER NOT NULL REFERENCES "PeleasCombate" ("Id") ON DELETE CASCADE,
    "JuezUsuarioId" INTEGER NOT NULL REFERENCES "UsuariosSistema" ("Id") ON DELETE RESTRICT,
    "Resultado" INTEGER NOT NULL,
    "DuracionSegundos" INTEGER NOT NULL,
    "MotivoFin" INTEGER NOT NULL,
    "NotasJuez" VARCHAR(500),
    "FechaRegistro" TIMESTAMPTZ NOT NULL
);

CREATE INDEX IF NOT EXISTS "IX_DictamenesPelea_PeleaId_FechaRegistro"
    ON "DictamenesPelea" ("PeleaId", "FechaRegistro");
