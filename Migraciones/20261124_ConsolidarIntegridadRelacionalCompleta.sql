-- ============================================================================
-- MIGRACION: Consolidacion de integridad relacional completa entre todas las
-- tablas del sistema, saneamiento definitivo Trabas -> Galpones, FKs de
-- aislamiento multiempresa, FKs de usuarios/auditoria/plataforma, alineacion
-- ON DELETE RESTRICT en tablas inmutables y trazabilidad relacional completa.
-- Totalmente idempotente para bases existentes y nuevas.
-- ============================================================================

-- ----------------------------------------------------------------------------
-- 1. Saneamiento definitivo de la tabla heredada Trabas -> Galpones
-- ----------------------------------------------------------------------------
DO $$
DECLARE
    fk RECORD;
BEGIN
    IF to_regclass('public."Trabas"') IS NOT NULL THEN
        -- Asegurar que ningun registro historico de Trabas falte en Galpones
        INSERT INTO "Galpones" (
            "Id",
            "EmpresaId",
            "EventoId",
            "NombreGalpon",
            "NombreDuenio",
            "DocumentoIdentidad",
            "Telefono",
            "Ciudad",
            "Pais",
            "FotoUrl",
            "Suspendida",
            "MotivoSuspension",
            "FechaSuspension",
            "FechaRegistro"
        )
        SELECT
            t."Id",
            t."EmpresaId",
            t."EventoId",
            COALESCE(t."NombreTraba", ''),
            t."NombreDuenio",
            t."DocumentoIdentidad",
            t."Telefono",
            t."Ciudad",
            t."Pais",
            t."FotoUrl",
            t."Suspendida",
            t."MotivoSuspension",
            t."FechaSuspension",
            t."FechaRegistro"
        FROM "Trabas" t
        WHERE NOT EXISTS (
            SELECT 1 FROM "Galpones" g WHERE g."Id" = t."Id"
        );

        -- Eliminar todas las FKs de cualquier tabla que apunten a Trabas
        FOR fk IN
            SELECT
                c.conrelid::regclass AS tabla_origen,
                c.conname AS nombre_constraint
            FROM pg_constraint c
            WHERE c.contype = 'f'
              AND c.confrelid = 'public."Trabas"'::regclass
        LOOP
            EXECUTE format('ALTER TABLE %s DROP CONSTRAINT IF EXISTS %I', fk.tabla_origen, fk.nombre_constraint);
        END LOOP;
    END IF;
END $$;

-- Eliminar columnas heredadas de Trabas en GallosCombate y PeleasCombate
ALTER TABLE "GallosCombate" DROP COLUMN IF EXISTS "TrabaId";
ALTER TABLE "PeleasCombate" DROP COLUMN IF EXISTS "TrabaGanadoraId";

-- Eliminar tabla heredada Trabas (todos sus registros viven en Galpones)
DROP TABLE IF EXISTS "Trabas";

-- Recrear/garantizar las 4 FKs definitivas hacia Galpones(Id)
DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'FK_AportesApuestas_Galpones_GalponId') THEN
        ALTER TABLE "AportesApuestas"
            ADD CONSTRAINT "FK_AportesApuestas_Galpones_GalponId"
            FOREIGN KEY ("GalponId") REFERENCES "Galpones" ("Id") ON DELETE SET NULL;
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'FK_PactosApuesta_Galpones_GalponRojaId') THEN
        ALTER TABLE "PactosApuesta"
            ADD CONSTRAINT "FK_PactosApuesta_Galpones_GalponRojaId"
            FOREIGN KEY ("GalponRojaId") REFERENCES "Galpones" ("Id") ON DELETE SET NULL;
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'FK_PactosApuesta_Galpones_GalponAzulId') THEN
        ALTER TABLE "PactosApuesta"
            ADD CONSTRAINT "FK_PactosApuesta_Galpones_GalponAzulId"
            FOREIGN KEY ("GalponAzulId") REFERENCES "Galpones" ("Id") ON DELETE SET NULL;
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'FK_ReingresosGallo_Galpones_GalponId') THEN
        ALTER TABLE "ReingresosGallo"
            ADD CONSTRAINT "FK_ReingresosGallo_Galpones_GalponId"
            FOREIGN KEY ("GalponId") REFERENCES "Galpones" ("Id") ON DELETE RESTRICT;
    END IF;
END $$;

