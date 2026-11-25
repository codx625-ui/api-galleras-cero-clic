ALTER TABLE "VentasTaquilla"
    ADD COLUMN IF NOT EXISTS "ClaveIdempotencia" VARCHAR(64);

CREATE UNIQUE INDEX IF NOT EXISTS "IX_VentasTaquilla_EventoId_ClaveIdempotencia"
    ON "VentasTaquilla" ("EventoId", "ClaveIdempotencia")
    WHERE "ClaveIdempotencia" IS NOT NULL;

CREATE INDEX IF NOT EXISTS "IX_UsuariosSistema_NombreUsuario_Normalizado"
    ON "UsuariosSistema" (LOWER("NombreUsuario"));

CREATE INDEX IF NOT EXISTS "IX_PeleasCombate_EventoId_Estado_TipoPelea_NumeroPelea"
    ON "PeleasCombate" ("EventoId", "Estado", "TipoPelea", "NumeroPelea");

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
END $$;

-- Si coexisten columnas heredadas *Traba* con las nuevas *Galpon*, quitar NOT NULL de las heredadas
DO $$
DECLARE
    col RECORD;
BEGIN
    FOR col IN
        SELECT table_name, column_name
        FROM information_schema.columns
        WHERE table_schema = 'public'
          AND is_nullable = 'NO'
          AND column_name IN ('TrabaId', 'NombreTraba', 'TrabaRojaId', 'TrabaAzulId', 'TrabaGanadoraId')
    LOOP
        EXECUTE format('ALTER TABLE %I.%I ALTER COLUMN %I DROP NOT NULL', 'public', col.table_name, col.column_name);
    END LOOP;
END $$;

CREATE INDEX IF NOT EXISTS "IX_Galpones_EventoId_NombreGalpon"
    ON "Galpones" ("EventoId", "NombreGalpon");

CREATE INDEX IF NOT EXISTS "IX_GallosCombate_EventoId_GalponId"
    ON "GallosCombate" ("EventoId", "GalponId");

CREATE INDEX IF NOT EXISTS "IX_VentasTaquilla_EventoId_FechaVenta"
    ON "VentasTaquilla" ("EventoId", "FechaVenta");

-- Sincronizar secuencias de identidad/serial con el valor maximo real de cada tabla
DO $$
DECLARE
    registro RECORD;
    nombre_secuencia TEXT;
    valor_maximo BIGINT;
BEGIN
    FOR registro IN
        SELECT table_name, column_name
        FROM information_schema.columns
        WHERE table_schema = 'public'
          AND (is_identity = 'YES' OR column_default LIKE 'nextval(%')
    LOOP
        nombre_secuencia := pg_get_serial_sequence(format('%I.%I', 'public', registro.table_name), registro.column_name);
        IF nombre_secuencia IS NOT NULL THEN
            EXECUTE format('SELECT COALESCE(MAX(%I), 0) FROM %I.%I', registro.column_name, 'public', registro.table_name)
                INTO valor_maximo;
            IF valor_maximo > 0 THEN
                PERFORM setval(nombre_secuencia, valor_maximo, true);
            ELSE
                PERFORM setval(nombre_secuencia, 1, false);
            END IF;
        END IF;
    END LOOP;
END $$;
