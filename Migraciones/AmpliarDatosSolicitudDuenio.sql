ALTER TABLE "UsuariosSistema"
    ADD COLUMN IF NOT EXISTS "NombreComercialSolicitudDuenio" VARCHAR(150);

ALTER TABLE "UsuariosSistema"
    ADD COLUMN IF NOT EXISTS "CiudadSolicitudDuenio" VARCHAR(80);

ALTER TABLE "UsuariosSistema"
    ADD COLUMN IF NOT EXISTS "RucSolicitudDuenio" VARCHAR(11);

ALTER TABLE "UsuariosSistema"
    ADD COLUMN IF NOT EXISTS "TelefonoEmpresaSolicitudDuenio" VARCHAR(15);

ALTER TABLE "UsuariosSistema"
    ADD COLUMN IF NOT EXISTS "MotivoRechazoSolicitudDuenio" VARCHAR(300);