-- ----------------------------------------------------------------------------
-- 2. Llaves foraneas multiempresa (EmpresaId -> EmpresasColiseo.Id RESTRICT)
--    en las 14 tablas operativas que aun no tenian constraint en PostgreSQL
-- ----------------------------------------------------------------------------
DO $$
DECLARE
    tabla_nombre TEXT;
    constraint_nombre TEXT;
    tablas TEXT[] := ARRAY[
        'Galpones',
        'GallosCombate',
        'PeleasCombate',
        'DictamenesPelea',
        'VentasTaquilla',
        'AperturasCajaTesoreria',
        'MovimientosTesoreria',
        'CortesCajaTesoreria',
        'BitacoraTesoreria',
        'PactosApuesta',
        'AportesApuestas',
        'EmparejamientosApuestas',
        'RegistrosAuditoria',
        'InvitacionesPersonal'
    ];
BEGIN
    FOREACH tabla_nombre IN ARRAY tablas
    LOOP
        constraint_nombre := format('FK_%s_EmpresasColiseo_EmpresaId', tabla_nombre);
        IF NOT EXISTS (
            SELECT 1
            FROM pg_constraint c
            JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = ANY(c.conkey)
            WHERE c.conrelid = format('public.%I', tabla_nombre)::regclass
              AND c.contype = 'f'
              AND c.confrelid = 'public."EmpresasColiseo"'::regclass
              AND a.attname = 'EmpresaId'
        ) THEN
            EXECUTE format(
                'ALTER TABLE %I ADD CONSTRAINT %I FOREIGN KEY ("EmpresaId") REFERENCES "EmpresasColiseo" ("Id") ON DELETE RESTRICT',
                tabla_nombre,
                constraint_nombre
            );
        END IF;
    END LOOP;
END $$;

