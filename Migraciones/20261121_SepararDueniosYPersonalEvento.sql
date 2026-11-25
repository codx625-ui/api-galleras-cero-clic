-- ============================================================================
-- MIGRACION: Separacion multiempresa de DueniosEmpresa y PersonalEvento,
-- mas asociacion explicita de EventoId en InvitacionesPersonal y PersonalEvento.
-- Totalmente idempotente para bases existentes y nuevas.
-- ============================================================================

-- 1. Agregar EventoId nullable en InvitacionesPersonal
ALTER TABLE "InvitacionesPersonal"
    ADD COLUMN IF NOT EXISTS "EventoId" INTEGER NULL;

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'FK_InvitacionesPersonal_EventosGallera_EventoId'
    ) THEN
        ALTER TABLE "InvitacionesPersonal"
            ADD CONSTRAINT "FK_InvitacionesPersonal_EventosGallera_EventoId"
            FOREIGN KEY ("EventoId") REFERENCES "EventosGallera" ("Id") ON DELETE SET NULL;
    END IF;
END $$;

CREATE INDEX IF NOT EXISTS "IX_InvitacionesPersonal_EmpresaId_EventoId"
    ON "InvitacionesPersonal" ("EmpresaId", "EventoId");

-- 2. Tabla dedicada para duenos de empresa (registro via Clerk o registro local)
CREATE TABLE IF NOT EXISTS "DueniosEmpresa" (
    "Id" SERIAL PRIMARY KEY,
    "EmpresaId" INTEGER NOT NULL REFERENCES "EmpresasColiseo" ("Id") ON DELETE RESTRICT,
    "UsuarioSistemaId" INTEGER NOT NULL REFERENCES "UsuariosSistema" ("Id") ON DELETE CASCADE,
    "NombreUsuario" VARCHAR(50) NOT NULL,
    "NombreCompleto" VARCHAR(120) NOT NULL,
    "CorreoElectronico" VARCHAR(150) NULL,
    "DocumentoIdentidad" VARCHAR(20) NULL,
    "Telefono" VARCHAR(25) NULL,
    "ClerkUsuarioId" VARCHAR(120) NULL,
    "ProveedorAutenticacion" VARCHAR(30) NOT NULL DEFAULT 'Clerk',
    "FotoPerfilUrl" VARCHAR(500) NULL,
    "Activo" BOOLEAN NOT NULL DEFAULT TRUE,
    "FechaRegistro" TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    "UltimoAcceso" TIMESTAMPTZ NULL
);

CREATE INDEX IF NOT EXISTS "IX_DueniosEmpresa_EmpresaId"
    ON "DueniosEmpresa" ("EmpresaId");

CREATE UNIQUE INDEX IF NOT EXISTS "IX_DueniosEmpresa_UsuarioSistemaId"
    ON "DueniosEmpresa" ("UsuarioSistemaId");

CREATE UNIQUE INDEX IF NOT EXISTS "IX_DueniosEmpresa_ClerkUsuarioId"
    ON "DueniosEmpresa" ("ClerkUsuarioId")
    WHERE "ClerkUsuarioId" IS NOT NULL;

CREATE INDEX IF NOT EXISTS "IX_DueniosEmpresa_CorreoElectronico"
    ON "DueniosEmpresa" ("CorreoElectronico");

-- 3. Tabla dedicada para personal invitado (Clerk / correo) o inscrito manualmente,
-- detallando empresa y evento asignado
CREATE TABLE IF NOT EXISTS "PersonalEvento" (
    "Id" SERIAL PRIMARY KEY,
    "EmpresaId" INTEGER NOT NULL REFERENCES "EmpresasColiseo" ("Id") ON DELETE RESTRICT,
    "EventoId" INTEGER NULL REFERENCES "EventosGallera" ("Id") ON DELETE SET NULL,
    "UsuarioSistemaId" INTEGER NOT NULL REFERENCES "UsuariosSistema" ("Id") ON DELETE CASCADE,
    "InvitacionPersonalId" INTEGER NULL REFERENCES "InvitacionesPersonal" ("Id") ON DELETE SET NULL,
    "OrigenRegistro" VARCHAR(30) NOT NULL DEFAULT 'Manual',
    "Rol" INTEGER NOT NULL,
    "NombreUsuario" VARCHAR(50) NOT NULL,
    "NombreCompleto" VARCHAR(120) NOT NULL,
    "CorreoElectronico" VARCHAR(150) NULL,
    "DocumentoIdentidad" VARCHAR(20) NULL,
    "Telefono" VARCHAR(25) NULL,
    "ClerkUsuarioId" VARCHAR(120) NULL,
    "ProveedorAutenticacion" VARCHAR(30) NOT NULL DEFAULT 'Local',
    "FotoPerfilUrl" VARCHAR(500) NULL,
    "Activo" BOOLEAN NOT NULL DEFAULT TRUE,
    "RegistradoPorUsuarioId" INTEGER NULL,
    "FechaRegistro" TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    "FechaVinculacionClerk" TIMESTAMPTZ NULL,
    "UltimoAcceso" TIMESTAMPTZ NULL
);

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'CK_PersonalEvento_OrigenRegistro'
    ) THEN
        ALTER TABLE "PersonalEvento"
            ADD CONSTRAINT "CK_PersonalEvento_OrigenRegistro"
            CHECK ("OrigenRegistro" IN ('InvitacionClerk', 'InvitacionCorreo', 'Manual'));
    END IF;
