-- Migración idempotente: soporte para UsuarioComun sin coliseo asignado y solicitud para ser Dueño.

INSERT INTO "EmpresasColiseo" (
    "Id", "CodigoAcceso", "NombreComercial", "Ciudad", "Activa", "FechaRegistro"
)
VALUES (0, 'SIN-EMPRESA', 'Sin coliseo asignado', 'Lima', FALSE, NOW())
ON CONFLICT ("Id") DO NOTHING;

ALTER TABLE "UsuariosSistema"
    ADD COLUMN IF NOT EXISTS "QuiereSerDuenio" BOOLEAN NOT NULL DEFAULT FALSE;

ALTER TABLE "UsuariosSistema"
    ADD COLUMN IF NOT EXISTS "NotaSolicitudDuenio" VARCHAR(300);

ALTER TABLE "UsuariosSistema"
    ADD COLUMN IF NOT EXISTS "FechaSolicitudDuenioUtc" TIMESTAMPTZ;

CREATE INDEX IF NOT EXISTS "IX_UsuariosSistema_Rol_QuiereSerDuenio"
    ON "UsuariosSistema" ("Rol", "QuiereSerDuenio");