-- ----------------------------------------------------------------------------
-- 3. Llaves foraneas faltantes en InvitacionesPersonal, PersonalEvento,
--    Tesoreria, RegistrosAuditoria y BitacoraPlataforma
-- ----------------------------------------------------------------------------
DO $$
BEGIN
    -- InvitacionesPersonal
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint c
        JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = ANY(c.conkey)
        WHERE c.conrelid = 'public."InvitacionesPersonal"'::regclass
          AND c.contype = 'f' AND a.attname = 'UsuarioSistemaId'
    ) THEN
        ALTER TABLE "InvitacionesPersonal"
            ADD CONSTRAINT "FK_InvitacionesPersonal_UsuariosSistema_UsuarioSistemaId"
            FOREIGN KEY ("UsuarioSistemaId") REFERENCES "UsuariosSistema" ("Id") ON DELETE CASCADE;
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint c
        JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = ANY(c.conkey)
        WHERE c.conrelid = 'public."InvitacionesPersonal"'::regclass
          AND c.contype = 'f' AND a.attname = 'EnviadoPorUsuarioId'
    ) THEN
        ALTER TABLE "InvitacionesPersonal"
            ADD CONSTRAINT "FK_InvitacionesPersonal_UsuariosSistema_EnviadoPorUsuarioId"
            FOREIGN KEY ("EnviadoPorUsuarioId") REFERENCES "UsuariosSistema" ("Id") ON DELETE RESTRICT;
    END IF;

    -- PersonalEvento
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint c
        JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = ANY(c.conkey)
        WHERE c.conrelid = 'public."PersonalEvento"'::regclass
          AND c.contype = 'f' AND a.attname = 'RegistradoPorUsuarioId'
    ) THEN
        ALTER TABLE "PersonalEvento"
            ADD CONSTRAINT "FK_PersonalEvento_UsuariosSistema_RegistradoPorUsuarioId"
            FOREIGN KEY ("RegistradoPorUsuarioId") REFERENCES "UsuariosSistema" ("Id") ON DELETE SET NULL;
    END IF;

    -- Tesoreria (todas RESTRICT por compatibilidad con triggers inmutables)
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint c
        JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = ANY(c.conkey)
        WHERE c.conrelid = 'public."AperturasCajaTesoreria"'::regclass
          AND c.contype = 'f' AND a.attname = 'UsuarioResponsableId'
    ) THEN
        ALTER TABLE "AperturasCajaTesoreria"
            ADD CONSTRAINT "FK_AperturasCajaTesoreria_UsuariosSistema_UsuarioResponsableId"
            FOREIGN KEY ("UsuarioResponsableId") REFERENCES "UsuariosSistema" ("Id") ON DELETE RESTRICT;
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint c
        JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = ANY(c.conkey)
        WHERE c.conrelid = 'public."MovimientosTesoreria"'::regclass
          AND c.contype = 'f' AND a.attname = 'UsuarioResponsableId'
    ) THEN
        ALTER TABLE "MovimientosTesoreria"
            ADD CONSTRAINT "FK_MovimientosTesoreria_UsuariosSistema_UsuarioResponsableId"
            FOREIGN KEY ("UsuarioResponsableId") REFERENCES "UsuariosSistema" ("Id") ON DELETE RESTRICT;
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint c
        JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = ANY(c.conkey)
        WHERE c.conrelid = 'public."CortesCajaTesoreria"'::regclass
          AND c.contype = 'f' AND a.attname = 'UsuarioResponsableId'
    ) THEN
        ALTER TABLE "CortesCajaTesoreria"
            ADD CONSTRAINT "FK_CortesCajaTesoreria_UsuariosSistema_UsuarioResponsableId"
            FOREIGN KEY ("UsuarioResponsableId") REFERENCES "UsuariosSistema" ("Id") ON DELETE RESTRICT;
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint c
        JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = ANY(c.conkey)
        WHERE c.conrelid = 'public."BitacoraTesoreria"'::regclass
          AND c.contype = 'f' AND a.attname = 'UsuarioResponsableId'
    ) THEN
        ALTER TABLE "BitacoraTesoreria"
            ADD CONSTRAINT "FK_BitacoraTesoreria_UsuariosSistema_UsuarioResponsableId"
            FOREIGN KEY ("UsuarioResponsableId") REFERENCES "UsuariosSistema" ("Id") ON DELETE RESTRICT;
    END IF;

    -- RegistrosAuditoria
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint c
        JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = ANY(c.conkey)
        WHERE c.conrelid = 'public."RegistrosAuditoria"'::regclass
          AND c.contype = 'f' AND a.attname = 'UsuarioSistemaId'
    ) THEN
        ALTER TABLE "RegistrosAuditoria"
            ADD CONSTRAINT "FK_RegistrosAuditoria_UsuariosSistema_UsuarioSistemaId"
            FOREIGN KEY ("UsuarioSistemaId") REFERENCES "UsuariosSistema" ("Id") ON DELETE RESTRICT;
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint c
        JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = ANY(c.conkey)
        WHERE c.conrelid = 'public."RegistrosAuditoria"'::regclass
          AND c.contype = 'f' AND a.attname = 'EventoId'
    ) THEN
        ALTER TABLE "RegistrosAuditoria"
            ADD CONSTRAINT "FK_RegistrosAuditoria_EventosGallera_EventoId"
            FOREIGN KEY ("EventoId") REFERENCES "EventosGallera" ("Id") ON DELETE SET NULL;
    END IF;

    -- BitacoraPlataforma
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint c
        JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = ANY(c.conkey)
        WHERE c.conrelid = 'public."BitacoraPlataforma"'::regclass
          AND c.contype = 'f' AND a.attname = 'PropietarioId'
    ) THEN
        ALTER TABLE "BitacoraPlataforma"
            ADD CONSTRAINT "FK_BitacoraPlataforma_PropietariosPlataforma_PropietarioId"
            FOREIGN KEY ("PropietarioId") REFERENCES "PropietariosPlataforma" ("Id") ON DELETE RESTRICT;
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint c
        JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = ANY(c.conkey)
        WHERE c.conrelid = 'public."BitacoraPlataforma"'::regclass
          AND c.contype = 'f' AND a.attname = 'UsuarioAfectadoId'
    ) THEN
        ALTER TABLE "BitacoraPlataforma"
            ADD CONSTRAINT "FK_BitacoraPlataforma_UsuariosSistema_UsuarioAfectadoId"
            FOREIGN KEY ("UsuarioAfectadoId") REFERENCES "UsuariosSistema" ("Id") ON DELETE RESTRICT;
    ELSE
        -- Garantizar RESTRICT en BitacoraPlataforma por compatibilidad con el trigger inmutable
        IF EXISTS (
            SELECT 1 FROM pg_constraint
            WHERE conname = 'FK_BitacoraPlataforma_UsuariosSistema_UsuarioAfectadoId'
              AND confdeltype <> 'r'
        ) THEN
            ALTER TABLE "BitacoraPlataforma"
                DROP CONSTRAINT "FK_BitacoraPlataforma_UsuariosSistema_UsuarioAfectadoId";
            ALTER TABLE "BitacoraPlataforma"
                ADD CONSTRAINT "FK_BitacoraPlataforma_UsuariosSistema_UsuarioAfectadoId"
                FOREIGN KEY ("UsuarioAfectadoId") REFERENCES "UsuariosSistema" ("Id") ON DELETE RESTRICT;
        END IF;
    END IF;
