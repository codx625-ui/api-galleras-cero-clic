-- Migración idempotente para módulo independiente e inmutable (append-only) de Tesorería.

CREATE TABLE IF NOT EXISTS "AperturasCajaTesoreria" (
    "Id" SERIAL PRIMARY KEY,
    "EmpresaId" INTEGER NOT NULL DEFAULT 1,
    "EventoId" INTEGER NOT NULL REFERENCES "EventosGallera" ("Id") ON DELETE RESTRICT,
    "FondoInicialEfectivoSoles" NUMERIC(18, 2) NOT NULL DEFAULT 0.00,
    "Observaciones" VARCHAR(300),
    "UsuarioResponsableId" INTEGER NOT NULL,
    "NombreUsuarioResponsable" VARCHAR(50) NOT NULL,
    "NombreCompletoResponsable" VARCHAR(120) NOT NULL,
    "RolResponsable" VARCHAR(40) NOT NULL,
    "FechaApertura" TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    "ClaveIdempotencia" VARCHAR(64)
);

CREATE INDEX IF NOT EXISTS "IX_AperturasCajaTesoreria_EmpresaId_EventoId"
    ON "AperturasCajaTesoreria" ("EmpresaId", "EventoId");

CREATE INDEX IF NOT EXISTS "IX_AperturasCajaTesoreria_EventoId_FechaApertura"
    ON "AperturasCajaTesoreria" ("EventoId", "FechaApertura");

CREATE UNIQUE INDEX IF NOT EXISTS "IX_AperturasCajaTesoreria_EventoId_ClaveIdempotencia"
    ON "AperturasCajaTesoreria" ("EventoId", "ClaveIdempotencia")
    WHERE "ClaveIdempotencia" IS NOT NULL;

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'CK_AperturasCajaTesoreria_FondoNoNegativo') THEN
        ALTER TABLE "AperturasCajaTesoreria"
            ADD CONSTRAINT "CK_AperturasCajaTesoreria_FondoNoNegativo"
            CHECK ("FondoInicialEfectivoSoles" >= 0);
    END IF;
END $$;

-- Extensión compatible hacia atrás de MovimientosTesoreria para cadena append-only.
ALTER TABLE "MovimientosTesoreria"
    ADD COLUMN IF NOT EXISTS "Naturaleza" INTEGER NOT NULL DEFAULT 1;

ALTER TABLE "MovimientosTesoreria"
    ADD COLUMN IF NOT EXISTS "MovimientoOrigenId" INTEGER REFERENCES "MovimientosTesoreria" ("Id") ON DELETE RESTRICT;

ALTER TABLE "MovimientosTesoreria"
    ADD COLUMN IF NOT EXISTS "AperturaCajaId" INTEGER REFERENCES "AperturasCajaTesoreria" ("Id") ON DELETE RESTRICT;

ALTER TABLE "MovimientosTesoreria"
    ADD COLUMN IF NOT EXISTS "MotivoAjuste" VARCHAR(300);

ALTER TABLE "MovimientosTesoreria"
    ADD COLUMN IF NOT EXISTS "UsuarioResponsableId" INTEGER;

ALTER TABLE "MovimientosTesoreria"
    ADD COLUMN IF NOT EXISTS "RolResponsable" VARCHAR(40);

CREATE UNIQUE INDEX IF NOT EXISTS "IX_MovimientosTesoreria_MovimientoOrigenId_Unico"
    ON "MovimientosTesoreria" ("MovimientoOrigenId")
    WHERE "MovimientoOrigenId" IS NOT NULL AND "Naturaleza" IN (2, 3);

CREATE INDEX IF NOT EXISTS "IX_MovimientosTesoreria_EventoId_Naturaleza"
    ON "MovimientosTesoreria" ("EventoId", "Naturaleza");

CREATE INDEX IF NOT EXISTS "IX_MovimientosTesoreria_AperturaCajaId"
    ON "MovimientosTesoreria" ("AperturaCajaId")
    WHERE "AperturaCajaId" IS NOT NULL;

-- Extensión compatible hacia atrás de CortesCajaTesoreria.
ALTER TABLE "CortesCajaTesoreria"
    ADD COLUMN IF NOT EXISTS "TipoCorte" INTEGER NOT NULL DEFAULT 1;

ALTER TABLE "CortesCajaTesoreria"
    ADD COLUMN IF NOT EXISTS "AperturaCajaId" INTEGER REFERENCES "AperturasCajaTesoreria" ("Id") ON DELETE RESTRICT;

ALTER TABLE "CortesCajaTesoreria"
    ADD COLUMN IF NOT EXISTS "CorteOrigenId" INTEGER REFERENCES "CortesCajaTesoreria" ("Id") ON DELETE RESTRICT;

ALTER TABLE "CortesCajaTesoreria"
    ADD COLUMN IF NOT EXISTS "IngresosEfectivoPeriodoSoles" NUMERIC(18, 2) NOT NULL DEFAULT 0.00;

ALTER TABLE "CortesCajaTesoreria"
    ADD COLUMN IF NOT EXISTS "EgresosEfectivoPeriodoSoles" NUMERIC(18, 2) NOT NULL DEFAULT 0.00;

ALTER TABLE "CortesCajaTesoreria"
    ADD COLUMN IF NOT EXISTS "TotalDigitalPeriodoSoles" NUMERIC(18, 2) NOT NULL DEFAULT 0.00;

