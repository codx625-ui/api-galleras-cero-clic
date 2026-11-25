-- ============================================================================
-- MIGRACION: Correcciones integrales de auditoria de produccion
-- 1. Ajusta CHECK y columnas de VentanasApuestasPelea (DuracionSegundos = 0 o 60..600)
-- 2. Extiende indices parciales de VentanasApuestasPelea a estados Abierta (1) y CuentaRegresivaCierre (5)
-- 3. Asegura columnas de suspension en Galpones
-- 4. Agrega FK faltante PeleasCombate.GalloGanadorId
-- 5. Agrega indices unicos de DictamenesPelea (PeleaId, JuezUsuarioId) y GallosCombate (EventoId, UPPER(NumeroAnillo))
-- 6. Corrige separacion DueniosEmpresa (Rol=15) vs PersonalEvento
-- 7. Protege RegistrosAuditoria contra eliminaciones y modificaciones indebidas
-- ============================================================================

-- 1. VentanasApuestasPelea: columnas y CHECK compatibles con ventanas sin limite (0) y cuenta regresiva (60..600)
ALTER TABLE "VentanasApuestasPelea"
    ALTER COLUMN "FechaFinProgramadaUtc" DROP NOT NULL;

ALTER TABLE "VentanasApuestasPelea"
    ADD COLUMN IF NOT EXISTS "FechaInicioCuentaRegresivaUtc" TIMESTAMPTZ NULL;

ALTER TABLE "VentanasApuestasPelea"
    ADD COLUMN IF NOT EXISTS "NombreUsuarioCuentaRegresiva" VARCHAR(100) NULL;

ALTER TABLE "VentanasApuestasPelea"
    DROP CONSTRAINT IF EXISTS "CK_VentanasApuestasPelea_Duracion";

ALTER TABLE "VentanasApuestasPelea"
    ADD CONSTRAINT "CK_VentanasApuestasPelea_Duracion"
    CHECK ("DuracionSegundos" = 0 OR "DuracionSegundos" BETWEEN 60 AND 600);

-- 2. Indices parciales de VentanasApuestasPelea cubriendo Abierta (1) y CuentaRegresivaCierre (5)
DROP INDEX IF EXISTS "IX_VentanasApuestasPelea_Estado_FechaFin";
CREATE INDEX IF NOT EXISTS "IX_VentanasApuestasPelea_Estado_FechaFin"
    ON "VentanasApuestasPelea" ("Estado", "FechaFinProgramadaUtc")
    WHERE "Estado" IN (1, 5);

DO $$
BEGIN
    DROP INDEX IF EXISTS "IX_VentanasApuestasPelea_Evento_UnaAbierta";
    DROP INDEX IF EXISTS "IX_VentanasApuestasPelea_EventoId";
    CREATE UNIQUE INDEX IF NOT EXISTS "IX_VentanasApuestasPelea_EventoId"
        ON "VentanasApuestasPelea" ("EventoId")
        WHERE "Estado" IN (1, 5);
EXCEPTION WHEN unique_violation THEN
    RAISE NOTICE 'No se recreo el indice unico de VentanasApuestasPelea: existen multiples ventanas activas previas.';
END $$;

-- 3. Columnas de suspension en Galpones
ALTER TABLE "Galpones"
    ADD COLUMN IF NOT EXISTS "Suspendida" BOOLEAN NOT NULL DEFAULT FALSE;
ALTER TABLE "Galpones"
    ADD COLUMN IF NOT EXISTS "MotivoSuspension" VARCHAR(300) NULL;
ALTER TABLE "Galpones"
    ADD COLUMN IF NOT EXISTS "FechaSuspension" TIMESTAMPTZ NULL;

-- 4. FK faltante en PeleasCombate.GalloGanadorId
DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1
        FROM pg_constraint c
        JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = ANY(c.conkey)
        WHERE c.conrelid = 'public."PeleasCombate"'::regclass
          AND c.contype = 'f'
          AND a.attname = 'GalloGanadorId'
    ) THEN
        UPDATE "PeleasCombate" p
        SET "GalloGanadorId" = NULL
        WHERE p."GalloGanadorId" IS NOT NULL
          AND NOT EXISTS (SELECT 1 FROM "GallosCombate" g WHERE g."Id" = p."GalloGanadorId");

        ALTER TABLE "PeleasCombate"
            ADD CONSTRAINT "FK_PeleasCombate_GallosCombate_GalloGanadorId"
            FOREIGN KEY ("GalloGanadorId") REFERENCES "GallosCombate" ("Id") ON DELETE SET NULL;
    END IF;