END $$;

-- ----------------------------------------------------------------------------
-- 4. Alinear reglas ON DELETE RESTRICT en tablas inmutables de Tesoreria
--    para evitar colisiones con fn_bloquear_mutacion_tesoreria()
-- ----------------------------------------------------------------------------
DO $$
DECLARE
    fk RECORD;
BEGIN
    -- MovimientosTesoreria.EventoId -> RESTRICT
    FOR fk IN
        SELECT c.conname
        FROM pg_constraint c
        JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = ANY(c.conkey)
        WHERE c.conrelid = 'public."MovimientosTesoreria"'::regclass
          AND c.contype = 'f'
          AND a.attname = 'EventoId'
          AND c.confdeltype <> 'r'
    LOOP
        EXECUTE format('ALTER TABLE "MovimientosTesoreria" DROP CONSTRAINT %I', fk.conname);
        ALTER TABLE "MovimientosTesoreria"
            ADD CONSTRAINT "FK_MovimientosTesoreria_EventosGallera_EventoId"
            FOREIGN KEY ("EventoId") REFERENCES "EventosGallera" ("Id") ON DELETE RESTRICT;
    END LOOP;

    -- MovimientosTesoreria.PeleaId -> RESTRICT
    FOR fk IN
        SELECT c.conname
        FROM pg_constraint c
        JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = ANY(c.conkey)
        WHERE c.conrelid = 'public."MovimientosTesoreria"'::regclass
          AND c.contype = 'f'
          AND a.attname = 'PeleaId'
          AND c.confdeltype <> 'r'
    LOOP
        EXECUTE format('ALTER TABLE "MovimientosTesoreria" DROP CONSTRAINT %I', fk.conname);
        ALTER TABLE "MovimientosTesoreria"
            ADD CONSTRAINT "FK_MovimientosTesoreria_PeleasCombate_PeleaId"
            FOREIGN KEY ("PeleaId") REFERENCES "PeleasCombate" ("Id") ON DELETE RESTRICT;
    END LOOP;

    -- CortesCajaTesoreria.EventoId -> RESTRICT
    FOR fk IN
        SELECT c.conname
        FROM pg_constraint c
        JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = ANY(c.conkey)
        WHERE c.conrelid = 'public."CortesCajaTesoreria"'::regclass
          AND c.contype = 'f'
          AND a.attname = 'EventoId'
          AND c.confdeltype <> 'r'
    LOOP
        EXECUTE format('ALTER TABLE "CortesCajaTesoreria" DROP CONSTRAINT %I', fk.conname);
        ALTER TABLE "CortesCajaTesoreria"
            ADD CONSTRAINT "FK_CortesCajaTesoreria_EventosGallera_EventoId"
            FOREIGN KEY ("EventoId") REFERENCES "EventosGallera" ("Id") ON DELETE RESTRICT;
    END LOOP;
END $$;

-- ----------------------------------------------------------------------------
-- 5. Nuevas columnas relacionales de negocio (nullable para compatibilidad)
-- ----------------------------------------------------------------------------
ALTER TABLE "VentasTaquilla"
    ADD COLUMN IF NOT EXISTS "UsuarioTaquilleroId" INTEGER NULL;

ALTER TABLE "PactosApuesta"
    ADD COLUMN IF NOT EXISTS "VentanaApuestasId" INTEGER NULL;
ALTER TABLE "PactosApuesta"
    ADD COLUMN IF NOT EXISTS "UsuarioAnulacionId" INTEGER NULL;

ALTER TABLE "AportesApuestas"
    ADD COLUMN IF NOT EXISTS "VentanaApuestasId" INTEGER NULL;
