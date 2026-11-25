-- ============================================================================
-- SISTEMA DE GESTION DE COLISEO GALLERO - ESQUEMA DE BASE DE DATOS (POSTGRESQL)
-- ============================================================================

-- 1. Eliminacion de tablas obsoletas o heredadas
DROP TABLE IF EXISTS "Mercancias" CASCADE;
DROP TABLE IF EXISTS "Emparejamientos" CASCADE;
DROP TABLE IF EXISTS "Animales" CASCADE;
DROP TABLE IF EXISTS "ConcursosBelleza" CASCADE;
DROP TABLE IF EXISTS "Galleras" CASCADE;
DROP TABLE IF EXISTS "Propietarios" CASCADE;

-- 2. Tabla de Usuarios del Sistema (Control de Acceso RBAC)
CREATE TABLE IF NOT EXISTS "UsuariosSistema" (
    "Id" SERIAL PRIMARY KEY,
    "NombreUsuario" VARCHAR(50) NOT NULL,
    "NombreCompleto" VARCHAR(120) NOT NULL,
    "ClaveHash" TEXT NOT NULL,
    "ClaveSalt" TEXT NOT NULL,
    "Rol" INTEGER NOT NULL, -- 1: Administrador, 2: Taquilla, 3: MesaInscripcion, 4: JuezBalanza, 5: JuezRuedo, 6: VisorTv
    "Activo" BOOLEAN NOT NULL DEFAULT TRUE,
    "FechaCreacion" TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    "UltimoAcceso" TIMESTAMPTZ NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS "IX_UsuariosSistema_NombreUsuario" ON "UsuariosSistema" ("NombreUsuario");

-- 3. Tabla de Eventos / Torneos Galleros
CREATE TABLE IF NOT EXISTS "EventosGallera" (
    "Id" SERIAL PRIMARY KEY,
    "Nombre" VARCHAR(150) NOT NULL,
    "Fecha" TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    "Ubicacion" VARCHAR(200) NULL,
    "PuntosVictoria" INTEGER NOT NULL DEFAULT 3,
    "PuntosEmpate" INTEGER NOT NULL DEFAULT 1,
    "PuntosDerrota" INTEGER NOT NULL DEFAULT 0,
    "TiempoLimiteSegundos" INTEGER NOT NULL DEFAULT 600,
    "ToleranciaPesoGramos" NUMERIC(8,2) NOT NULL DEFAULT 20.00,
    "TarifaInscripcionSoles" NUMERIC(12,2) NOT NULL DEFAULT 100.00,
    "PrecioEntradaTaquillaSoles" NUMERIC(12,2) NOT NULL DEFAULT 20.00,
    "PrecioEntradaNinoSoles" NUMERIC(12,2) NOT NULL DEFAULT 0.00,
    "PrecioEntradaEstandarSoles" NUMERIC(12,2) NOT NULL DEFAULT 0.00,
    "PrecioEntradaBalconSoles" NUMERIC(12,2) NOT NULL DEFAULT 0.00,
    "CantidadEntradasVendidas" INTEGER NOT NULL DEFAULT 0,
    "PorcentajeComisionApuesta" NUMERIC(5,2) NOT NULL DEFAULT 10.00,
    "PorcentajeComisionEmpate" NUMERIC(5,2) NOT NULL DEFAULT 5.00,
    "Estado" INTEGER NOT NULL DEFAULT 0, -- 0: Configuracion, 1: InscripcionAbierta, 2: InscripcionCerrada, 3: EnProgreso, 4: Finalizado
    "FechaCierre" TIMESTAMPTZ NULL,
    "Observaciones" VARCHAR(500) NULL
);
ALTER TABLE "EventosGallera" ADD COLUMN IF NOT EXISTS "PorcentajeComisionApuesta" NUMERIC(5,2) NOT NULL DEFAULT 10.00;
ALTER TABLE "EventosGallera" ADD COLUMN IF NOT EXISTS "PorcentajeComisionEmpate" NUMERIC(5,2) NOT NULL DEFAULT 5.00;
ALTER TABLE "EventosGallera" ADD COLUMN IF NOT EXISTS "PorcentajePozoPremios" NUMERIC(5,2) NOT NULL DEFAULT 70.00;
ALTER TABLE "EventosGallera" ADD COLUMN IF NOT EXISTS "PrecioEntradaNinoSoles" NUMERIC(12,2) NOT NULL DEFAULT 0.00;

-- 4. Tabla de Galpones / Galpones
CREATE TABLE IF NOT EXISTS "Galpones" (
    "Id" SERIAL PRIMARY KEY,
    "EmpresaId" INTEGER NOT NULL DEFAULT 1,
    "EventoId" INTEGER NOT NULL REFERENCES "EventosGallera" ("Id") ON DELETE CASCADE,
    "NombreGalpon" VARCHAR(120) NOT NULL,
    "NombreDuenio" VARCHAR(120) NOT NULL,
    "DocumentoIdentidad" VARCHAR(20) NULL,
    "Telefono" VARCHAR(25) NULL,
    "Ciudad" VARCHAR(80) NOT NULL DEFAULT 'Lima',
    "Pais" VARCHAR(80) NOT NULL DEFAULT 'Perú',
    "FotoUrl" TEXT NULL,
    "Suspendida" BOOLEAN NOT NULL DEFAULT FALSE,
    "MotivoSuspension" VARCHAR(300) NULL,
    "FechaSuspension" TIMESTAMPTZ NULL,
    "FechaRegistro" TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
ALTER TABLE "Galpones" ADD COLUMN IF NOT EXISTS "EmpresaId" INTEGER NOT NULL DEFAULT 1;
ALTER TABLE "Galpones" ADD COLUMN IF NOT EXISTS "Suspendida" BOOLEAN NOT NULL DEFAULT FALSE;
ALTER TABLE "Galpones" ADD COLUMN IF NOT EXISTS "MotivoSuspension" VARCHAR(300) NULL;
ALTER TABLE "Galpones" ADD COLUMN IF NOT EXISTS "FechaSuspension" TIMESTAMPTZ NULL;
UPDATE "Galpones" g
SET "EmpresaId" = e."EmpresaId"
FROM "EventosGallera" e
WHERE g."EventoId" = e."Id"
  AND g."EmpresaId" <> e."EmpresaId";
CREATE INDEX IF NOT EXISTS "IX_Galpones_EventoId" ON "Galpones" ("EventoId");
CREATE INDEX IF NOT EXISTS "IX_Galpones_NombreGalpon" ON "Galpones" ("NombreGalpon");
CREATE INDEX IF NOT EXISTS "IX_Galpones_EmpresaId_EventoId" ON "Galpones" ("EmpresaId", "EventoId");

-- 5. Tabla de Gallos de Combate (Pesaje y Registro)
CREATE TABLE IF NOT EXISTS "GallosCombate" (
    "Id" SERIAL PRIMARY KEY,
    "EventoId" INTEGER NOT NULL REFERENCES "EventosGallera" ("Id") ON DELETE CASCADE,
    "GalponId" INTEGER NOT NULL REFERENCES "Galpones" ("Id") ON DELETE RESTRICT,
    "NumeroAnillo" VARCHAR(40) NOT NULL,
    "PesoGramos" NUMERIC(8,2) NOT NULL,
    "ColorPluma" VARCHAR(60) NOT NULL DEFAULT 'Giro',
    "TipoArma" VARCHAR(60) NOT NULL DEFAULT 'Carey',
    "EstadoSanitario" INTEGER NOT NULL DEFAULT 1, -- 1: Aprobado, 2: Observado, 3: Rechazado
    "MotivoObservacion" VARCHAR(200) NULL,
    "CasillaJaula" VARCHAR(30) NOT NULL DEFAULT '',
    "FechaPesaje" TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS "IX_GallosCombate_EventoId" ON "GallosCombate" ("EventoId");
CREATE INDEX IF NOT EXISTS "IX_GallosCombate_GalponId" ON "GallosCombate" ("GalponId");
CREATE INDEX IF NOT EXISTS "IX_GallosCombate_NumeroAnillo" ON "GallosCombate" ("NumeroAnillo");
CREATE INDEX IF NOT EXISTS "IX_GallosCombate_PesoGramos" ON "GallosCombate" ("PesoGramos");

-- 6. Tabla de Peleas de Combate (Cotejo y Ruedo)
CREATE TABLE IF NOT EXISTS "PeleasCombate" (
    "Id" SERIAL PRIMARY KEY,
    "EventoId" INTEGER NOT NULL REFERENCES "EventosGallera" ("Id") ON DELETE CASCADE,
    "NumeroPelea" INTEGER NOT NULL,
    "GalloRojoId" INTEGER NOT NULL REFERENCES "GallosCombate" ("Id") ON DELETE RESTRICT,
    "GalloAzulId" INTEGER NOT NULL REFERENCES "GallosCombate" ("Id") ON DELETE RESTRICT,
    "DiferenciaPesoGramos" NUMERIC(8,2) NOT NULL DEFAULT 0.00,
    "EsPactoManual" BOOLEAN NOT NULL DEFAULT FALSE,
    "TipoPelea" INTEGER NOT NULL DEFAULT 1, -- 1: TorneoOficial, 2: PactadaLibre
    "MotivoPactoLibre" VARCHAR(250) NULL,
    "MontoApuestaPactadaSoles" NUMERIC(12,2) NULL,
    "Estado" INTEGER NOT NULL DEFAULT 0, -- 0: Programada, 1: EnRuedo, 2: Pausada, 3: Finalizada, 4: Descalificada
    "Resultado" INTEGER NOT NULL DEFAULT 0, -- 0: Pendiente, 1: VictoriaRoja, 2: VictoriaAzul, 3: Tablas, 4: DescalificacionRoja, 5: DescalificacionAzul, 6: DobleDescalificacion
    "GalloGanadorId" INTEGER NULL REFERENCES "GallosCombate" ("Id") ON DELETE SET NULL,
    "GalponGanadoraId" INTEGER NULL REFERENCES "Galpones" ("Id") ON DELETE SET NULL,
    "DuracionSegundos" INTEGER NOT NULL DEFAULT 0,
    "MotivoFin" INTEGER NOT NULL DEFAULT 0, -- 0: Pendiente, 1: LimiteTiempo, 2: Nocaut, 3: Abandono, 4: Descalificacion, 5: PactoFinalizado
    "NotasJuez" VARCHAR(500) NULL,
    "FechaInicio" TIMESTAMPTZ NULL,
    "FechaInicioReloj" TIMESTAMPTZ NULL,
    "VersionRegistro" INTEGER NOT NULL DEFAULT 1,
    "FechaFinalizacion" TIMESTAMPTZ NULL
);
CREATE INDEX IF NOT EXISTS "IX_PeleasCombate_EventoId" ON "PeleasCombate" ("EventoId");
CREATE INDEX IF NOT EXISTS "IX_PeleasCombate_NumeroPelea" ON "PeleasCombate" ("EventoId", "NumeroPelea");
CREATE INDEX IF NOT EXISTS "IX_PeleasCombate_GalloRojoId" ON "PeleasCombate" ("GalloRojoId");
CREATE INDEX IF NOT EXISTS "IX_PeleasCombate_GalloAzulId" ON "PeleasCombate" ("GalloAzulId");

CREATE TABLE IF NOT EXISTS "DictamenesPelea" (
    "Id" SERIAL PRIMARY KEY,
    "PeleaId" INTEGER NOT NULL REFERENCES "PeleasCombate" ("Id") ON DELETE CASCADE,
    "JuezUsuarioId" INTEGER NOT NULL REFERENCES "UsuariosSistema" ("Id") ON DELETE RESTRICT,
    "Resultado" INTEGER NOT NULL,
    "DuracionSegundos" INTEGER NOT NULL,
    "MotivoFin" INTEGER NOT NULL,
    "NotasJuez" VARCHAR(500) NULL,
    "FechaRegistro" TIMESTAMPTZ NOT NULL
);
CREATE INDEX IF NOT EXISTS "IX_DictamenesPelea_PeleaId_FechaRegistro"
    ON "DictamenesPelea" ("PeleaId", "FechaRegistro");

-- 7. Tabla de Ventas de Taquilla (Entradas y Recaudacion)
CREATE TABLE IF NOT EXISTS "VentasTaquilla" (
    "Id" SERIAL PRIMARY KEY,
    "EventoId" INTEGER NOT NULL REFERENCES "EventosGallera" ("Id") ON DELETE CASCADE,
    "TipoEntrada" VARCHAR(50) NOT NULL DEFAULT 'General',
    "CantidadBoletos" INTEGER NOT NULL DEFAULT 1,
    "CantidadNinos" INTEGER NOT NULL DEFAULT 0,
    "PrecioUnitarioSoles" NUMERIC(12,2) NOT NULL,
    "PrecioUnitarioNinoSoles" NUMERIC(12,2) NOT NULL DEFAULT 0.00,
    "TotalSoles" NUMERIC(12,2) NOT NULL,
    "MetodoPago" VARCHAR(50) NOT NULL DEFAULT 'Efectivo',
    "NumeroComprobante" VARCHAR(60) NULL,
    "FechaVenta" TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    "NombreUsuarioTaquillero" VARCHAR(100) NOT NULL,
    "NombreComprador" VARCHAR(500) NOT NULL DEFAULT '',
    "ClaveIdempotencia" VARCHAR(64) NULL
);
ALTER TABLE "VentasTaquilla" ADD COLUMN IF NOT EXISTS "NombreComprador" VARCHAR(500) NOT NULL DEFAULT '';
ALTER TABLE "VentasTaquilla" ADD COLUMN IF NOT EXISTS "CantidadNinos" INTEGER NOT NULL DEFAULT 0;
ALTER TABLE "VentasTaquilla" ADD COLUMN IF NOT EXISTS "PrecioUnitarioNinoSoles" NUMERIC(12,2) NOT NULL DEFAULT 0.00;
ALTER TABLE "VentasTaquilla" ADD COLUMN IF NOT EXISTS "ClaveIdempotencia" VARCHAR(64) NULL;
CREATE INDEX IF NOT EXISTS "IX_VentasTaquilla_EventoId" ON "VentasTaquilla" ("EventoId");
CREATE INDEX IF NOT EXISTS "IX_VentasTaquilla_FechaVenta" ON "VentasTaquilla" ("FechaVenta");
CREATE UNIQUE INDEX IF NOT EXISTS "IX_VentasTaquilla_EventoId_ClaveIdempotencia"
    ON "VentasTaquilla" ("EventoId", "ClaveIdempotencia")
    WHERE "ClaveIdempotencia" IS NOT NULL;

-- 8. Libro independiente de ingresos y egresos de Tesoreria por evento
CREATE TABLE IF NOT EXISTS "MovimientosTesoreria" (
    "Id" SERIAL PRIMARY KEY,
    "EventoId" INTEGER NOT NULL REFERENCES "EventosGallera" ("Id") ON DELETE CASCADE,
    "Tipo" INTEGER NOT NULL, -- 1: Ingreso, 2: Egreso
    "Categoria" VARCHAR(80) NOT NULL,
    "Concepto" VARCHAR(200) NOT NULL,
    "MontoSoles" NUMERIC(18,2) NOT NULL,
    "MetodoPago" VARCHAR(50) NOT NULL,
    "NumeroComprobante" VARCHAR(80) NULL,
    "NombreUsuarioResponsable" VARCHAR(100) NOT NULL,
    "FechaRegistro" TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
ALTER TABLE "MovimientosTesoreria" ADD COLUMN IF NOT EXISTS "ClaveIdempotencia" VARCHAR(64) NULL;
ALTER TABLE "MovimientosTesoreria" ADD COLUMN IF NOT EXISTS "Anulado" BOOLEAN NOT NULL DEFAULT FALSE;
ALTER TABLE "MovimientosTesoreria" ADD COLUMN IF NOT EXISTS "FechaAnulacion" TIMESTAMPTZ NULL;
ALTER TABLE "MovimientosTesoreria" ADD COLUMN IF NOT EXISTS "UsuarioAnulacion" VARCHAR(100) NULL;
ALTER TABLE "MovimientosTesoreria" ADD COLUMN IF NOT EXISTS "MotivoAnulacion" VARCHAR(300) NULL;
CREATE INDEX IF NOT EXISTS "IX_MovimientosTesoreria_EventoId_FechaRegistro"
    ON "MovimientosTesoreria" ("EventoId", "FechaRegistro");
CREATE UNIQUE INDEX IF NOT EXISTS "IX_MovimientosTesoreria_EventoId_ClaveIdempotencia"
    ON "MovimientosTesoreria" ("EventoId", "ClaveIdempotencia")
    WHERE "ClaveIdempotencia" IS NOT NULL;
DO $$
BEGIN
    CREATE UNIQUE INDEX IF NOT EXISTS "IX_MovimientosTesoreria_EventoId_ComisionConcepto"
        ON "MovimientosTesoreria" ("EventoId", "Concepto")
        WHERE "Categoria" = 'Comision Apuestas' AND "Anulado" = FALSE;
EXCEPTION WHEN unique_violation THEN
    RAISE NOTICE 'No se creo el indice unico de comisiones: existen movimientos duplicados previos.';
END $$;

-- 9. Libro de aportes de apuestas entre participantes (Intermediación P2P)
CREATE TABLE IF NOT EXISTS "AportesApuestas" (
    "Id" SERIAL PRIMARY KEY,
    "EventoId" INTEGER NOT NULL REFERENCES "EventosGallera" ("Id") ON DELETE CASCADE,
    "PeleaId" INTEGER NOT NULL REFERENCES "PeleasCombate" ("Id") ON DELETE CASCADE,
    "Lado" INTEGER NOT NULL, -- 1: Rojo, 2: Azul
    "NombreApostador" VARCHAR(120) NOT NULL,
    "DocumentoIdentidad" VARCHAR(20) NULL,
    "Telefono" VARCHAR(25) NULL,
    "MontoAportadoSoles" NUMERIC(12,2) NOT NULL,
    "MontoEmparejadoSoles" NUMERIC(12,2) NOT NULL DEFAULT 0.00,
    "MontoReembolsadoSoles" NUMERIC(12,2) NOT NULL DEFAULT 0.00,
    "MontoReembolsoAnticipadoEntregadoSoles" NUMERIC(12,2) NOT NULL DEFAULT 0.00,
    "MontoPremioPagadoSoles" NUMERIC(12,2) NOT NULL DEFAULT 0.00,
    "MontoComisionCobradaSoles" NUMERIC(12,2) NOT NULL DEFAULT 0.00,
    "Estado" INTEGER NOT NULL DEFAULT 0, -- 0: Pendiente, 1: EmparejadoParcial, 2: EmparejadoTotal, 3: Reembolsado, 4: Liquidado, 5: Cancelado
    "MetodoPago" VARCHAR(50) NOT NULL DEFAULT 'Efectivo',
    "NumeroComprobante" VARCHAR(80) NULL,
    "ClaveIdempotencia" VARCHAR(64) NULL,
    "NombreUsuarioOperador" VARCHAR(100) NOT NULL,
    "FechaRegistro" TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    "FechaLiquidacion" TIMESTAMPTZ NULL,
    "FechaReembolsoAnticipado" TIMESTAMPTZ NULL,
    "UsuarioReembolsoAnticipado" VARCHAR(100) NULL,
    "Entregado" BOOLEAN NOT NULL DEFAULT FALSE,
    "FechaEntrega" TIMESTAMPTZ NULL,
    "UsuarioEntrega" VARCHAR(100) NULL,
    "Notas" VARCHAR(500) NULL
);
ALTER TABLE "AportesApuestas" ADD COLUMN IF NOT EXISTS "Entregado" BOOLEAN NOT NULL DEFAULT FALSE;
ALTER TABLE "AportesApuestas" ADD COLUMN IF NOT EXISTS "FechaEntrega" TIMESTAMPTZ NULL;
ALTER TABLE "AportesApuestas" ADD COLUMN IF NOT EXISTS "UsuarioEntrega" VARCHAR(100) NULL;
ALTER TABLE "AportesApuestas" ADD COLUMN IF NOT EXISTS "ClaveIdempotencia" VARCHAR(64) NULL;
ALTER TABLE "AportesApuestas" ADD COLUMN IF NOT EXISTS "MontoReembolsoAnticipadoEntregadoSoles" NUMERIC(12,2) NOT NULL DEFAULT 0.00;
ALTER TABLE "AportesApuestas" ADD COLUMN IF NOT EXISTS "FechaReembolsoAnticipado" TIMESTAMPTZ NULL;
ALTER TABLE "AportesApuestas" ADD COLUMN IF NOT EXISTS "UsuarioReembolsoAnticipado" VARCHAR(100) NULL;
CREATE INDEX IF NOT EXISTS "IX_AportesApuestas_EventoId_PeleaId_FechaRegistro"
    ON "AportesApuestas" ("EventoId", "PeleaId", "FechaRegistro");
CREATE INDEX IF NOT EXISTS "IX_AportesApuestas_PeleaId" ON "AportesApuestas" ("PeleaId");
CREATE UNIQUE INDEX IF NOT EXISTS "IX_AportesApuestas_EventoId_ClaveIdempotencia"
    ON "AportesApuestas" ("EventoId", "ClaveIdempotencia")
    WHERE "ClaveIdempotencia" IS NOT NULL;
CREATE INDEX IF NOT EXISTS "IX_AportesApuestas_EventoId_DocumentoIdentidad"
    ON "AportesApuestas" ("EventoId", "DocumentoIdentidad")
    WHERE "DocumentoIdentidad" IS NOT NULL;
CREATE INDEX IF NOT EXISTS "IX_AportesApuestas_EventoId_NombreApostador"
    ON "AportesApuestas" ("EventoId", "NombreApostador");

-- 10. Calces FIFO entre aportes de esquinas contrarias
CREATE TABLE IF NOT EXISTS "EmparejamientosApuestas" (
    "Id" SERIAL PRIMARY KEY,
    "EventoId" INTEGER NOT NULL REFERENCES "EventosGallera" ("Id") ON DELETE CASCADE,
    "PeleaId" INTEGER NOT NULL REFERENCES "PeleasCombate" ("Id") ON DELETE CASCADE,
    "AporteRojoId" INTEGER NOT NULL REFERENCES "AportesApuestas" ("Id") ON DELETE RESTRICT,
    "AporteAzulId" INTEGER NOT NULL REFERENCES "AportesApuestas" ("Id") ON DELETE RESTRICT,
    "MontoEmparejadoSoles" NUMERIC(12,2) NOT NULL,
    "FechaEmparejamiento" TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    "Estado" INTEGER NOT NULL DEFAULT 1, -- 1: Vigente, 2: Liquidado, 3: Anulado
    "MontoComisionSoles" NUMERIC(12,2) NOT NULL DEFAULT 0.00,
    "FechaLiquidacion" TIMESTAMPTZ NULL
);
CREATE INDEX IF NOT EXISTS "IX_EmparejamientosApuestas_EventoId_PeleaId"
    ON "EmparejamientosApuestas" ("EventoId", "PeleaId");
CREATE INDEX IF NOT EXISTS "IX_EmparejamientosApuestas_PeleaId" ON "EmparejamientosApuestas" ("PeleaId");
CREATE INDEX IF NOT EXISTS "IX_EmparejamientosApuestas_AporteRojoId" ON "EmparejamientosApuestas" ("AporteRojoId");
CREATE INDEX IF NOT EXISTS "IX_EmparejamientosApuestas_AporteAzulId" ON "EmparejamientosApuestas" ("AporteAzulId");
CREATE INDEX IF NOT EXISTS "IX_AportesApuestas_Pelea_Lado_Estado_Fecha" ON "AportesApuestas" ("PeleaId", "Lado", "Estado", "FechaRegistro");

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'CK_AportesApuestas_MontoEmparejadoValido') THEN
        ALTER TABLE "AportesApuestas"
            ADD CONSTRAINT "CK_AportesApuestas_MontoEmparejadoValido"
            CHECK ("MontoEmparejadoSoles" <= "MontoAportadoSoles" AND "MontoEmparejadoSoles" >= 0);
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'CK_AportesApuestas_MontoAportadoPositivo') THEN
        ALTER TABLE "AportesApuestas"
            ADD CONSTRAINT "CK_AportesApuestas_MontoAportadoPositivo"
            CHECK ("MontoAportadoSoles" > 0);
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'CK_AportesApuestas_MontoReembolsadoValido') THEN
        ALTER TABLE "AportesApuestas"
            ADD CONSTRAINT "CK_AportesApuestas_MontoReembolsadoValido"
            CHECK ("MontoReembolsadoSoles" >= 0);
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'CK_AportesApuestas_MontoPremioValido') THEN
        ALTER TABLE "AportesApuestas"
            ADD CONSTRAINT "CK_AportesApuestas_MontoPremioValido"
            CHECK ("MontoPremioPagadoSoles" >= 0);
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'CK_AportesApuestas_MontoComisionValida') THEN
        ALTER TABLE "AportesApuestas"
            ADD CONSTRAINT "CK_AportesApuestas_MontoComisionValida"
            CHECK ("MontoComisionCobradaSoles" >= 0);
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'CK_EmparejamientosApuestas_MontoPositivo') THEN
        ALTER TABLE "EmparejamientosApuestas"
            ADD CONSTRAINT "CK_EmparejamientosApuestas_MontoPositivo"
            CHECK ("MontoEmparejadoSoles" > 0);
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'CK_EmparejamientosApuestas_LadosDistintos') THEN
        ALTER TABLE "EmparejamientosApuestas"
            ADD CONSTRAINT "CK_EmparejamientosApuestas_LadosDistintos"
            CHECK ("AporteRojoId" <> "AporteAzulId");
    END IF;
