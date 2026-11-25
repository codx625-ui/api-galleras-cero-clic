ALTER TABLE "AportesApuestas"
    ADD COLUMN IF NOT EXISTS "ClaveIdempotencia" VARCHAR(64);

ALTER TABLE "AportesApuestas"
    ADD COLUMN IF NOT EXISTS "MontoReembolsoAnticipadoEntregadoSoles" NUMERIC(12, 2) NOT NULL DEFAULT 0.00;

ALTER TABLE "AportesApuestas"
    ADD COLUMN IF NOT EXISTS "FechaReembolsoAnticipado" TIMESTAMPTZ;

ALTER TABLE "AportesApuestas"
    ADD COLUMN IF NOT EXISTS "UsuarioReembolsoAnticipado" VARCHAR(100);

CREATE UNIQUE INDEX IF NOT EXISTS "IX_AportesApuestas_EventoId_ClaveIdempotencia"
    ON "AportesApuestas" ("EventoId", "ClaveIdempotencia")
    WHERE "ClaveIdempotencia" IS NOT NULL;

CREATE INDEX IF NOT EXISTS "IX_AportesApuestas_EventoId_DocumentoIdentidad"
    ON "AportesApuestas" ("EventoId", "DocumentoIdentidad")
    WHERE "DocumentoIdentidad" IS NOT NULL;

CREATE INDEX IF NOT EXISTS "IX_AportesApuestas_EventoId_NombreApostador"
    ON "AportesApuestas" ("EventoId", "NombreApostador");

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'CK_AportesApuestas_ReembolsoAnticipadoValido') THEN
        ALTER TABLE "AportesApuestas"
            ADD CONSTRAINT "CK_AportesApuestas_ReembolsoAnticipadoValido"
            CHECK (
                "MontoReembolsoAnticipadoEntregadoSoles" >= 0
                AND "MontoReembolsoAnticipadoEntregadoSoles" <= "MontoAportadoSoles"
            );
    END IF;
END $$;