ALTER TABLE "CortesCajaTesoreria"
    ADD COLUMN IF NOT EXISTS "CantidadMovimientosPeriodo" INTEGER NOT NULL DEFAULT 0;

ALTER TABLE "CortesCajaTesoreria"
    ADD COLUMN IF NOT EXISTS "DesgloseMetodosJson" TEXT;

ALTER TABLE "CortesCajaTesoreria"
    ADD COLUMN IF NOT EXISTS "DesgloseDenominacionesJson" TEXT;

ALTER TABLE "CortesCajaTesoreria"
    ADD COLUMN IF NOT EXISTS "UsuarioResponsableId" INTEGER;

ALTER TABLE "CortesCajaTesoreria"
    ADD COLUMN IF NOT EXISTS "RolResponsable" VARCHAR(40);

ALTER TABLE "CortesCajaTesoreria"
    ADD COLUMN IF NOT EXISTS "ClaveIdempotencia" VARCHAR(64);

CREATE INDEX IF NOT EXISTS "IX_CortesCajaTesoreria_AperturaCajaId"
    ON "CortesCajaTesoreria" ("AperturaCajaId")
    WHERE "AperturaCajaId" IS NOT NULL;

CREATE INDEX IF NOT EXISTS "IX_CortesCajaTesoreria_CorteOrigenId"
    ON "CortesCajaTesoreria" ("CorteOrigenId")
    WHERE "CorteOrigenId" IS NOT NULL;

CREATE UNIQUE INDEX IF NOT EXISTS "IX_CortesCajaTesoreria_EventoId_ClaveIdempotencia"
    ON "CortesCajaTesoreria" ("EventoId", "ClaveIdempotencia")
    WHERE "ClaveIdempotencia" IS NOT NULL;

-- Bitácora inmutable y permanente de todas las acciones de Tesorería.
CREATE TABLE IF NOT EXISTS "BitacoraTesoreria" (
    "Id" BIGSERIAL PRIMARY KEY,
    "EmpresaId" INTEGER NOT NULL DEFAULT 1,
    "EventoId" INTEGER NOT NULL REFERENCES "EventosGallera" ("Id") ON DELETE RESTRICT,
    "AperturaCajaId" INTEGER REFERENCES "AperturasCajaTesoreria" ("Id") ON DELETE RESTRICT,
    "TipoAccion" VARCHAR(40) NOT NULL,
    "EntidadAfectada" VARCHAR(40) NOT NULL,
    "EntidadId" INTEGER NOT NULL,
    "EntidadOrigenId" INTEGER,
    "MontoSoles" NUMERIC(18, 2) NOT NULL DEFAULT 0.00,
    "MetodoPago" VARCHAR(50),
    "Detalle" VARCHAR(600) NOT NULL,
    "UsuarioResponsableId" INTEGER NOT NULL,
    "NombreUsuarioResponsable" VARCHAR(50) NOT NULL,
    "NombreCompletoResponsable" VARCHAR(120) NOT NULL,
    "RolResponsable" VARCHAR(40) NOT NULL,
    "FechaRegistro" TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE INDEX IF NOT EXISTS "IX_BitacoraTesoreria_EmpresaId_EventoId_FechaRegistro"
    ON "BitacoraTesoreria" ("EmpresaId", "EventoId", "FechaRegistro");

CREATE INDEX IF NOT EXISTS "IX_BitacoraTesoreria_EventoId_TipoAccion_FechaRegistro"
    ON "BitacoraTesoreria" ("EventoId", "TipoAccion", "FechaRegistro");

-- Blindaje de inmutabilidad en motor PostgreSQL: impide borrar o sobrescribir registros de Tesorería.
CREATE OR REPLACE FUNCTION fn_bloquear_mutacion_tesoreria()
RETURNS TRIGGER
LANGUAGE plpgsql
AS $$
BEGIN
    RAISE EXCEPTION 'Los registros de tesorería son inmutables y no pueden modificarse ni eliminarse.'
        USING ERRCODE = '22000';
END;
$$;

DROP TRIGGER IF EXISTS trg_inmutable_aperturas_caja_tesoreria ON "AperturasCajaTesoreria";
CREATE TRIGGER trg_inmutable_aperturas_caja_tesoreria
    BEFORE UPDATE OR DELETE ON "AperturasCajaTesoreria"
    FOR EACH ROW
    EXECUTE FUNCTION fn_bloquear_mutacion_tesoreria();

DROP TRIGGER IF EXISTS trg_inmutable_movimientos_tesoreria ON "MovimientosTesoreria";
CREATE TRIGGER trg_inmutable_movimientos_tesoreria
    BEFORE UPDATE OR DELETE ON "MovimientosTesoreria"
    FOR EACH ROW
    EXECUTE FUNCTION fn_bloquear_mutacion_tesoreria();

DROP TRIGGER IF EXISTS trg_inmutable_cortes_caja_tesoreria ON "CortesCajaTesoreria";
CREATE TRIGGER trg_inmutable_cortes_caja_tesoreria
    BEFORE UPDATE OR DELETE ON "CortesCajaTesoreria"
    FOR EACH ROW
    EXECUTE FUNCTION fn_bloquear_mutacion_tesoreria();

DROP TRIGGER IF EXISTS trg_inmutable_bitacora_tesoreria ON "BitacoraTesoreria";
CREATE TRIGGER trg_inmutable_bitacora_tesoreria
    BEFORE UPDATE OR DELETE ON "BitacoraTesoreria"
    FOR EACH ROW
    EXECUTE FUNCTION fn_bloquear_mutacion_tesoreria();
