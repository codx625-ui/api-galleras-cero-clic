CREATE TABLE IF NOT EXISTS "PactosApuesta" (
    "Id" SERIAL PRIMARY KEY,
    "EmpresaId" INTEGER NOT NULL DEFAULT 1,
    "EventoId" INTEGER NOT NULL REFERENCES "EventosGallera" ("Id") ON DELETE CASCADE,
    "PeleaId" INTEGER NOT NULL REFERENCES "PeleasCombate" ("Id") ON DELETE CASCADE,
    "CodigoPacto" VARCHAR(24) NOT NULL,
    "Modalidad" INTEGER NOT NULL DEFAULT 1,
    "EsGabela" BOOLEAN NOT NULL DEFAULT FALSE,
    "MontoTotalRojoSoles" NUMERIC(12, 2) NOT NULL,
    "MontoTotalAzulSoles" NUMERIC(12, 2) NOT NULL,
    "Estado" INTEGER NOT NULL DEFAULT 1,
    "ClaveIdempotencia" VARCHAR(64),
    "NombreUsuarioOperador" VARCHAR(100) NOT NULL,
    "FechaRegistro" TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    "FechaAnulacion" TIMESTAMPTZ,
    "UsuarioAnulacion" VARCHAR(100),
    "MotivoAnulacion" VARCHAR(300),
    "Notas" VARCHAR(500)
);

ALTER TABLE "AportesApuestas"
    ADD COLUMN IF NOT EXISTS "PactoApuestaId" INTEGER REFERENCES "PactosApuesta" ("Id") ON DELETE SET NULL;

ALTER TABLE "AportesApuestas"
    ADD COLUMN IF NOT EXISTS "ModalidadRegistro" INTEGER NOT NULL DEFAULT 0;

ALTER TABLE "EmparejamientosApuestas"
    ADD COLUMN IF NOT EXISTS "PactoApuestaId" INTEGER REFERENCES "PactosApuesta" ("Id") ON DELETE SET NULL;

ALTER TABLE "EmparejamientosApuestas"
    ADD COLUMN IF NOT EXISTS "Modalidad" INTEGER NOT NULL DEFAULT 0;

ALTER TABLE "EmparejamientosApuestas"
    ADD COLUMN IF NOT EXISTS "MontoRojoSoles" NUMERIC(12, 2) NOT NULL DEFAULT 0.00;

ALTER TABLE "EmparejamientosApuestas"
    ADD COLUMN IF NOT EXISTS "MontoAzulSoles" NUMERIC(12, 2) NOT NULL DEFAULT 0.00;

UPDATE "EmparejamientosApuestas"
SET "MontoRojoSoles" = "MontoEmparejadoSoles",
    "MontoAzulSoles" = "MontoEmparejadoSoles"
WHERE "MontoRojoSoles" = 0 AND "MontoAzulSoles" = 0;

CREATE INDEX IF NOT EXISTS "IX_PactosApuesta_EmpresaId_EventoId"
    ON "PactosApuesta" ("EmpresaId", "EventoId");

CREATE INDEX IF NOT EXISTS "IX_PactosApuesta_EventoId_PeleaId"
    ON "PactosApuesta" ("EventoId", "PeleaId");

CREATE UNIQUE INDEX IF NOT EXISTS "IX_PactosApuesta_EventoId_ClaveIdempotencia"
    ON "PactosApuesta" ("EventoId", "ClaveIdempotencia")
    WHERE "ClaveIdempotencia" IS NOT NULL;

CREATE INDEX IF NOT EXISTS "IX_AportesApuestas_PactoApuestaId"
    ON "AportesApuestas" ("PactoApuestaId")
    WHERE "PactoApuestaId" IS NOT NULL;

CREATE INDEX IF NOT EXISTS "IX_EmparejamientosApuestas_PactoApuestaId"
    ON "EmparejamientosApuestas" ("PactoApuestaId")
    WHERE "PactoApuestaId" IS NOT NULL;

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'CK_PactosApuesta_MontosPositivos') THEN
        ALTER TABLE "PactosApuesta"
            ADD CONSTRAINT "CK_PactosApuesta_MontosPositivos"
            CHECK ("MontoTotalRojoSoles" > 0 AND "MontoTotalAzulSoles" > 0);
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'CK_EmparejamientosApuestas_MontosPorLadoValidos') THEN
        ALTER TABLE "EmparejamientosApuestas"
            ADD CONSTRAINT "CK_EmparejamientosApuestas_MontosPorLadoValidos"
            CHECK ("MontoRojoSoles" >= 0 AND "MontoAzulSoles" >= 0);
    END IF;
END $$;