END $$;

CREATE INDEX IF NOT EXISTS "IX_PersonalEvento_EmpresaId_EventoId"
    ON "PersonalEvento" ("EmpresaId", "EventoId");

CREATE INDEX IF NOT EXISTS "IX_PersonalEvento_EmpresaId_Activo"
    ON "PersonalEvento" ("EmpresaId", "Activo");

CREATE UNIQUE INDEX IF NOT EXISTS "IX_PersonalEvento_UsuarioSistemaId"
    ON "PersonalEvento" ("UsuarioSistemaId");

CREATE UNIQUE INDEX IF NOT EXISTS "IX_PersonalEvento_ClerkUsuarioId"
    ON "PersonalEvento" ("ClerkUsuarioId")
    WHERE "ClerkUsuarioId" IS NOT NULL;

CREATE INDEX IF NOT EXISTS "IX_PersonalEvento_InvitacionPersonalId"
    ON "PersonalEvento" ("InvitacionPersonalId");

-- 4. Poblar DueniosEmpresa con los duenos ya existentes en UsuariosSistema (RolUsuario.Duenio = 15)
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

-- 5. Poblar PersonalEvento con trabajadores subordinados existentes en UsuariosSistema
-- Excluye Duenio (15), SecretarioActa (13) y PropietarioPlataforma (16)
WITH ultima_invitacion AS (
    SELECT DISTINCT ON ("UsuarioSistemaId")
        "Id",
        "UsuarioSistemaId",
        "EventoId",
        "EnviadoPorUsuarioId"
    FROM "InvitacionesPersonal"
    ORDER BY "UsuarioSistemaId", "Id" DESC
)
INSERT INTO "PersonalEvento" (
    "EmpresaId",
    "EventoId",
    "UsuarioSistemaId",
    "InvitacionPersonalId",
    "OrigenRegistro",
    "Rol",
    "NombreUsuario",
    "NombreCompleto",
    "CorreoElectronico",
    "DocumentoIdentidad",
    "Telefono",
    "ClerkUsuarioId",
    "ProveedorAutenticacion",
    "FotoPerfilUrl",
    "Activo",
    "RegistradoPorUsuarioId",
    "FechaRegistro",
    "FechaVinculacionClerk",
    "UltimoAcceso"
)
SELECT
    u."EmpresaId",
    ui."EventoId",
    u."Id",
    ui."Id",
    CASE
        WHEN u."ClerkUsuarioId" IS NOT NULL OR LOWER(COALESCE(u."ProveedorAutenticacion", '')) = 'clerk' THEN 'InvitacionClerk'
        WHEN ui."Id" IS NOT NULL THEN 'InvitacionCorreo'
        ELSE 'Manual'
    END,
    u."Rol",
    u."NombreUsuario",
    u."NombreCompleto",
    u."CorreoElectronico",
    u."DocumentoIdentidad",
    u."Telefono",
    u."ClerkUsuarioId",
    u."ProveedorAutenticacion",
    u."FotoPerfilUrl",
    u."Activo",
    ui."EnviadoPorUsuarioId",
    COALESCE(u."FechaCreacion", NOW()),
    CASE
        WHEN u."ClerkUsuarioId" IS NOT NULL THEN COALESCE(u."UltimoAcceso", u."FechaCreacion", NOW())
        ELSE NULL
    END,
    u."UltimoAcceso"
FROM "UsuariosSistema" u
LEFT JOIN ultima_invitacion ui ON ui."UsuarioSistemaId" = u."Id"
WHERE u."Rol" NOT IN (15, 13, 16)
ON CONFLICT ("UsuarioSistemaId") DO NOTHING;