END $$;

-- 11. Cortes y arqueos de caja del Tesorero
CREATE TABLE IF NOT EXISTS "CortesCajaTesoreria" (
    "Id" SERIAL PRIMARY KEY,
    "EventoId" INTEGER NOT NULL REFERENCES "EventosGallera" ("Id") ON DELETE CASCADE,
    "SaldoInicialSoles" NUMERIC(18,2) NOT NULL,
    "SaldoSistemaSoles" NUMERIC(18,2) NOT NULL,
    "EfectivoContadoSoles" NUMERIC(18,2) NOT NULL,
    "DiferenciaSoles" NUMERIC(18,2) NOT NULL,
    "Observaciones" VARCHAR(300) NULL,
    "NombreUsuarioResponsable" VARCHAR(100) NOT NULL,
    "FechaCorte" TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS "IX_CortesCajaTesoreria_EventoId_FechaCorte"
    ON "CortesCajaTesoreria" ("EventoId", "FechaCorte");

CREATE TABLE IF NOT EXISTS "RegistrosAuditoria" (
    "Id" BIGSERIAL PRIMARY KEY,
    "UsuarioSistemaId" INTEGER NOT NULL,
    "NombreUsuario" VARCHAR(50) NOT NULL,
    "NombreCompleto" VARCHAR(120) NOT NULL,
    "Rol" INTEGER NOT NULL,
    "EventoId" INTEGER,
    "Modulo" VARCHAR(80) NOT NULL,
    "Accion" VARCHAR(100) NOT NULL,
    "MetodoHttp" VARCHAR(10) NOT NULL,
    "Ruta" VARCHAR(300) NOT NULL,
    "RegistroId" INTEGER,
    "MontoRegistradoSoles" NUMERIC(18, 2) NOT NULL,
    "CodigoRespuesta" INTEGER NOT NULL,
    "FechaRegistro" TIMESTAMPTZ NOT NULL
);
CREATE INDEX IF NOT EXISTS "IX_RegistrosAuditoria_EventoId_FechaRegistro"
    ON "RegistrosAuditoria" ("EventoId", "FechaRegistro");
CREATE INDEX IF NOT EXISTS "IX_RegistrosAuditoria_EventoId_Rol_FechaRegistro"
    ON "RegistrosAuditoria" ("EventoId", "Rol", "FechaRegistro");

-- 12. Pactos directos y grupales de apuestas P2P (1 vs 1, 1 vs N, N vs M)
CREATE TABLE IF NOT EXISTS "PactosApuesta" (
    "Id" SERIAL PRIMARY KEY,
    "EmpresaId" INTEGER NOT NULL DEFAULT 1,
    "EventoId" INTEGER NOT NULL REFERENCES "EventosGallera" ("Id") ON DELETE CASCADE,
    "PeleaId" INTEGER NOT NULL REFERENCES "PeleasCombate" ("Id") ON DELETE CASCADE,
    "CodigoPacto" VARCHAR(24) NOT NULL,
    "Modalidad" INTEGER NOT NULL DEFAULT 1, -- 1: PactoDirecto, 2: PactoGrupal
    "EsGabela" BOOLEAN NOT NULL DEFAULT FALSE,
    "MontoTotalRojoSoles" NUMERIC(12, 2) NOT NULL,
    "MontoTotalAzulSoles" NUMERIC(12, 2) NOT NULL,
    "Estado" INTEGER NOT NULL DEFAULT 1, -- 1: Vigente, 2: Liquidado, 3: Anulado
    "ClaveIdempotencia" VARCHAR(64) NULL,
    "NombreUsuarioOperador" VARCHAR(100) NOT NULL,
    "FechaRegistro" TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    "FechaAnulacion" TIMESTAMPTZ NULL,
    "UsuarioAnulacion" VARCHAR(100) NULL,
    "MotivoAnulacion" VARCHAR(300) NULL,
    "Notas" VARCHAR(500) NULL
);
ALTER TABLE "AportesApuestas" ADD COLUMN IF NOT EXISTS "PactoApuestaId" INTEGER NULL REFERENCES "PactosApuesta" ("Id") ON DELETE SET NULL;
ALTER TABLE "AportesApuestas" ADD COLUMN IF NOT EXISTS "ModalidadRegistro" INTEGER NOT NULL DEFAULT 0;
ALTER TABLE "EmparejamientosApuestas" ADD COLUMN IF NOT EXISTS "PactoApuestaId" INTEGER NULL REFERENCES "PactosApuesta" ("Id") ON DELETE SET NULL;
ALTER TABLE "EmparejamientosApuestas" ADD COLUMN IF NOT EXISTS "Modalidad" INTEGER NOT NULL DEFAULT 0;
ALTER TABLE "EmparejamientosApuestas" ADD COLUMN IF NOT EXISTS "MontoRojoSoles" NUMERIC(12, 2) NOT NULL DEFAULT 0.00;
ALTER TABLE "EmparejamientosApuestas" ADD COLUMN IF NOT EXISTS "MontoAzulSoles" NUMERIC(12, 2) NOT NULL DEFAULT 0.00;
CREATE INDEX IF NOT EXISTS "IX_PactosApuesta_EmpresaId_EventoId" ON "PactosApuesta" ("EmpresaId", "EventoId");
CREATE INDEX IF NOT EXISTS "IX_PactosApuesta_EventoId_PeleaId" ON "PactosApuesta" ("EventoId", "PeleaId");
CREATE UNIQUE INDEX IF NOT EXISTS "IX_PactosApuesta_EventoId_ClaveIdempotencia"
    ON "PactosApuesta" ("EventoId", "ClaveIdempotencia")
    WHERE "ClaveIdempotencia" IS NOT NULL;

-- 13. Ventanas cronometradas de apuestas (5-10 min), reingresos de gallos y FKs relacionales
ALTER TABLE "EventosGallera" ADD COLUMN IF NOT EXISTS "DuracionVentanaApuestasSegundos" INTEGER NOT NULL DEFAULT 300;
ALTER TABLE "EventosGallera" ADD COLUMN IF NOT EXISTS "AbrirVentanaApuestasAlIniciar" BOOLEAN NOT NULL DEFAULT TRUE;
ALTER TABLE "GallosCombate" ADD COLUMN IF NOT EXISTS "ParticipacionesPermitidas" INTEGER NOT NULL DEFAULT 1;
CREATE TABLE IF NOT EXISTS "VentanasApuestasPelea" (
    "Id" SERIAL PRIMARY KEY,
    "EmpresaId" INTEGER NOT NULL DEFAULT 1,
    "EventoId" INTEGER NOT NULL REFERENCES "EventosGallera" ("Id") ON DELETE CASCADE,
    "PeleaId" INTEGER NOT NULL REFERENCES "PeleasCombate" ("Id") ON DELETE CASCADE,
    "Estado" INTEGER NOT NULL DEFAULT 1,
    "DuracionSegundos" INTEGER NOT NULL DEFAULT 300,
    "FechaInicioUtc" TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    "FechaFinProgramadaUtc" TIMESTAMPTZ NOT NULL,
    "FechaCierreRealUtc" TIMESTAMPTZ NULL,
    "UsuarioAperturaId" INTEGER NULL REFERENCES "UsuariosSistema" ("Id") ON DELETE SET NULL,
    "NombreUsuarioApertura" VARCHAR(100) NOT NULL,
    "UsuarioCierreId" INTEGER NULL REFERENCES "UsuariosSistema" ("Id") ON DELETE SET NULL,
    "NombreUsuarioCierre" VARCHAR(100) NULL,
    "MotivoCierre" VARCHAR(250) NULL
);
CREATE TABLE IF NOT EXISTS "ReingresosGallo" (
    "Id" SERIAL PRIMARY KEY,
    "EmpresaId" INTEGER NOT NULL DEFAULT 1,
    "EventoId" INTEGER NOT NULL REFERENCES "EventosGallera" ("Id") ON DELETE CASCADE,
    "GalloId" INTEGER NOT NULL REFERENCES "GallosCombate" ("Id") ON DELETE CASCADE,
    "GalponId" INTEGER NOT NULL REFERENCES "Galpones" ("Id") ON DELETE RESTRICT,
    "NumeroParticipacionAutorizada" INTEGER NOT NULL,
    "PesoVerificadoGramos" NUMERIC(8, 2) NOT NULL,
    "EstadoSanitarioVerificado" INTEGER NOT NULL DEFAULT 1,
    "Motivo" VARCHAR(300) NOT NULL,
    "UsuarioAutorizadorId" INTEGER NULL REFERENCES "UsuariosSistema" ("Id") ON DELETE SET NULL,
    "NombreUsuarioAutorizador" VARCHAR(100) NOT NULL,
    "FechaAutorizacionUtc" TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
ALTER TABLE "PactosApuesta" ADD COLUMN IF NOT EXISTS "CategoriaApuesta" INTEGER NOT NULL DEFAULT 1;
ALTER TABLE "PactosApuesta" ADD COLUMN IF NOT EXISTS "GalponRojaId" INTEGER NULL REFERENCES "Galpones" ("Id") ON DELETE SET NULL;
ALTER TABLE "PactosApuesta" ADD COLUMN IF NOT EXISTS "GalponAzulId" INTEGER NULL REFERENCES "Galpones" ("Id") ON DELETE SET NULL;
ALTER TABLE "PactosApuesta" ADD COLUMN IF NOT EXISTS "GalloRojoId" INTEGER NULL REFERENCES "GallosCombate" ("Id") ON DELETE SET NULL;
ALTER TABLE "PactosApuesta" ADD COLUMN IF NOT EXISTS "GalloAzulId" INTEGER NULL REFERENCES "GallosCombate" ("Id") ON DELETE SET NULL;
ALTER TABLE "PactosApuesta" ADD COLUMN IF NOT EXISTS "UsuarioOperadorId" INTEGER NULL REFERENCES "UsuariosSistema" ("Id") ON DELETE SET NULL;
ALTER TABLE "AportesApuestas" ADD COLUMN IF NOT EXISTS "CategoriaApuesta" INTEGER NOT NULL DEFAULT 1;
ALTER TABLE "AportesApuestas" ADD COLUMN IF NOT EXISTS "GalponId" INTEGER NULL REFERENCES "Galpones" ("Id") ON DELETE SET NULL;
ALTER TABLE "AportesApuestas" ADD COLUMN IF NOT EXISTS "VentaTaquillaId" INTEGER NULL REFERENCES "VentasTaquilla" ("Id") ON DELETE SET NULL;
ALTER TABLE "AportesApuestas" ADD COLUMN IF NOT EXISTS "UsuarioOperadorId" INTEGER NULL REFERENCES "UsuariosSistema" ("Id") ON DELETE SET NULL;
ALTER TABLE "AportesApuestas" ADD COLUMN IF NOT EXISTS "UsuarioEntregaId" INTEGER NULL REFERENCES "UsuariosSistema" ("Id") ON DELETE SET NULL;
ALTER TABLE "MovimientosTesoreria" ADD COLUMN IF NOT EXISTS "PeleaId" INTEGER NULL REFERENCES "PeleasCombate" ("Id") ON DELETE RESTRICT;

-- 14. Consolidacion relacional completa (aplicada tambien por la migracion embebida
--     Migraciones/20261124_ConsolidarIntegridadRelacionalCompleta.sql)
ALTER TABLE "VentasTaquilla" ADD COLUMN IF NOT EXISTS "UsuarioTaquilleroId" INTEGER NULL REFERENCES "UsuariosSistema" ("Id") ON DELETE SET NULL;
ALTER TABLE "PactosApuesta" ADD COLUMN IF NOT EXISTS "VentanaApuestasId" INTEGER NULL REFERENCES "VentanasApuestasPelea" ("Id") ON DELETE SET NULL;
ALTER TABLE "PactosApuesta" ADD COLUMN IF NOT EXISTS "UsuarioAnulacionId" INTEGER NULL REFERENCES "UsuariosSistema" ("Id") ON DELETE SET NULL;
ALTER TABLE "AportesApuestas" ADD COLUMN IF NOT EXISTS "VentanaApuestasId" INTEGER NULL REFERENCES "VentanasApuestasPelea" ("Id") ON DELETE SET NULL;
ALTER TABLE "AportesApuestas" ADD COLUMN IF NOT EXISTS "UsuarioReembolsoAnticipadoId" INTEGER NULL REFERENCES "UsuariosSistema" ("Id") ON DELETE SET NULL;