END $$;

-- 5. Indice unico de voto por juez en DictamenesPelea y anillo unico por evento
DO $$
BEGIN
    CREATE UNIQUE INDEX IF NOT EXISTS "IX_DictamenesPelea_PeleaId_JuezUsuarioId"
        ON "DictamenesPelea" ("PeleaId", "JuezUsuarioId");
EXCEPTION WHEN unique_violation THEN
    RAISE NOTICE 'No se creo el indice unico de DictamenesPelea: existen votos duplicados previos.';
END $$;

DO $$
BEGIN
    CREATE UNIQUE INDEX IF NOT EXISTS "IX_GallosCombate_EventoId_NumeroAnillo_Upper"
        ON "GallosCombate" ("EventoId", UPPER("NumeroAnillo"));
EXCEPTION WHEN unique_violation THEN
    RAISE NOTICE 'No se creo el indice unico funcional de NumeroAnillo: existen anillos duplicados previos.';
END $$;

-- 6. Reparar separacion DueniosEmpresa (Rol = 15) vs PersonalEvento
INSERT INTO "DueniosEmpresa" (
    "EmpresaId",
    "UsuarioSistemaId",
    "NombreUsuario",
    "NombreCompleto",
    "CorreoElectronico",
    "DocumentoIdentidad",
    "Telefono",
    "ClerkUsuarioId",
    "ProveedorAutenticacion",
    "FotoPerfilUrl",
    "Activo",
    "FechaRegistro",
    "UltimoAcceso"
)
SELECT
    u."EmpresaId",
    u."Id",
    u."NombreUsuario",
    u."NombreCompleto",
    u."CorreoElectronico",
    u."DocumentoIdentidad",
    u."Telefono",
    u."ClerkUsuarioId",
    u."ProveedorAutenticacion",
    u."FotoPerfilUrl",
    u."Activo",
    COALESCE(u."FechaCreacion", NOW()),
    u."UltimoAcceso"
FROM "UsuariosSistema" u
WHERE u."Rol" = 15
ON CONFLICT ("UsuarioSistemaId") DO NOTHING;

DELETE FROM "PersonalEvento" p
USING "UsuariosSistema" u
WHERE p."UsuarioSistemaId" = u."Id"
  AND u."Rol" IN (15, 13, 16);

-- 7. Inmutabilidad en RegistrosAuditoria (impide DELETE y UPDATE, salvo ON DELETE SET NULL en EventoId)
CREATE OR REPLACE FUNCTION fn_bloquear_mutacion_auditoria()
RETURNS TRIGGER
LANGUAGE plpgsql
AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'Los registros de auditoria son inmutables y no pueden eliminarse.'
            USING ERRCODE = '22000';
    END IF;

    IF TG_OP = 'UPDATE' THEN
        IF NEW."EventoId" IS NULL AND OLD."EventoId" IS NOT NULL
           AND NEW."EmpresaId" = OLD."EmpresaId"
           AND NEW."UsuarioSistemaId" = OLD."UsuarioSistemaId"
           AND NEW."Modulo" = OLD."Modulo"
           AND NEW."Accion" = OLD."Accion"
           AND NEW."MontoRegistradoSoles" = OLD."MontoRegistradoSoles" THEN
            RETURN NEW;
        END IF;

        RAISE EXCEPTION 'Los registros de auditoria son inmutables y no pueden modificarse.'
            USING ERRCODE = '22000';
    END IF;

    RETURN NEW;
END;
$$;

DROP TRIGGER IF EXISTS trg_inmutable_registros_auditoria ON "RegistrosAuditoria";
CREATE TRIGGER trg_inmutable_registros_auditoria
    BEFORE UPDATE OR DELETE ON "RegistrosAuditoria"
    FOR EACH ROW
    EXECUTE FUNCTION fn_bloquear_mutacion_auditoria();
