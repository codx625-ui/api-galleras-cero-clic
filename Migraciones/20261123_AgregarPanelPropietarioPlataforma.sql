-- ============================================================================
-- MIGRACION: Panel de Administracion del Propietario de la Plataforma
-- Crea las tablas PropietariosPlataforma y BitacoraPlataforma (fuera de toda
-- empresa/coliseo) y agrega columnas de control de suspension global y version
-- de sesion en UsuariosSistema.
-- Totalmente idempotente para bases existentes y nuevas.
-- ============================================================================

-- 1. Tabla dedicada e independiente para el Propietario de la Plataforma
CREATE TABLE IF NOT EXISTS "PropietariosPlataforma" (
    "Id" SERIAL PRIMARY KEY,
    "NombreUsuario" VARCHAR(50) NOT NULL,
    "NombreCompleto" VARCHAR(120) NOT NULL,
    "CorreoElectronico" VARCHAR(150) NULL,
    "DocumentoIdentidad" VARCHAR(20) NULL,
    "Telefono" VARCHAR(25) NULL,
    "ClerkUsuarioId" VARCHAR(120) NULL,
    "ProveedorAutenticacion" VARCHAR(30) NOT NULL DEFAULT 'Local',
    "FotoPerfilUrl" VARCHAR(500) NULL,
    "ClaveHash" TEXT NOT NULL,
    "ClaveSalt" TEXT NOT NULL,
    "CodigoRecuperacionHash" TEXT NULL,
    "CodigoRecuperacionSalt" TEXT NULL,
    "CodigoRecuperacionExpira" TIMESTAMPTZ NULL,
    "Activo" BOOLEAN NOT NULL DEFAULT TRUE,
    "VersionSesion" INTEGER NOT NULL DEFAULT 1,
    "FechaCreacion" TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    "UltimoAcceso" TIMESTAMPTZ NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS "IX_PropietariosPlataforma_NombreUsuario"
    ON "PropietariosPlataforma" ("NombreUsuario");

CREATE UNIQUE INDEX IF NOT EXISTS "IX_PropietariosPlataforma_ClerkUsuarioId"
    ON "PropietariosPlataforma" ("ClerkUsuarioId")
    WHERE "ClerkUsuarioId" IS NOT NULL;

CREATE INDEX IF NOT EXISTS "IX_PropietariosPlataforma_CorreoElectronico"
    ON "PropietariosPlataforma" ("CorreoElectronico");

-- 2. Tabla de bitacora inmutable de acciones administrativas del Propietario de la Plataforma
CREATE TABLE IF NOT EXISTS "BitacoraPlataforma" (
    "Id" BIGSERIAL PRIMARY KEY,
    "PropietarioId" INTEGER NOT NULL,
    "NombreUsuarioPropietario" VARCHAR(50) NOT NULL,
    "NombreCompletoPropietario" VARCHAR(120) NOT NULL,
    "UsuarioAfectadoId" INTEGER NULL,
    "NombreUsuarioAfectado" VARCHAR(50) NOT NULL,
    "NombrePersonaAfectada" VARCHAR(120) NOT NULL,
    "TipoAccion" VARCHAR(60) NOT NULL,
    "Motivo" VARCHAR(300) NOT NULL,
    "Detalle" VARCHAR(600) NULL,
    "FechaRegistro" TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE INDEX IF NOT EXISTS "IX_BitacoraPlataforma_FechaRegistro"
    ON "BitacoraPlataforma" ("FechaRegistro" DESC);

CREATE INDEX IF NOT EXISTS "IX_BitacoraPlataforma_UsuarioAfectadoId"
    ON "BitacoraPlataforma" ("UsuarioAfectadoId", "FechaRegistro" DESC);

-- 3. Columnas de suspension de nivel plataforma y revocacion instantanea de sesiones en UsuariosSistema
ALTER TABLE "UsuariosSistema"
    ADD COLUMN IF NOT EXISTS "SuspendidoPorPlataforma" BOOLEAN NOT NULL DEFAULT FALSE;

ALTER TABLE "UsuariosSistema"
    ADD COLUMN IF NOT EXISTS "MotivoSuspensionPlataforma" VARCHAR(300) NULL;

ALTER TABLE "UsuariosSistema"
    ADD COLUMN IF NOT EXISTS "FechaSuspensionPlataforma" TIMESTAMPTZ NULL;

ALTER TABLE "UsuariosSistema"
    ADD COLUMN IF NOT EXISTS "VersionSesion" INTEGER NOT NULL DEFAULT 1;

CREATE INDEX IF NOT EXISTS "IX_UsuariosSistema_SuspendidoPorPlataforma"
    ON "UsuariosSistema" ("SuspendidoPorPlataforma");
