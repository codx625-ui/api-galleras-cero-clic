-- ============================================================================
-- MIGRACION: Ventanas cronometradas de apuestas (5-10 min), reingresos de
-- gallos para nueva participacion y conexion relacional completa entre tablas.
-- ============================================================================

-- 1. Configuracion de ventana de apuestas en EventosGallera
ALTER TABLE "EventosGallera"
    ADD COLUMN IF NOT EXISTS "DuracionVentanaApuestasSegundos" INTEGER NOT NULL DEFAULT 300;
ALTER TABLE "EventosGallera"
    ADD COLUMN IF NOT EXISTS "AbrirVentanaApuestasAlIniciar" BOOLEAN NOT NULL DEFAULT TRUE;

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'CK_EventosGallera_DuracionVentanaApuestas'
    ) THEN
        ALTER TABLE "EventosGallera"
            ADD CONSTRAINT "CK_EventosGallera_DuracionVentanaApuestas"
            CHECK ("DuracionVentanaApuestasSegundos" BETWEEN 300 AND 600);
    END IF;
END $$;

-- 2. Cupo de participaciones autorizadas en GallosCombate (por defecto 1 pelea)
ALTER TABLE "GallosCombate"
    ADD COLUMN IF NOT EXISTS "ParticipacionesPermitidas" INTEGER NOT NULL DEFAULT 1;

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'CK_GallosCombate_ParticipacionesPermitidas'
    ) THEN
        ALTER TABLE "GallosCombate"
            ADD CONSTRAINT "CK_GallosCombate_ParticipacionesPermitidas"
            CHECK ("ParticipacionesPermitidas" >= 1);
    END IF;
END $$;

-- 3. Tabla de ventanas cronometradas de apuestas por pelea
CREATE TABLE IF NOT EXISTS "VentanasApuestasPelea" (
    "Id" SERIAL PRIMARY KEY,
    "EmpresaId" INTEGER NOT NULL DEFAULT 1 REFERENCES "EmpresasColiseo" ("Id") ON DELETE RESTRICT,
    "EventoId" INTEGER NOT NULL REFERENCES "EventosGallera" ("Id") ON DELETE CASCADE,
    "PeleaId" INTEGER NOT NULL REFERENCES "PeleasCombate" ("Id") ON DELETE CASCADE,
    "Estado" INTEGER NOT NULL DEFAULT 1, -- 1: Abierta, 2: CerradaPorTiempo, 3: CerradaManual, 4: CerradaPorInicioPelea, 5: CuentaRegresivaCierre
    "DuracionSegundos" INTEGER NOT NULL DEFAULT 0,
    "FechaInicioUtc" TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    "FechaInicioCuentaRegresivaUtc" TIMESTAMPTZ NULL,
    "FechaFinProgramadaUtc" TIMESTAMPTZ NULL,
    "FechaCierreRealUtc" TIMESTAMPTZ NULL,
    "UsuarioAperturaId" INTEGER NULL REFERENCES "UsuariosSistema" ("Id") ON DELETE SET NULL,
    "NombreUsuarioApertura" VARCHAR(100) NOT NULL,
    "NombreUsuarioCuentaRegresiva" VARCHAR(100) NULL,
    "UsuarioCierreId" INTEGER NULL REFERENCES "UsuariosSistema" ("Id") ON DELETE SET NULL,
    "NombreUsuarioCierre" VARCHAR(100) NULL,
    "MotivoCierre" VARCHAR(250) NULL
);

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'CK_VentanasApuestasPelea_Duracion'
    ) THEN
        ALTER TABLE "VentanasApuestasPelea"
            ADD CONSTRAINT "CK_VentanasApuestasPelea_Duracion"
            CHECK ("DuracionSegundos" = 0 OR "DuracionSegundos" BETWEEN 60 AND 600);
    END IF;
END $$;

CREATE INDEX IF NOT EXISTS "IX_VentanasApuestasPelea_EmpresaId_EventoId"
    ON "VentanasApuestasPelea" ("EmpresaId", "EventoId");
CREATE INDEX IF NOT EXISTS "IX_VentanasApuestasPelea_EventoId_PeleaId_FechaInicio"
    ON "VentanasApuestasPelea" ("EventoId", "PeleaId", "FechaInicioUtc");
CREATE INDEX IF NOT EXISTS "IX_VentanasApuestasPelea_Estado_FechaFin"
    ON "VentanasApuestasPelea" ("Estado", "FechaFinProgramadaUtc")
    WHERE "Estado" IN (1, 5);
CREATE UNIQUE INDEX IF NOT EXISTS "IX_VentanasApuestasPelea_Evento_UnaAbierta"
    ON "VentanasApuestasPelea" ("EventoId")
    WHERE "Estado" IN (1, 5);

