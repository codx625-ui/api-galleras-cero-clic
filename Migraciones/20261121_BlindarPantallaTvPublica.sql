-- Migracion: blinda la pantalla TV publica por evento.
-- 1) Agrega la revocacion permanente (irresucitable) del enlace y QR publico.
-- 2) Revoca de inmediato la pantalla de los eventos ya finalizados.
-- 3) Garantiza que el codigo publico sea unico a nivel global (todas las empresas).
-- Nota: antes de ejecutar este script, el arranque de la API regenera con entropia
-- criptografica los codigos publicos que no cumplen el formato ev_ + 16 hexadecimales.

ALTER TABLE "EventosGallera"
    ADD COLUMN IF NOT EXISTS "TvPublicaRevocada" BOOLEAN NOT NULL DEFAULT FALSE;

ALTER TABLE "EventosGallera"
    ADD COLUMN IF NOT EXISTS "FechaRevocacionTv" TIMESTAMPTZ NULL;

-- Estado 4 = Finalizado
UPDATE "EventosGallera"
SET "TvPublicaRevocada" = TRUE,
    "FechaRevocacionTv" = COALESCE("FechaRevocacionTv", "FechaCierre", NOW())
WHERE "Estado" = 4
  AND "TvPublicaRevocada" = FALSE;

-- Reemplaza el indice no unico anterior por uno unico con el mismo nombre del modelo EF.
DO $$
BEGIN
    IF EXISTS (
        SELECT 1
        FROM pg_indexes
        WHERE schemaname = current_schema()
          AND indexname = 'IX_EventosGallera_CodigoPublico'
          AND indexdef NOT ILIKE 'CREATE UNIQUE%'
    ) THEN
        DROP INDEX "IX_EventosGallera_CodigoPublico";
    END IF;
END $$;

CREATE UNIQUE INDEX IF NOT EXISTS "IX_EventosGallera_CodigoPublico"
    ON "EventosGallera" ("CodigoPublico");