ALTER TABLE "AportesApuestas"
    ADD COLUMN IF NOT EXISTS "UsuarioReembolsoAnticipadoId" INTEGER NULL;

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'FK_VentasTaquilla_UsuariosSistema_UsuarioTaquilleroId') THEN
        ALTER TABLE "VentasTaquilla"
            ADD CONSTRAINT "FK_VentasTaquilla_UsuariosSistema_UsuarioTaquilleroId"
            FOREIGN KEY ("UsuarioTaquilleroId") REFERENCES "UsuariosSistema" ("Id") ON DELETE SET NULL;
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'FK_PactosApuesta_VentanasApuestasPelea_VentanaApuestasId') THEN
        ALTER TABLE "PactosApuesta"
            ADD CONSTRAINT "FK_PactosApuesta_VentanasApuestasPelea_VentanaApuestasId"
            FOREIGN KEY ("VentanaApuestasId") REFERENCES "VentanasApuestasPelea" ("Id") ON DELETE SET NULL;
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'FK_PactosApuesta_UsuariosSistema_UsuarioAnulacionId') THEN
        ALTER TABLE "PactosApuesta"
            ADD CONSTRAINT "FK_PactosApuesta_UsuariosSistema_UsuarioAnulacionId"
            FOREIGN KEY ("UsuarioAnulacionId") REFERENCES "UsuariosSistema" ("Id") ON DELETE SET NULL;
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'FK_AportesApuestas_VentanasApuestasPelea_VentanaApuestasId') THEN
        ALTER TABLE "AportesApuestas"
            ADD CONSTRAINT "FK_AportesApuestas_VentanasApuestasPelea_VentanaApuestasId"
            FOREIGN KEY ("VentanaApuestasId") REFERENCES "VentanasApuestasPelea" ("Id") ON DELETE SET NULL;
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'FK_AportesApuestas_UsuariosSistema_UsuarioReembolsoAnticipadoId') THEN
        ALTER TABLE "AportesApuestas"
            ADD CONSTRAINT "FK_AportesApuestas_UsuariosSistema_UsuarioReembolsoAnticipadoId"
            FOREIGN KEY ("UsuarioReembolsoAnticipadoId") REFERENCES "UsuariosSistema" ("Id") ON DELETE SET NULL;
    END IF;
END $$;

-- ----------------------------------------------------------------------------
-- 6. Indices de apoyo para las nuevas llaves foraneas
-- ----------------------------------------------------------------------------
CREATE INDEX IF NOT EXISTS "IX_VentasTaquilla_UsuarioTaquilleroId"
    ON "VentasTaquilla" ("UsuarioTaquilleroId")
    WHERE "UsuarioTaquilleroId" IS NOT NULL;

CREATE INDEX IF NOT EXISTS "IX_PactosApuesta_VentanaApuestasId"
    ON "PactosApuesta" ("VentanaApuestasId")
    WHERE "VentanaApuestasId" IS NOT NULL;

CREATE INDEX IF NOT EXISTS "IX_AportesApuestas_VentanaApuestasId"
    ON "AportesApuestas" ("VentanaApuestasId")
    WHERE "VentanaApuestasId" IS NOT NULL;

CREATE INDEX IF NOT EXISTS "IX_RegistrosAuditoria_UsuarioSistemaId"
    ON "RegistrosAuditoria" ("UsuarioSistemaId");

CREATE INDEX IF NOT EXISTS "IX_BitacoraPlataforma_PropietarioId"
    ON "BitacoraPlataforma" ("PropietarioId");

-- ----------------------------------------------------------------------------
-- 7. Blindaje de inmutabilidad en BitacoraPlataforma (append-only)
-- ----------------------------------------------------------------------------
CREATE OR REPLACE FUNCTION fn_bloquear_mutacion_bitacora_plataforma()
RETURNS TRIGGER
LANGUAGE plpgsql
AS $$
BEGIN
    RAISE EXCEPTION 'Los registros de la bitácora de plataforma son inmutables y no pueden modificarse ni eliminarse.'
        USING ERRCODE = '22000';
END;
$$;

DROP TRIGGER IF EXISTS trg_inmutable_bitacora_plataforma ON "BitacoraPlataforma";
CREATE TRIGGER trg_inmutable_bitacora_plataforma
    BEFORE UPDATE OR DELETE ON "BitacoraPlataforma"
    FOR EACH ROW
    EXECUTE FUNCTION fn_bloquear_mutacion_bitacora_plataforma();