-- 0. Sincronización segura de renombrado Trabas -> Galpones en bases de datos heredadas
DO $$
BEGIN
    IF to_regclass('"Galpones"') IS NULL AND to_regclass('"Trabas"') IS NOT NULL THEN
        ALTER TABLE "Trabas" RENAME TO "Galpones";
    END IF;

    IF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_name = 'Galpones' AND column_name = 'NombreTraba')
       AND NOT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_name = 'Galpones' AND column_name = 'NombreGalpon') THEN
        ALTER TABLE "Galpones" RENAME COLUMN "NombreTraba" TO "NombreGalpon";
    END IF;

    IF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_name = 'GallosCombate' AND column_name = 'TrabaId')
       AND NOT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_name = 'GallosCombate' AND column_name = 'GalponId') THEN
        ALTER TABLE "GallosCombate" RENAME COLUMN "TrabaId" TO "GalponId";
    END IF;

    IF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_name = 'PeleasCombate' AND column_name = 'TrabaGanadoraId')
       AND NOT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_name = 'PeleasCombate' AND column_name = 'GalponGanadoraId') THEN
        ALTER TABLE "PeleasCombate" RENAME COLUMN "TrabaGanadoraId" TO "GalponGanadoraId";
    END IF;

    IF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_name = 'ReingresosGallo' AND column_name = 'TrabaId')
       AND NOT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_name = 'ReingresosGallo' AND column_name = 'GalponId') THEN
        ALTER TABLE "ReingresosGallo" RENAME COLUMN "TrabaId" TO "GalponId";
    END IF;

    IF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_name = 'PactosApuesta' AND column_name = 'TrabaRojaId')
       AND NOT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_name = 'PactosApuesta' AND column_name = 'GalponRojaId') THEN
        ALTER TABLE "PactosApuesta" RENAME COLUMN "TrabaRojaId" TO "GalponRojaId";
    END IF;

    IF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_name = 'PactosApuesta' AND column_name = 'TrabaAzulId')
       AND NOT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_name = 'PactosApuesta' AND column_name = 'GalponAzulId') THEN
        ALTER TABLE "PactosApuesta" RENAME COLUMN "TrabaAzulId" TO "GalponAzulId";
    END IF;

    IF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_name = 'AportesApuestas' AND column_name = 'TrabaId')
       AND NOT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_name = 'AportesApuestas' AND column_name = 'GalponId') THEN
        ALTER TABLE "AportesApuestas" RENAME COLUMN "TrabaId" TO "GalponId";
    END IF;
END $$;

-- 4. Tabla de autorizaciones formales de reingreso / nueva participacion de gallos
CREATE TABLE IF NOT EXISTS "ReingresosGallo" (
    "Id" SERIAL PRIMARY KEY,
    "EmpresaId" INTEGER NOT NULL DEFAULT 1 REFERENCES "EmpresasColiseo" ("Id") ON DELETE RESTRICT,
    "EventoId" INTEGER NOT NULL REFERENCES "EventosGallera" ("Id") ON DELETE CASCADE,
    "GalloId" INTEGER NOT NULL REFERENCES "GallosCombate" ("Id") ON DELETE CASCADE,
    "GalponId" INTEGER NOT NULL REFERENCES "Galpones" ("Id") ON DELETE RESTRICT,
    "NumeroParticipacionAutorizada" INTEGER NOT NULL,
    "PesoVerificadoGramos" NUMERIC(8, 2) NOT NULL,
    "EstadoSanitarioVerificado" INTEGER NOT NULL DEFAULT 1, -- 1: Aprobado
    "Motivo" VARCHAR(300) NOT NULL,
    "UsuarioAutorizadorId" INTEGER NULL REFERENCES "UsuariosSistema" ("Id") ON DELETE SET NULL,
    "NombreUsuarioAutorizador" VARCHAR(100) NOT NULL,
    "FechaAutorizacionUtc" TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'CK_ReingresosGallo_ParticipacionMinima'
    ) THEN
        ALTER TABLE "ReingresosGallo"
            ADD CONSTRAINT "CK_ReingresosGallo_ParticipacionMinima"
            CHECK ("NumeroParticipacionAutorizada" >= 2);
    END IF;
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'CK_ReingresosGallo_SanitarioAprobado'
    ) THEN
        ALTER TABLE "ReingresosGallo"
            ADD CONSTRAINT "CK_ReingresosGallo_SanitarioAprobado"
            CHECK ("EstadoSanitarioVerificado" = 1);
    END IF;
END $$;

CREATE INDEX IF NOT EXISTS "IX_ReingresosGallo_EmpresaId_EventoId"
    ON "ReingresosGallo" ("EmpresaId", "EventoId");
