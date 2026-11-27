-- Migración idempotente: endurecimiento de integridad relacional, bitácora y seguridad en auth/portada.

ALTER TABLE "InvitacionesPersonal"
    ADD COLUMN IF NOT EXISTS "TokenIndiceSha256" VARCHAR(64) NULL;

CREATE INDEX IF NOT EXISTS "IX_InvitacionesPersonal_TokenIndiceSha256"
    ON "InvitacionesPersonal" ("TokenIndiceSha256")
    WHERE "TokenIndiceSha256" IS NOT NULL;

ALTER TABLE "EventosGallera"
    ADD COLUMN IF NOT EXISTS "VisibleEnPortada" BOOLEAN NOT NULL DEFAULT FALSE;

ALTER TABLE "EventosGallera"
    ADD COLUMN IF NOT EXISTS "CompartirTvEnPortada" BOOLEAN NOT NULL DEFAULT FALSE;

DO $$
BEGIN
    IF EXISTS (
        SELECT 1 FROM pg_constraint
        WHERE conname = 'FK_PagosInscripcion_Galpones_GalponId'
    ) THEN
        ALTER TABLE "PagosInscripcion"
            DROP CONSTRAINT "FK_PagosInscripcion_Galpones_GalponId";
    END IF;
    IF to_regclass('public."PagosInscripcion"') IS NOT NULL THEN
        ALTER TABLE "PagosInscripcion"
            ADD CONSTRAINT "FK_PagosInscripcion_Galpones_GalponId"
            FOREIGN KEY ("GalponId") REFERENCES "Galpones" ("Id") ON DELETE RESTRICT;
    END IF;
END $$;

-- Permite únicamente desvincular UsuarioAfectadoId = NULL durante depuración autorizada (app.depuracion_autorizada = 'on'),
-- preservando el resto de la fila e impidiendo cualquier borrado o alteración de bitácora.
CREATE OR REPLACE FUNCTION fn_bloquear_mutacion_bitacora_plataforma()
RETURNS TRIGGER
LANGUAGE plpgsql
AS $$
BEGIN
    IF current_setting('app.depuracion_autorizada', true) = 'on'
       AND TG_OP = 'UPDATE'
       AND NEW."UsuarioAfectadoId" IS NULL
       AND OLD."UsuarioAfectadoId" IS NOT NULL
       AND NEW."PropietarioId" = OLD."PropietarioId"
       AND NEW."NombreUsuarioPropietario" = OLD."NombreUsuarioPropietario"
       AND NEW."NombreUsuarioAfectado" = OLD."NombreUsuarioAfectado"
       AND NEW."TipoAccion" = OLD."TipoAccion"
       AND NEW."Motivo" = OLD."Motivo"
       AND NEW."Detalle" = OLD."Detalle"
       AND NEW."FechaRegistro" = OLD."FechaRegistro" THEN
        RETURN NEW;
    END IF;

    RAISE EXCEPTION 'Los registros de la bitácora de plataforma son inmutables y no pueden modificarse ni eliminarse.'
        USING ERRCODE = '22000';
END;
$$;
