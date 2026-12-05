CREATE TABLE IF NOT EXISTS "ConfiguracionesPlataforma" (
    "Id" SMALLINT PRIMARY KEY CHECK ("Id" = 1),
    "TelefonoWhatsapp" VARCHAR(25) NULL,
    "CorreoSoporte" VARCHAR(254) NULL,
    "ActualizadoUtc" TIMESTAMPTZ NULL,
    "ActualizadoPorPropietarioId" INTEGER NULL
        REFERENCES "PropietariosPlataforma" ("Id") ON DELETE RESTRICT
);