CREATE UNIQUE INDEX IF NOT EXISTS "IX_ReingresosGallo_GalloId_NumeroParticipacion"
    ON "ReingresosGallo" ("GalloId", "NumeroParticipacionAutorizada");

-- 5. Conexion relacional completa de PactosApuesta con Galpones, GallosCombate y UsuariosSistema
ALTER TABLE "PactosApuesta"
    ADD COLUMN IF NOT EXISTS "CategoriaApuesta" INTEGER NOT NULL DEFAULT 1; -- 1: VentanaPublica, 2: PactoDuenios
ALTER TABLE "PactosApuesta"
    ADD COLUMN IF NOT EXISTS "GalponRojaId" INTEGER NULL REFERENCES "Galpones" ("Id") ON DELETE SET NULL;
ALTER TABLE "PactosApuesta"
    ADD COLUMN IF NOT EXISTS "GalponAzulId" INTEGER NULL REFERENCES "Galpones" ("Id") ON DELETE SET NULL;
ALTER TABLE "PactosApuesta"
    ADD COLUMN IF NOT EXISTS "GalloRojoId" INTEGER NULL REFERENCES "GallosCombate" ("Id") ON DELETE SET NULL;
ALTER TABLE "PactosApuesta"
    ADD COLUMN IF NOT EXISTS "GalloAzulId" INTEGER NULL REFERENCES "GallosCombate" ("Id") ON DELETE SET NULL;
ALTER TABLE "PactosApuesta"
    ADD COLUMN IF NOT EXISTS "UsuarioOperadorId" INTEGER NULL REFERENCES "UsuariosSistema" ("Id") ON DELETE SET NULL;

CREATE INDEX IF NOT EXISTS "IX_PactosApuesta_EventoId_Estado_Categoria"
    ON "PactosApuesta" ("EventoId", "Estado", "CategoriaApuesta");

-- 6. Conexion relacional completa de AportesApuestas con Galpones, VentasTaquilla y UsuariosSistema
ALTER TABLE "AportesApuestas"
    ADD COLUMN IF NOT EXISTS "CategoriaApuesta" INTEGER NOT NULL DEFAULT 1; -- 1: VentanaPublica, 2: PactoDuenios
ALTER TABLE "AportesApuestas"
    ADD COLUMN IF NOT EXISTS "GalponId" INTEGER NULL REFERENCES "Galpones" ("Id") ON DELETE SET NULL;
ALTER TABLE "AportesApuestas"
    ADD COLUMN IF NOT EXISTS "VentaTaquillaId" INTEGER NULL REFERENCES "VentasTaquilla" ("Id") ON DELETE SET NULL;
ALTER TABLE "AportesApuestas"
    ADD COLUMN IF NOT EXISTS "UsuarioOperadorId" INTEGER NULL REFERENCES "UsuariosSistema" ("Id") ON DELETE SET NULL;
ALTER TABLE "AportesApuestas"
    ADD COLUMN IF NOT EXISTS "UsuarioEntregaId" INTEGER NULL REFERENCES "UsuariosSistema" ("Id") ON DELETE SET NULL;

CREATE INDEX IF NOT EXISTS "IX_AportesApuestas_GalponId"
    ON "AportesApuestas" ("GalponId")
    WHERE "GalponId" IS NOT NULL;
CREATE INDEX IF NOT EXISTS "IX_AportesApuestas_VentaTaquillaId"
    ON "AportesApuestas" ("VentaTaquillaId")
    WHERE "VentaTaquillaId" IS NOT NULL;

-- 7. Conexion relacional de MovimientosTesoreria con PeleasCombate para conciliacion por FK real
-- Nota: MovimientosTesoreria es inmutable por trigger; los registros historicos siguen compatibles por Concepto
-- y los nuevos asientos de comision guardan PeleaId directamente al insertarse.
ALTER TABLE "MovimientosTesoreria"
    ADD COLUMN IF NOT EXISTS "PeleaId" INTEGER NULL REFERENCES "PeleasCombate" ("Id") ON DELETE SET NULL;

CREATE INDEX IF NOT EXISTS "IX_MovimientosTesoreria_EventoId_PeleaId"
    ON "MovimientosTesoreria" ("EventoId", "PeleaId")
    WHERE "PeleaId" IS NOT NULL;

DO $$
BEGIN
    CREATE UNIQUE INDEX IF NOT EXISTS "IX_MovimientosTesoreria_Evento_Pelea_ComisionUnica"
        ON "MovimientosTesoreria" ("EventoId", "PeleaId")
        WHERE "Categoria" = 'Comision Apuestas' AND "Anulado" = FALSE AND "PeleaId" IS NOT NULL;
EXCEPTION WHEN unique_violation THEN
    RAISE NOTICE 'No se creo el indice unico de comision por PeleaId: existen conciliaciones previas duplicadas.';
END $$;
