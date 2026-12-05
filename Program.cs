using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.AspNetCore.DataProtection;
using SilogisApi.Data;
using SilogisApi.Filtros;
using SilogisApi.Models;
using SilogisApi.Services;
using System.Threading.RateLimiting;
using System.Text.Json.Serialization;

var builder = WebApplication.CreateBuilder(args);

if (builder.Environment.IsDevelopment())
{
    var rutaEntornoLocal = Path.Combine(builder.Environment.ContentRootPath, ".env");
    if (File.Exists(rutaEntornoLocal))
    {
        var variablesLocales = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var numeroLinea = 0;
        foreach (var linea in File.ReadLines(rutaEntornoLocal))
        {
            numeroLinea++;
            var contenido = linea.Trim();
            if (contenido.Length == 0 || contenido.StartsWith('#'))
            {
                continue;
            }

            var separador = contenido.IndexOf('=');
            if (separador <= 0)
            {
                throw new InvalidOperationException(
                    $"La configuración local apigallera/.env tiene un formato inválido en la línea {numeroLinea}."
                );
            }

            var clave = contenido[..separador].Trim().Replace("__", ":");
            var valor = contenido[(separador + 1)..].Trim();
            if (
                valor.Length >= 2 &&
                ((valor[0] == '"' && valor[^1] == '"') ||
                (valor[0] == '\'' && valor[^1] == '\''))
            )
            {
                valor = valor[1..^1];
            }

            variablesLocales[clave] = valor;
        }

        builder.Configuration.AddInMemoryCollection(variablesLocales);
    }

    builder.Configuration.AddEnvironmentVariables();
}

// Add services to the container.
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient();
builder.Services.AddResponseCompression();

var origenesPermitidos = builder.Configuration
    .GetSection("Seguridad:OrigenesPermitidosCors")
    .Get<string[]>()
    ?.Where(origen => !string.IsNullOrWhiteSpace(origen))
    .Select(origen => origen.Trim())
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .ToArray();

if (origenesPermitidos is null || origenesPermitidos.Length == 0)
{
    if (builder.Environment.IsDevelopment())
    {
        origenesPermitidos = ["http://localhost:3000"];
    }
    else
    {
        throw new InvalidOperationException(
            "Configure Seguridad:OrigenesPermitidosCors antes de iniciar la API fuera de desarrollo.");
    }
}

if (!builder.Environment.IsDevelopment() && builder.Configuration["AllowedHosts"] == "*")
{
    throw new InvalidOperationException(
        "Configure AllowedHosts con los dominios de la API antes de iniciar fuera de desarrollo.");
}

builder.Services.AddScoped<AutorizacionApiFiltro>();
builder.Services.AddScoped<RegistroAuditoriaFiltro>();
builder.Services.AddControllers(options =>
    {
        options.Filters.AddService<AutorizacionApiFiltro>();
        options.Filters.AddService<RegistroAuditoriaFiltro>();
    })
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.ReferenceHandler = ReferenceHandler.IgnoreCycles;
        options.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

// Configurar CORS para permitir comunicación fluida con el frontend de Next.js
builder.Services.AddCors(options =>
{
    options.AddPolicy("OrigenesFrontend", policy =>
    {
        policy.WithOrigins(origenesPermitidos)
            .AllowAnyMethod()
            .AllowAnyHeader();
    });
});

builder.Services.Configure<ForwardedHeadersOptions>(opciones =>
{
    opciones.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    var proxiesConocidos = builder.Configuration
        .GetSection("Seguridad:ProxiesConocidos")
        .Get<string[]>()
        ?.Where(p => !string.IsNullOrWhiteSpace(p))
        .ToArray();

    if (proxiesConocidos is { Length: > 0 })
    {
        foreach (var proxy in proxiesConocidos)
        {
            if (System.Net.IPAddress.TryParse(proxy.Trim(), out var ip))
            {
                opciones.KnownProxies.Add(ip);
            }
        }
    }

    var redesConfiables = builder.Configuration
        .GetSection("Seguridad:RedesConfiables")
        .Get<string[]>()
        ?.Where(r => !string.IsNullOrWhiteSpace(r))
        .ToArray();

    if (redesConfiables is { Length: > 0 })
    {
        foreach (var red in redesConfiables)
        {
            var partes = red.Trim().Split('/', 2, StringSplitOptions.TrimEntries);
            if (
                partes.Length == 2
                && System.Net.IPAddress.TryParse(partes[0], out var ipRed)
                && int.TryParse(partes[1], out var longitudPrefijo)
                && longitudPrefijo >= 0
                && longitudPrefijo <= (ipRed.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 ? 128 : 32)
            )
            {
                opciones.KnownNetworks.Add(new Microsoft.AspNetCore.HttpOverrides.IPNetwork(ipRed, longitudPrefijo));
            }
        }
    }
});

var limiteInicioSesion = Math.Clamp(
    builder.Configuration.GetValue<int?>("Seguridad:LimiteInicioSesionIpPorMinuto")
        ?? (builder.Environment.IsDevelopment() ? 1200 : 10),
    1,
    10000);
var limiteAccesoRapido = Math.Clamp(
    builder.Configuration.GetValue<int?>("Seguridad:LimiteAccesoRapidoIpPorMinuto")
        ?? (builder.Environment.IsDevelopment() ? 1200 : 30),
    1,
    10000);

// Límites de la pantalla TV pública. Son amplios porque muchos asistentes del coliseo
// pueden compartir la misma IP pública (wifi del local o red móvil con NAT).
var limiteTvPublicoPorMinuto = Math.Clamp(
    builder.Configuration.GetValue<int?>("Seguridad:LimiteTvPublicoIpPorMinuto") ?? 600,
    10,
    100000);
var limiteConexionesTvPublicoPorIp = Math.Clamp(
    builder.Configuration.GetValue<int?>("Seguridad:LimiteConexionesTvPublicoPorIp") ?? 300,
    1,
    20000);

builder.Services.AddRateLimiter(opciones =>
{
    opciones.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    opciones.AddPolicy("inicio-sesion", contexto =>
        RateLimitPartition.GetFixedWindowLimiter(
            contexto.Connection.RemoteIpAddress?.ToString() ?? "ip-desconocida",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = limiteInicioSesion,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
    opciones.AddPolicy("acceso-rapido", contexto =>
        RateLimitPartition.GetFixedWindowLimiter(
            contexto.Connection.RemoteIpAddress?.ToString() ?? "ip-desconocida",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = limiteAccesoRapido,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
    opciones.AddPolicy("tv-publico", contexto =>
        RateLimitPartition.GetFixedWindowLimiter(
            contexto.Connection.RemoteIpAddress?.ToString() ?? "ip-desconocida",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = limiteTvPublicoPorMinuto,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
    // La transmisión SSE mantiene el permiso mientras la conexión siga abierta,
    // por lo que limita las conexiones simultáneas por IP.
    opciones.AddPolicy("tv-publico-transmision", contexto =>
        RateLimitPartition.GetConcurrencyLimiter(
            contexto.Connection.RemoteIpAddress?.ToString() ?? "ip-desconocida",
            _ => new ConcurrencyLimiterOptions
            {
                PermitLimit = limiteConexionesTvPublicoPorIp,
                QueueLimit = 0
            }));
    opciones.OnRejected = async (contexto, cancelar) =>
    {
        contexto.HttpContext.Response.Headers["Retry-After"] = "60";
        var esPantallaPublica = contexto.HttpContext.Request.Path
            .StartsWithSegments("/api/tv/publico");
        await contexto.HttpContext.Response.WriteAsJsonAsync(
            new
            {
                mensaje = esPantallaPublica
                    ? "Demasiadas solicitudes a la pantalla pública. Intente nuevamente en un minuto."
                    : "Se excedio el limite de intentos. Espere un minuto antes de volver a intentar."
            },
            cancellationToken: cancelar);
    };
});

builder.Services.AddScoped<ICotejoServicio, CotejoServicio>();
builder.Services.AddScoped<ITesoreriaServicio, TesoreriaServicio>();
builder.Services.AddScoped<IContextoEmpresaActual, ContextoEmpresaActual>();
builder.Services.AddScoped<IAutenticacionServicio, AutenticacionServicio>();
builder.Services.AddScoped<IAdministracionPlataformaServicio, AdministracionPlataformaServicio>();
builder.Services.AddScoped<IDepuracionDatosServicio, DepuracionDatosServicio>();
builder.Services.AddScoped<IServicioCorreoElectronico, ServicioCorreoElectronico>();
builder.Services.AddSingleton<AdministradorTransmisionesTv>();
builder.Services.AddSingleton<AdministradorTransmisionesApuestas>();
builder.Services.AddSingleton<AdministradorTransmisionesTorneo>();
builder.Services.AddHostedService<ServicioDifusionTv>();
builder.Services.AddHostedService<ServicioCierreVentanasApuestas>();

var proteccionDatos = builder.Services.AddDataProtection()
    .SetApplicationName("SistemaGestionGallera");
var rutaClavesProteccion = builder.Configuration["Seguridad:DirectorioClavesProteccion"];
if (!string.IsNullOrWhiteSpace(rutaClavesProteccion))
{
    Directory.CreateDirectory(rutaClavesProteccion);
    proteccionDatos.PersistKeysToFileSystem(new DirectoryInfo(rutaClavesProteccion));
}
else if (!builder.Environment.IsDevelopment())
{
    throw new InvalidOperationException(
        "Configure Seguridad:DirectorioClavesProteccion en un almacenamiento persistente y compartido.");
}

// PostgreSQL es el único proveedor de persistencia del sistema.
var cadenaPostgres = builder.Configuration.GetConnectionString("PostgresConnection");
if (string.IsNullOrWhiteSpace(cadenaPostgres))
{
    var host = builder.Configuration["DB_HOST"];
    var usuario = builder.Configuration["DB_USERNAME"];
    var contrasenia = builder.Configuration["DB_PASSWORD"];
    var nombreBaseDatos = builder.Configuration["DB_DATABASE"];
    var puertoConfigurado = builder.Configuration["DB_PORT"];

    if (
        string.IsNullOrWhiteSpace(host) ||
        string.IsNullOrWhiteSpace(usuario) ||
        string.IsNullOrWhiteSpace(contrasenia) ||
        string.IsNullOrWhiteSpace(nombreBaseDatos)
    )
    {
        throw new InvalidOperationException(
            "Configure ConnectionStrings__PostgresConnection o las variables DB_HOST, DB_USERNAME, DB_PASSWORD y DB_DATABASE en el entorno o en apigallera/.env."
        );
    }

    var puerto = 5432;
    if (!string.IsNullOrWhiteSpace(puertoConfigurado) && !int.TryParse(puertoConfigurado, out puerto))
    {
        throw new InvalidOperationException("La variable DB_PORT debe ser un puerto numérico.");
    }

    cadenaPostgres = new Npgsql.NpgsqlConnectionStringBuilder
    {
        Host = host,
        Port = puerto,
        Username = usuario,
        Password = contrasenia,
        Database = nombreBaseDatos,
    }.ConnectionString;
}

// Ajusta pool de conexiones y timeouts para evitar agotamiento de conexiones PostgreSQL (53300) bajo concurrencia.
var maxPoolSizePostgres = Math.Clamp(
    builder.Configuration.GetValue<int?>("Seguridad:MaxPoolSizePostgres") ?? 40,
    5,
    100);
var constructorCadenaPostgres = new Npgsql.NpgsqlConnectionStringBuilder(cadenaPostgres)
{
    MaxPoolSize = maxPoolSizePostgres,
    Timeout = 15,
    CommandTimeout = 30
};
cadenaPostgres = constructorCadenaPostgres.ConnectionString;

builder.Services.AddDbContext<ApplicationDbContext>(
    options => options.UseNpgsql(cadenaPostgres)
);

var app = builder.Build();

// Inicializar esquema de base de datos, datos de demostración y usuarios RBAC
var aplicarEsquema = args.Any(argumento =>
    string.Equals(argumento, "--aplicar-esquema", StringComparison.OrdinalIgnoreCase));
var aplicarEsquemaEnDesarrollo = builder.Environment.IsDevelopment()
    && (builder.Configuration.GetValue<bool?>("BaseDatos:AplicarEsquemaAlInicio") ?? true);

if (aplicarEsquema || aplicarEsquemaEnDesarrollo)
{
using (var scope = app.Services.CreateScope())
{
    var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    try
    {
        await context.Database.EnsureCreatedAsync();
        await context.Database.ExecuteSqlRawAsync(
            """
            ALTER TABLE "Galpones"
                ADD COLUMN IF NOT EXISTS "EmpresaId" INTEGER NOT NULL DEFAULT 1;
            ALTER TABLE "GallosCombate"
                ADD COLUMN IF NOT EXISTS "GalponId" INTEGER;

            DO $$
            BEGIN
                IF to_regclass('public."Trabas"') IS NOT NULL THEN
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
                        "Suspendida",
                        "MotivoSuspension",
                        "FechaSuspension",
                        "FechaRegistro"
                    )
                    SELECT
                        t."Id",
                        t."EmpresaId",
                        t."EventoId",
                        t."NombreTraba",
                        t."NombreDuenio",
                        t."DocumentoIdentidad",
                        t."Telefono",
                        t."Ciudad",
                        t."Pais",
                        t."Suspendida",
                        t."MotivoSuspension",
                        t."FechaSuspension",
                        t."FechaRegistro"
                    FROM "Trabas" t
                    WHERE NOT EXISTS (
                        SELECT 1 FROM "Galpones" g WHERE g."Id" = t."Id"
                    );
                END IF;

                IF EXISTS (
                    SELECT 1 FROM information_schema.columns
                    WHERE table_schema = 'public' AND table_name = 'GallosCombate' AND column_name = 'TrabaId'
                ) THEN
                    EXECUTE 'UPDATE "GallosCombate" g SET "GalponId" = g."TrabaId" WHERE g."GalponId" IS NULL AND g."TrabaId" IS NOT NULL';
                END IF;
            END $$;

            ALTER TABLE "GallosCombate"
                ALTER COLUMN "GalponId" SET NOT NULL;

            DO $$
            BEGIN
                IF NOT EXISTS (
                    SELECT 1
                    FROM pg_constraint
                    WHERE conname = 'FK_GallosCombate_Galpones_GalponId'
                ) THEN
                    ALTER TABLE "GallosCombate"
                        ADD CONSTRAINT "FK_GallosCombate_Galpones_GalponId"
                        FOREIGN KEY ("GalponId") REFERENCES "Galpones" ("Id")
                        ON DELETE RESTRICT;
                END IF;
            END $$;

            CREATE INDEX IF NOT EXISTS "IX_GallosCombate_GalponId"
                ON "GallosCombate" ("GalponId");
            ALTER TABLE "PeleasCombate"
                ADD COLUMN IF NOT EXISTS "GalponGanadoraId" INTEGER;
            DO $$
            BEGIN
                IF EXISTS (
                    SELECT 1 FROM information_schema.columns
                    WHERE table_schema = 'public' AND table_name = 'PeleasCombate' AND column_name = 'TrabaGanadoraId'
                ) THEN
                    EXECUTE 'UPDATE "PeleasCombate" SET "GalponGanadoraId" = "TrabaGanadoraId" WHERE "GalponGanadoraId" IS NULL AND "TrabaGanadoraId" IS NOT NULL';
                END IF;
            END $$;
            ALTER TABLE "PeleasCombate"
                ADD COLUMN IF NOT EXISTS "SinLimiteTiempo" BOOLEAN NOT NULL DEFAULT FALSE;
            ALTER TABLE "PeleasCombate"
                ADD COLUMN IF NOT EXISTS "TiempoLimitePersonalizadoSegundos" INTEGER;
            DO $$
            BEGIN
                IF to_regclass('public."VentanasApuestasPelea"') IS NOT NULL THEN
                    ALTER TABLE "VentanasApuestasPelea"
                        ALTER COLUMN "FechaFinProgramadaUtc" DROP NOT NULL;
                    ALTER TABLE "VentanasApuestasPelea"
                        ADD COLUMN IF NOT EXISTS "FechaInicioCuentaRegresivaUtc" TIMESTAMPTZ;
                    ALTER TABLE "VentanasApuestasPelea"
                        ADD COLUMN IF NOT EXISTS "NombreUsuarioCuentaRegresiva" VARCHAR(100);
                END IF;
            END $$;
            DO $$
            BEGIN
                IF NOT EXISTS (
                    SELECT 1
                    FROM pg_constraint
                    WHERE conname = 'FK_PeleasCombate_Galpones_GalponGanadoraId'
                ) THEN
                    ALTER TABLE "PeleasCombate"
                        ADD CONSTRAINT "FK_PeleasCombate_Galpones_GalponGanadoraId"
                        FOREIGN KEY ("GalponGanadoraId") REFERENCES "Galpones" ("Id")
                        ON DELETE SET NULL;
                END IF;
            END $$;
            """);
        await context.Database.ExecuteSqlRawAsync(
            """
            ALTER TABLE "EventosGallera"
                ADD COLUMN IF NOT EXISTS "PorcentajeComisionApuesta" NUMERIC(5, 2) NOT NULL DEFAULT 10.00;
            ALTER TABLE "EventosGallera"
                ADD COLUMN IF NOT EXISTS "PorcentajeComisionEmpate" NUMERIC(5, 2) NOT NULL DEFAULT 5.00;
            ALTER TABLE "EventosGallera"
                ADD COLUMN IF NOT EXISTS "PorcentajePozoPremios" NUMERIC(5, 2) NOT NULL DEFAULT 50.00;
            ALTER TABLE "EventosGallera"
                ALTER COLUMN "PorcentajePozoPremios" SET DEFAULT 50.00;
            ALTER TABLE "EventosGallera"
                ADD COLUMN IF NOT EXISTS "PrecioEntradaNinoSoles" NUMERIC(12, 2) NOT NULL DEFAULT 0.00;
            ALTER TABLE "EventosGallera"
                ADD COLUMN IF NOT EXISTS "PrecioEntradaEstandarSoles" NUMERIC(12, 2) NOT NULL DEFAULT 0.00;
            ALTER TABLE "EventosGallera"
                ADD COLUMN IF NOT EXISTS "PrecioEntradaBalconSoles" NUMERIC(12, 2) NOT NULL DEFAULT 0.00;
            ALTER TABLE "VentasTaquilla"
                ADD COLUMN IF NOT EXISTS "NombreComprador" VARCHAR(500) NOT NULL DEFAULT '';
            ALTER TABLE "VentasTaquilla"
                ADD COLUMN IF NOT EXISTS "CantidadNinos" INTEGER NOT NULL DEFAULT 0;
            ALTER TABLE "VentasTaquilla"
                ADD COLUMN IF NOT EXISTS "PrecioUnitarioNinoSoles" NUMERIC(12, 2) NOT NULL DEFAULT 0.00;
            ALTER TABLE "VentasTaquilla"
                ADD COLUMN IF NOT EXISTS "ClaveIdempotencia" VARCHAR(64);
            CREATE TABLE IF NOT EXISTS "MovimientosTesoreria" (
                "Id" SERIAL PRIMARY KEY,
                "EventoId" INTEGER NOT NULL REFERENCES "EventosGallera" ("Id") ON DELETE CASCADE,
                "Tipo" INTEGER NOT NULL,
                "Categoria" VARCHAR(80) NOT NULL,
                "Concepto" VARCHAR(200) NOT NULL,
                "MontoSoles" NUMERIC(18, 2) NOT NULL,
                "MetodoPago" VARCHAR(50) NOT NULL,
                "NumeroComprobante" VARCHAR(80),
                "NombreUsuarioResponsable" VARCHAR(100) NOT NULL,
                "FechaRegistro" TIMESTAMPTZ NOT NULL
            );
            ALTER TABLE "MovimientosTesoreria"
                ADD COLUMN IF NOT EXISTS "ClaveIdempotencia" VARCHAR(64);
            ALTER TABLE "MovimientosTesoreria"
                ADD COLUMN IF NOT EXISTS "Anulado" BOOLEAN NOT NULL DEFAULT FALSE;
            ALTER TABLE "MovimientosTesoreria"
                ADD COLUMN IF NOT EXISTS "FechaAnulacion" TIMESTAMPTZ;
            ALTER TABLE "MovimientosTesoreria"
                ADD COLUMN IF NOT EXISTS "UsuarioAnulacion" VARCHAR(100);
            ALTER TABLE "MovimientosTesoreria"
                ADD COLUMN IF NOT EXISTS "MotivoAnulacion" VARCHAR(300);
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
            CREATE TABLE IF NOT EXISTS "CortesCajaTesoreria" (
                "Id" SERIAL PRIMARY KEY,
                "EventoId" INTEGER NOT NULL REFERENCES "EventosGallera" ("Id") ON DELETE CASCADE,
                "SaldoInicialSoles" NUMERIC(18, 2) NOT NULL,
                "SaldoSistemaSoles" NUMERIC(18, 2) NOT NULL,
                "EfectivoContadoSoles" NUMERIC(18, 2) NOT NULL,
                "DiferenciaSoles" NUMERIC(18, 2) NOT NULL,
                "Observaciones" VARCHAR(300),
                "NombreUsuarioResponsable" VARCHAR(100) NOT NULL,
                "FechaCorte" TIMESTAMPTZ NOT NULL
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
            CREATE TABLE IF NOT EXISTS "AportesApuestas" (
                "Id" SERIAL PRIMARY KEY,
                "EventoId" INTEGER NOT NULL REFERENCES "EventosGallera" ("Id") ON DELETE CASCADE,
                "PeleaId" INTEGER NOT NULL REFERENCES "PeleasCombate" ("Id") ON DELETE CASCADE,
                "Lado" INTEGER NOT NULL,
                "NombreApostador" VARCHAR(120) NOT NULL,
                "DocumentoIdentidad" VARCHAR(20),
                "Telefono" VARCHAR(25),
                "MontoAportadoSoles" NUMERIC(12, 2) NOT NULL,
                "MontoEmparejadoSoles" NUMERIC(12, 2) NOT NULL,
                "MontoReembolsadoSoles" NUMERIC(12, 2) NOT NULL,
                "MontoPremioPagadoSoles" NUMERIC(12, 2) NOT NULL,
                "MontoComisionCobradaSoles" NUMERIC(12, 2) NOT NULL,
                "Estado" INTEGER NOT NULL,
                "MetodoPago" VARCHAR(50) NOT NULL,
                "NumeroComprobante" VARCHAR(80),
                "NombreUsuarioOperador" VARCHAR(100) NOT NULL,
                "FechaRegistro" TIMESTAMPTZ NOT NULL,
                "FechaLiquidacion" TIMESTAMPTZ,
                "Entregado" BOOLEAN NOT NULL DEFAULT FALSE,
                "FechaEntrega" TIMESTAMPTZ,
                "UsuarioEntrega" VARCHAR(100),
                "Notas" VARCHAR(500)
            );
            ALTER TABLE "AportesApuestas"
                ADD COLUMN IF NOT EXISTS "Entregado" BOOLEAN NOT NULL DEFAULT FALSE;
            ALTER TABLE "AportesApuestas"
                ADD COLUMN IF NOT EXISTS "FechaEntrega" TIMESTAMPTZ;
            ALTER TABLE "AportesApuestas"
                ADD COLUMN IF NOT EXISTS "UsuarioEntrega" VARCHAR(100);
            CREATE INDEX IF NOT EXISTS "IX_AportesApuestas_EventoId_PeleaId_FechaRegistro"
                ON "AportesApuestas" ("EventoId", "PeleaId", "FechaRegistro");
            CREATE INDEX IF NOT EXISTS "IX_AportesApuestas_PeleaId"
                ON "AportesApuestas" ("PeleaId");
            CREATE TABLE IF NOT EXISTS "EmparejamientosApuestas" (
                "Id" SERIAL PRIMARY KEY,
                "EventoId" INTEGER NOT NULL REFERENCES "EventosGallera" ("Id") ON DELETE CASCADE,
                "PeleaId" INTEGER NOT NULL REFERENCES "PeleasCombate" ("Id") ON DELETE CASCADE,
                "AporteRojoId" INTEGER NOT NULL REFERENCES "AportesApuestas" ("Id") ON DELETE RESTRICT,
                "AporteAzulId" INTEGER NOT NULL REFERENCES "AportesApuestas" ("Id") ON DELETE RESTRICT,
                "MontoEmparejadoSoles" NUMERIC(12, 2) NOT NULL,
                "FechaEmparejamiento" TIMESTAMPTZ NOT NULL,
                "Estado" INTEGER NOT NULL,
                "MontoComisionSoles" NUMERIC(12, 2) NOT NULL,
                "FechaLiquidacion" TIMESTAMPTZ
            );
            CREATE INDEX IF NOT EXISTS "IX_EmparejamientosApuestas_EventoId_PeleaId"
                ON "EmparejamientosApuestas" ("EventoId", "PeleaId");
            CREATE INDEX IF NOT EXISTS "IX_EmparejamientosApuestas_PeleaId"
                ON "EmparejamientosApuestas" ("PeleaId");
            CREATE INDEX IF NOT EXISTS "IX_EmparejamientosApuestas_AporteRojoId"
                ON "EmparejamientosApuestas" ("AporteRojoId");
            CREATE INDEX IF NOT EXISTS "IX_EmparejamientosApuestas_AporteAzulId"
                ON "EmparejamientosApuestas" ("AporteAzulId");
            CREATE INDEX IF NOT EXISTS "IX_AportesApuestas_Pelea_Lado_Estado_Fecha"
                ON "AportesApuestas" ("PeleaId", "Lado", "Estado", "FechaRegistro");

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
            CREATE INDEX IF NOT EXISTS "IX_GallosCombate_EventoId_EstadoSanitario"
                ON "GallosCombate" ("EventoId", "EstadoSanitario");
            DO $$
            BEGIN
                CREATE UNIQUE INDEX IF NOT EXISTS "IX_PeleasCombate_EventoId_NumeroPelea"
                    ON "PeleasCombate" ("EventoId", "NumeroPelea");
            EXCEPTION WHEN unique_violation THEN
                RAISE NOTICE 'No se creo el indice unico de NumeroPelea por evento: existen registros previos duplicados.';
            END $$;
            """
        );

        using (var flujoMigracion = typeof(Program).Assembly.GetManifestResourceStream(
            "SilogisApi.Migraciones.AgregarControlRelojYDictamen.sql")
            ?? throw new InvalidOperationException("No se encontró la migración del reloj y dictámenes del juez."))
        using (var lectorMigracion = new StreamReader(flujoMigracion))
        {
            var sqlMigracion = await lectorMigracion.ReadToEndAsync();
            await context.Database.ExecuteSqlRawAsync(sqlMigracion);
        }

        using (var flujoMigracion = typeof(Program).Assembly.GetManifestResourceStream(
            "SilogisApi.Migraciones.OptimizarConcurrenciaYConsultas.sql")
            ?? throw new InvalidOperationException("No se encontro la migracion de concurrencia y consultas."))
        using (var lectorMigracion = new StreamReader(flujoMigracion))
        {
            var sqlMigracion = await lectorMigracion.ReadToEndAsync();
            await context.Database.ExecuteSqlRawAsync(sqlMigracion);
        }

        using (var flujoMigracion = typeof(Program).Assembly.GetManifestResourceStream(
            "SilogisApi.Migraciones.MejorarApuestasIdempotenciaYCaja.sql")
            ?? throw new InvalidOperationException("No se encontró la migración de mejoras para apuestas."))
        using (var lectorMigracion = new StreamReader(flujoMigracion))
        {
            var sqlMigracion = await lectorMigracion.ReadToEndAsync();
            await context.Database.ExecuteSqlRawAsync(sqlMigracion);
        }

        await context.Database.ExecuteSqlRawAsync(
            @"UPDATE ""UsuariosSistema"" SET ""Rol"" = 3 WHERE ""Rol"" = 4;"
        );
        await context.Database.ExecuteSqlRawAsync(
            @"UPDATE ""UsuariosSistema"" SET ""Rol"" = 7 WHERE ""Rol"" IN (6, 8, 9, 10, 11);"
        );

        await context.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS "EmpresasColiseo" (
                "Id" SERIAL PRIMARY KEY,
                "CodigoAcceso" VARCHAR(24) NOT NULL,
                "NombreComercial" VARCHAR(150) NOT NULL,
                "RazonSocial" VARCHAR(180),
                "Ruc" VARCHAR(11),
                "Ciudad" VARCHAR(80) NOT NULL DEFAULT 'Lima',
                "Direccion" VARCHAR(200),
                "Telefono" VARCHAR(20),
                "CorreoContacto" VARCHAR(150),
                "Activa" BOOLEAN NOT NULL DEFAULT TRUE,
                "FechaRegistro" TIMESTAMPTZ NOT NULL DEFAULT NOW()
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_EmpresasColiseo_CodigoAcceso"
                ON "EmpresasColiseo" ("CodigoAcceso");
            INSERT INTO "EmpresasColiseo" (
                "Id", "CodigoAcceso", "NombreComercial", "Ciudad", "Activa", "FechaRegistro"
            )
            VALUES (1, 'COL-PRINCIPAL', 'Coliseo Principal', 'Lima', TRUE, NOW())
            ON CONFLICT ("Id") DO NOTHING;
            SELECT setval(
                pg_get_serial_sequence('"EmpresasColiseo"', 'Id'),
                GREATEST((SELECT COALESCE(MAX("Id"), 1) FROM "EmpresasColiseo"), 1),
                TRUE
            );

            ALTER TABLE "EmpresasColiseo"
                ADD COLUMN IF NOT EXISTS "PuestosCongeladosJson" VARCHAR(400);

            ALTER TABLE "UsuariosSistema"
                ADD COLUMN IF NOT EXISTS "EmpresaId" INTEGER NOT NULL DEFAULT 1;
            ALTER TABLE "UsuariosSistema"
                ADD COLUMN IF NOT EXISTS "DocumentoIdentidad" VARCHAR(20);
            ALTER TABLE "UsuariosSistema"
                ADD COLUMN IF NOT EXISTS "Telefono" VARCHAR(25);
            ALTER TABLE "UsuariosSistema"
                ADD COLUMN IF NOT EXISTS "CorreoElectronico" VARCHAR(150);
            ALTER TABLE "UsuariosSistema"
                ADD COLUMN IF NOT EXISTS "ClerkUsuarioId" VARCHAR(120);
            ALTER TABLE "UsuariosSistema"
                ADD COLUMN IF NOT EXISTS "ProveedorAutenticacion" VARCHAR(30) NOT NULL DEFAULT 'Local';
            ALTER TABLE "UsuariosSistema"
                ADD COLUMN IF NOT EXISTS "FotoPerfilUrl" VARCHAR(500);
            ALTER TABLE "UsuariosSistema"
                ADD COLUMN IF NOT EXISTS "CodigoRecuperacionHash" TEXT;
            ALTER TABLE "UsuariosSistema"
                ADD COLUMN IF NOT EXISTS "CodigoRecuperacionSalt" TEXT;
            ALTER TABLE "UsuariosSistema"
                ADD COLUMN IF NOT EXISTS "CodigoRecuperacionExpira" TIMESTAMPTZ;

            DROP INDEX IF EXISTS "IX_UsuariosSistema_NombreUsuario";
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_UsuariosSistema_EmpresaId_NombreUsuario"
                ON "UsuariosSistema" ("EmpresaId", "NombreUsuario");
            CREATE INDEX IF NOT EXISTS "IX_UsuariosSistema_EmpresaId_Activo"
                ON "UsuariosSistema" ("EmpresaId", "Activo");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_UsuariosSistema_ClerkUsuarioId"
                ON "UsuariosSistema" ("ClerkUsuarioId")
                WHERE "ClerkUsuarioId" IS NOT NULL;
            CREATE INDEX IF NOT EXISTS "IX_UsuariosSistema_CorreoElectronico"
                ON "UsuariosSistema" ("CorreoElectronico");

            ALTER TABLE "EventosGallera"
                ADD COLUMN IF NOT EXISTS "EmpresaId" INTEGER NOT NULL DEFAULT 1;
            ALTER TABLE "EventosGallera"
                ADD COLUMN IF NOT EXISTS "NumeroEvento" INTEGER NOT NULL DEFAULT 1;
            ALTER TABLE "EventosGallera"
                ADD COLUMN IF NOT EXISTS "CodigoPublico" VARCHAR(24) NOT NULL DEFAULT '';
            ALTER TABLE "EventosGallera"
                ADD COLUMN IF NOT EXISTS "BlindadoPorDuenio" BOOLEAN NOT NULL DEFAULT FALSE;

            WITH numerados AS (
                SELECT "Id", ROW_NUMBER() OVER (PARTITION BY "EmpresaId" ORDER BY "Id") AS fila
                FROM "EventosGallera"
            )
            UPDATE "EventosGallera" e
            SET "NumeroEvento" = n.fila
            FROM numerados n
            WHERE e."Id" = n."Id"
              AND (e."NumeroEvento" <= 1 OR EXISTS (
                  SELECT 1 FROM "EventosGallera" dup
                  WHERE dup."EmpresaId" = e."EmpresaId"
                    AND dup."NumeroEvento" = e."NumeroEvento"
                    AND dup."Id" <> e."Id"
              ));

            UPDATE "EventosGallera"
            SET "CodigoPublico" = 'ev_' || UPPER(SUBSTRING(MD5("Id"::text || "Fecha"::text), 1, 8))
            WHERE COALESCE("CodigoPublico", '') = '';

            CREATE UNIQUE INDEX IF NOT EXISTS "IX_EventosGallera_EmpresaId_NumeroEvento"
                ON "EventosGallera" ("EmpresaId", "NumeroEvento");
            CREATE INDEX IF NOT EXISTS "IX_EventosGallera_CodigoPublico"
                ON "EventosGallera" ("CodigoPublico");
            CREATE INDEX IF NOT EXISTS "IX_EventosGallera_EmpresaId_Fecha"
                ON "EventosGallera" ("EmpresaId", "Fecha");

            ALTER TABLE "RegistrosAuditoria" ADD COLUMN IF NOT EXISTS "EmpresaId" INTEGER NOT NULL DEFAULT 1;
            DO $$
            BEGIN
                IF to_regclass('public."Trabas"') IS NOT NULL THEN
                    ALTER TABLE "Trabas" ADD COLUMN IF NOT EXISTS "EmpresaId" INTEGER NOT NULL DEFAULT 1;
                    ALTER TABLE "Trabas" ADD COLUMN IF NOT EXISTS "Suspendida" BOOLEAN NOT NULL DEFAULT FALSE;
                    ALTER TABLE "Trabas" ADD COLUMN IF NOT EXISTS "MotivoSuspension" VARCHAR(300);
                    ALTER TABLE "Trabas" ADD COLUMN IF NOT EXISTS "FechaSuspension" TIMESTAMPTZ;
                END IF;
            END $$;
            ALTER TABLE "Galpones" ADD COLUMN IF NOT EXISTS "EmpresaId" INTEGER NOT NULL DEFAULT 1;
            ALTER TABLE "GallosCombate" ADD COLUMN IF NOT EXISTS "EmpresaId" INTEGER NOT NULL DEFAULT 1;
            ALTER TABLE "PeleasCombate" ADD COLUMN IF NOT EXISTS "EmpresaId" INTEGER NOT NULL DEFAULT 1;
            ALTER TABLE "DictamenesPelea" ADD COLUMN IF NOT EXISTS "EmpresaId" INTEGER NOT NULL DEFAULT 1;
            ALTER TABLE "VentasTaquilla" ADD COLUMN IF NOT EXISTS "EmpresaId" INTEGER NOT NULL DEFAULT 1;
            ALTER TABLE "MovimientosTesoreria" ADD COLUMN IF NOT EXISTS "EmpresaId" INTEGER NOT NULL DEFAULT 1;
            ALTER TABLE "CortesCajaTesoreria" ADD COLUMN IF NOT EXISTS "EmpresaId" INTEGER NOT NULL DEFAULT 1;
            ALTER TABLE "AportesApuestas" ADD COLUMN IF NOT EXISTS "EmpresaId" INTEGER NOT NULL DEFAULT 1;
            ALTER TABLE "EmparejamientosApuestas" ADD COLUMN IF NOT EXISTS "EmpresaId" INTEGER NOT NULL DEFAULT 1;

            DO $$
            BEGIN
                IF to_regclass('public."Trabas"') IS NOT NULL THEN
                    UPDATE "Trabas" t SET "EmpresaId" = e."EmpresaId" FROM "EventosGallera" e WHERE t."EventoId" = e."Id" AND t."EmpresaId" <> e."EmpresaId";
                    CREATE INDEX IF NOT EXISTS "IX_Trabas_EmpresaId_EventoId" ON "Trabas" ("EmpresaId", "EventoId");
                END IF;
            END $$;
            UPDATE "Galpones" g SET "EmpresaId" = e."EmpresaId" FROM "EventosGallera" e WHERE g."EventoId" = e."Id" AND g."EmpresaId" <> e."EmpresaId";
            UPDATE "GallosCombate" g SET "EmpresaId" = e."EmpresaId" FROM "EventosGallera" e WHERE g."EventoId" = e."Id" AND g."EmpresaId" <> e."EmpresaId";
            UPDATE "PeleasCombate" p SET "EmpresaId" = e."EmpresaId" FROM "EventosGallera" e WHERE p."EventoId" = e."Id" AND p."EmpresaId" <> e."EmpresaId";
            UPDATE "DictamenesPelea" d SET "EmpresaId" = p."EmpresaId" FROM "PeleasCombate" p WHERE d."PeleaId" = p."Id" AND d."EmpresaId" <> p."EmpresaId";
            UPDATE "VentasTaquilla" v SET "EmpresaId" = e."EmpresaId" FROM "EventosGallera" e WHERE v."EventoId" = e."Id" AND v."EmpresaId" <> e."EmpresaId";
            DO $$
            BEGIN
                IF NOT EXISTS (
                    SELECT 1 FROM pg_trigger WHERE tgname = 'trg_inmutable_movimientos_tesoreria'
                ) THEN
                    UPDATE "MovimientosTesoreria" m SET "EmpresaId" = e."EmpresaId" FROM "EventosGallera" e WHERE m."EventoId" = e."Id" AND m."EmpresaId" <> e."EmpresaId";
                END IF;
                IF NOT EXISTS (
                    SELECT 1 FROM pg_trigger WHERE tgname = 'trg_inmutable_cortes_caja_tesoreria'
                ) THEN
                    UPDATE "CortesCajaTesoreria" c SET "EmpresaId" = e."EmpresaId" FROM "EventosGallera" e WHERE c."EventoId" = e."Id" AND c."EmpresaId" <> e."EmpresaId";
                END IF;
            END $$;
            UPDATE "AportesApuestas" a SET "EmpresaId" = e."EmpresaId" FROM "EventosGallera" e WHERE a."EventoId" = e."Id" AND a."EmpresaId" <> e."EmpresaId";
            UPDATE "EmparejamientosApuestas" ep SET "EmpresaId" = e."EmpresaId" FROM "EventosGallera" e WHERE ep."EventoId" = e."Id" AND ep."EmpresaId" <> e."EmpresaId";
            UPDATE "RegistrosAuditoria" r SET "EmpresaId" = e."EmpresaId" FROM "EventosGallera" e WHERE r."EventoId" = e."Id" AND r."EmpresaId" <> e."EmpresaId";

            CREATE INDEX IF NOT EXISTS "IX_Galpones_EmpresaId_EventoId" ON "Galpones" ("EmpresaId", "EventoId");
            CREATE INDEX IF NOT EXISTS "IX_GallosCombate_EmpresaId_EventoId" ON "GallosCombate" ("EmpresaId", "EventoId");
            CREATE INDEX IF NOT EXISTS "IX_PeleasCombate_EmpresaId_EventoId" ON "PeleasCombate" ("EmpresaId", "EventoId");
            CREATE INDEX IF NOT EXISTS "IX_DictamenesPelea_EmpresaId_PeleaId" ON "DictamenesPelea" ("EmpresaId", "PeleaId");
            CREATE INDEX IF NOT EXISTS "IX_VentasTaquilla_EmpresaId_EventoId" ON "VentasTaquilla" ("EmpresaId", "EventoId");
            CREATE INDEX IF NOT EXISTS "IX_MovimientosTesoreria_EmpresaId_EventoId" ON "MovimientosTesoreria" ("EmpresaId", "EventoId");
            CREATE INDEX IF NOT EXISTS "IX_CortesCajaTesoreria_EmpresaId_EventoId" ON "CortesCajaTesoreria" ("EmpresaId", "EventoId");
            CREATE INDEX IF NOT EXISTS "IX_AportesApuestas_EmpresaId_EventoId" ON "AportesApuestas" ("EmpresaId", "EventoId");
            CREATE INDEX IF NOT EXISTS "IX_EmparejamientosApuestas_EmpresaId_EventoId" ON "EmparejamientosApuestas" ("EmpresaId", "EventoId");
            CREATE INDEX IF NOT EXISTS "IX_RegistrosAuditoria_EmpresaId_FechaRegistro" ON "RegistrosAuditoria" ("EmpresaId", "FechaRegistro");

            DO $$
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'FK_UsuariosSistema_EmpresasColiseo_EmpresaId') THEN
                    ALTER TABLE "UsuariosSistema"
                        ADD CONSTRAINT "FK_UsuariosSistema_EmpresasColiseo_EmpresaId"
                        FOREIGN KEY ("EmpresaId") REFERENCES "EmpresasColiseo" ("Id") ON DELETE RESTRICT;
                END IF;
                IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'FK_EventosGallera_EmpresasColiseo_EmpresaId') THEN
                    ALTER TABLE "EventosGallera"
                        ADD CONSTRAINT "FK_EventosGallera_EmpresasColiseo_EmpresaId"
                        FOREIGN KEY ("EmpresaId") REFERENCES "EmpresasColiseo" ("Id") ON DELETE RESTRICT;
                END IF;
            END $$;

            CREATE TABLE IF NOT EXISTS "InvitacionesPersonal" (
                "Id" SERIAL PRIMARY KEY,
                "EmpresaId" INTEGER NOT NULL,
                "UsuarioSistemaId" INTEGER NOT NULL,
                "CorreoDestino" VARCHAR(150) NOT NULL,
                "TokenHash" TEXT NOT NULL,
                "TokenSalt" TEXT NOT NULL,
                "Estado" VARCHAR(20) NOT NULL DEFAULT 'Pendiente',
                "IntentosEnvio" INTEGER NOT NULL DEFAULT 0,
                "UltimoErrorEnvio" TEXT,
                "FechaCreacion" TIMESTAMPTZ NOT NULL,
                "FechaEnvio" TIMESTAMPTZ,
                "FechaExpiracion" TIMESTAMPTZ NOT NULL,
                "FechaAceptacion" TIMESTAMPTZ,
                "EnviadoPorUsuarioId" INTEGER NOT NULL
            );

            CREATE INDEX IF NOT EXISTS "IX_InvitacionesPersonal_Empresa_Usuario"
                ON "InvitacionesPersonal" ("EmpresaId", "UsuarioSistemaId");
            CREATE INDEX IF NOT EXISTS "IX_InvitacionesPersonal_Estado_Expira"
                ON "InvitacionesPersonal" ("Estado", "FechaExpiracion");
            """
        );

        // Pantalla TV pública: regenera con entropía criptográfica los códigos con formato antiguo
        // antes de exigir unicidad global, y luego aplica la revocación permanente.
        var codigosEventos = await context.Database
            .SqlQueryRaw<RegistroCodigoPublicoEvento>(
                "SELECT \"Id\", \"CodigoPublico\" FROM \"EventosGallera\"")
            .ToListAsync();
        var codigosEnUso = new HashSet<string>(
            codigosEventos
                .Select(registro => registro.CodigoPublico ?? string.Empty)
                .Where(CodigoPublicoEvento.EsValido),
            StringComparer.Ordinal);
        foreach (var registro in codigosEventos.Where(r => !CodigoPublicoEvento.EsValido(r.CodigoPublico)))
        {
            string nuevoCodigo;
            do
            {
                nuevoCodigo = CodigoPublicoEvento.Generar();
            }
            while (!codigosEnUso.Add(nuevoCodigo));

            await context.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE \"EventosGallera\" SET \"CodigoPublico\" = {nuevoCodigo} WHERE \"Id\" = {registro.Id}");
        }

        using (var flujoMigracion = typeof(Program).Assembly.GetManifestResourceStream(
            "SilogisApi.Migraciones.BlindarPantallaTvPublica.sql")
            ?? throw new InvalidOperationException("No se encontró la migración de la pantalla TV pública."))
        using (var lectorMigracion = new StreamReader(flujoMigracion))
        {
            var sqlMigracion = await lectorMigracion.ReadToEndAsync();
            await context.Database.ExecuteSqlRawAsync(sqlMigracion);
        }

        using (var flujoMigracion = typeof(Program).Assembly.GetManifestResourceStream(
            "SilogisApi.Migraciones.AgregarPactosApuestasP2P.sql")
            ?? throw new InvalidOperationException("No se encontró la migración de pactos de apuestas P2P."))
        using (var lectorMigracion = new StreamReader(flujoMigracion))
        {
            var sqlMigracion = await lectorMigracion.ReadToEndAsync();
            await context.Database.ExecuteSqlRawAsync(sqlMigracion);
        }

        using (var flujoMigracion = typeof(Program).Assembly.GetManifestResourceStream(
            "SilogisApi.Migraciones.MejorarModuloTesoreriaInmutable.sql")
            ?? throw new InvalidOperationException("No se encontró la migración del módulo inmutable de Tesorería."))
        using (var lectorMigracion = new StreamReader(flujoMigracion))
        {
            var sqlMigracion = await lectorMigracion.ReadToEndAsync();
            await context.Database.ExecuteSqlRawAsync(sqlMigracion);
        }

        using (var flujoMigracion = typeof(Program).Assembly.GetManifestResourceStream(
            "SilogisApi.Migraciones.VentanasApuestasYConexionRelacional.sql")
            ?? throw new InvalidOperationException("No se encontró la migración de ventanas de apuestas y conexión relacional."))
        using (var lectorMigracion = new StreamReader(flujoMigracion))
        {
            var sqlMigracion = await lectorMigracion.ReadToEndAsync();
            await context.Database.ExecuteSqlRawAsync(sqlMigracion);
        }

        using (var flujoMigracion = typeof(Program).Assembly.GetManifestResourceStream(
            "SilogisApi.Migraciones.SepararDueniosYPersonalEvento.sql")
            ?? throw new InvalidOperationException("No se encontró la migración de separación de dueños y personal por evento."))
        using (var lectorMigracion = new StreamReader(flujoMigracion))
        {
            var sqlMigracion = await lectorMigracion.ReadToEndAsync();
            await context.Database.ExecuteSqlRawAsync(sqlMigracion);
        }

        using (var flujoMigracion = typeof(Program).Assembly.GetManifestResourceStream(
            "SilogisApi.Migraciones.AgregarPanelPropietarioPlataforma.sql")
            ?? throw new InvalidOperationException("No se encontró la migración del panel de propietario de la plataforma."))
        using (var lectorMigracion = new StreamReader(flujoMigracion))
        {
            var sqlMigracion = await lectorMigracion.ReadToEndAsync();
            await context.Database.ExecuteSqlRawAsync(sqlMigracion);
        }

        using (var flujoMigracion = typeof(Program).Assembly.GetManifestResourceStream(
            "SilogisApi.Migraciones.AgregarSuspensionGalpones.sql")
            ?? throw new InvalidOperationException("No se encontró la migración de suspensión de galpones."))
        using (var lectorMigracion = new StreamReader(flujoMigracion))
        {
            var sqlMigracion = await lectorMigracion.ReadToEndAsync();
            await context.Database.ExecuteSqlRawAsync(sqlMigracion);
        }

        using (var flujoMigracion = typeof(Program).Assembly.GetManifestResourceStream(
            "SilogisApi.Migraciones.ConsolidarIntegridadRelacionalCompleta.sql")
            ?? throw new InvalidOperationException("No se encontró la migración de consolidación de integridad relacional."))
        using (var lectorMigracion = new StreamReader(flujoMigracion))
        {
            var sqlMigracion = await lectorMigracion.ReadToEndAsync();
            await context.Database.ExecuteSqlRawAsync(sqlMigracion);
        }

        using (var flujoMigracion = typeof(Program).Assembly.GetManifestResourceStream(
            "SilogisApi.Migraciones.CorregirAuditoriaIntegralProduccion.sql")
            ?? throw new InvalidOperationException("No se encontró la migración de correcciones de auditoría integral."))
        using (var lectorMigracion = new StreamReader(flujoMigracion))
        {
            var sqlMigracion = await lectorMigracion.ReadToEndAsync();
            await context.Database.ExecuteSqlRawAsync(sqlMigracion);
        }

        using (var flujoMigracion = typeof(Program).Assembly.GetManifestResourceStream(
            "SilogisApi.Migraciones.AgregarSesionUnicaYAccesoRapidoDispositivo.sql")
            ?? throw new InvalidOperationException("No se encontró la migración de sesión única y acceso rápido por dispositivo."))
        using (var lectorMigracion = new StreamReader(flujoMigracion))
        {
            var sqlMigracion = await lectorMigracion.ReadToEndAsync();
            await context.Database.ExecuteSqlRawAsync(sqlMigracion);
        }

        using (var flujoMigracion = typeof(Program).Assembly.GetManifestResourceStream(
            "SilogisApi.Migraciones.AgregarPagosInscripcion.sql")
            ?? throw new InvalidOperationException("No se encontró la migración de pagos de inscripción."))
        using (var lectorMigracion = new StreamReader(flujoMigracion))
        {
            var sqlMigracion = await lectorMigracion.ReadToEndAsync();
            await context.Database.ExecuteSqlRawAsync(sqlMigracion);
        }

        using (var flujoMigracion = typeof(Program).Assembly.GetManifestResourceStream(
            "SilogisApi.Migraciones.EndurecerIntegridadYAuth.sql")
            ?? throw new InvalidOperationException("No se encontró la migración de endurecimiento relacional y de autenticación."))
        using (var lectorMigracion = new StreamReader(flujoMigracion))
        {
            var sqlMigracion = await lectorMigracion.ReadToEndAsync();
            await context.Database.ExecuteSqlRawAsync(sqlMigracion);
        }

        using (var flujoMigracion = typeof(Program).Assembly.GetManifestResourceStream(
            "SilogisApi.Migraciones.AgregarUsuarioComunYSolicitudDuenio.sql")
            ?? throw new InvalidOperationException("No se encontró la migración de usuarios comunes y solicitud de dueño."))
        using (var lectorMigracion = new StreamReader(flujoMigracion))
        {
            var sqlMigracion = await lectorMigracion.ReadToEndAsync();
            await context.Database.ExecuteSqlRawAsync(sqlMigracion);
        }

        using (var flujoMigracion = typeof(Program).Assembly.GetManifestResourceStream(
            "SilogisApi.Migraciones.AmpliarDatosSolicitudDuenio.sql")
            ?? throw new InvalidOperationException("No se encontró la migración de datos de solicitud de dueño."))
        using (var lectorMigracion = new StreamReader(flujoMigracion))
        {
            var sqlMigracion = await lectorMigracion.ReadToEndAsync();
            await context.Database.ExecuteSqlRawAsync(sqlMigracion);
        }

        using (var flujoMigracion = typeof(Program).Assembly.GetManifestResourceStream(
            "SilogisApi.Migraciones.ConfigurarContactosSoportePlataforma.sql")
            ?? throw new InvalidOperationException("No se encontró la migración de contactos de soporte de la plataforma."))
        using (var lectorMigracion = new StreamReader(flujoMigracion))
        {
            var sqlMigracion = await lectorMigracion.ReadToEndAsync();
            await context.Database.ExecuteSqlRawAsync(sqlMigracion);
        }

        // Esquema para ActasDepuracionDatos y soporte seguro de depuración controlada dentro de transacción autorizada
        await context.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS "ActasDepuracionDatos" (
                "Id" SERIAL PRIMARY KEY,
                "CodigoActa" VARCHAR(40) NOT NULL,
                "Ambito" VARCHAR(30) NOT NULL,
                "TipoOperacion" VARCHAR(60) NOT NULL,
                "EmpresaId" INTEGER REFERENCES "EmpresasColiseo" ("Id") ON DELETE SET NULL,
                "NombreEmpresa" VARCHAR(160) NOT NULL,
                "CodigoColiseo" VARCHAR(30) NOT NULL,
                "RucEmpresa" VARCHAR(15),
                "EjecutadoPorId" INTEGER NOT NULL,
                "EjecutadoPorUsuario" VARCHAR(80) NOT NULL,
                "EjecutadoPorNombre" VARCHAR(140) NOT NULL,
                "EjecutadoPorRol" VARCHAR(50) NOT NULL,
                "Motivo" VARCHAR(300) NOT NULL,
                "FechaEjecucionUtc" TIMESTAMPTZ NOT NULL,
                "TotalEventosAntes" INTEGER NOT NULL DEFAULT 0,
                "TotalEventosEliminados" INTEGER NOT NULL DEFAULT 0,
                "TotalEventosConservados" INTEGER NOT NULL DEFAULT 0,
                "TotalUsuariosEliminados" INTEGER NOT NULL DEFAULT 0,
                "TotalEmpresasEliminadas" INTEGER NOT NULL DEFAULT 0,
                "TotalRegistrosEliminados" INTEGER NOT NULL DEFAULT 0,
                "TotalTaquillaEliminadaSoles" NUMERIC(18, 2) NOT NULL DEFAULT 0.00,
                "TotalComisionesEliminadasSoles" NUMERIC(18, 2) NOT NULL DEFAULT 0.00,
                "TotalMovimientosNetoSoles" NUMERIC(18, 2) NOT NULL DEFAULT 0.00,
                "DetalleJson" TEXT NOT NULL DEFAULT '{{}}',
                "HuellaSha256" VARCHAR(64) NOT NULL
            );

            CREATE UNIQUE INDEX IF NOT EXISTS "IX_ActasDepuracionDatos_CodigoActa"
                ON "ActasDepuracionDatos" ("CodigoActa");
            CREATE INDEX IF NOT EXISTS "IX_ActasDepuracionDatos_EmpresaId_FechaEjecucionUtc"
                ON "ActasDepuracionDatos" ("EmpresaId", "FechaEjecucionUtc");
            CREATE INDEX IF NOT EXISTS "IX_ActasDepuracionDatos_Ambito_FechaEjecucionUtc"
                ON "ActasDepuracionDatos" ("Ambito", "FechaEjecucionUtc");

            DO $$
            BEGIN
                IF EXISTS (
                    SELECT 1 FROM pg_constraint
                    WHERE conname = 'FK_BitacoraPlataforma_UsuariosSistema_UsuarioAfectadoId'
                ) THEN
                    ALTER TABLE "BitacoraPlataforma"
                        DROP CONSTRAINT "FK_BitacoraPlataforma_UsuariosSistema_UsuarioAfectadoId";
                END IF;
                IF to_regclass('public."BitacoraPlataforma"') IS NOT NULL THEN
                    ALTER TABLE "BitacoraPlataforma"
                        ADD CONSTRAINT "FK_BitacoraPlataforma_UsuariosSistema_UsuarioAfectadoId"
                        FOREIGN KEY ("UsuarioAfectadoId") REFERENCES "UsuariosSistema" ("Id") ON DELETE SET NULL;
                END IF;
            END $$;

            -- Mantiene la inmutabilidad en operaciones normales y solo permite borrar en depuración transaccional autorizada
            CREATE OR REPLACE FUNCTION fn_bloquear_mutacion_auditoria()
            RETURNS TRIGGER
            LANGUAGE plpgsql
            AS $$
            BEGIN
                IF current_setting('app.depuracion_autorizada', true) = 'on' THEN
                    IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;
                    RETURN NEW;
                END IF;

                IF TG_OP = 'DELETE' THEN
                    RAISE EXCEPTION 'Los registros de auditoria son inmutables y no pueden eliminarse.'
                        USING ERRCODE = '22000';
                END IF;

                IF TG_OP = 'UPDATE' THEN
                    IF NEW."EventoId" IS NULL AND OLD."EventoId" IS NOT NULL
                       AND NEW."EmpresaId" = OLD."EmpresaId"
                       AND NEW."UsuarioSistemaId" = OLD."UsuarioSistemaId"
                       AND NEW."Modulo" = OLD."Modulo"
                       AND NEW."Accion" = OLD."Accion"
                       AND NEW."MontoRegistradoSoles" = OLD."MontoRegistradoSoles" THEN
                        RETURN NEW;
                    END IF;

                    RAISE EXCEPTION 'Los registros de auditoria son inmutables y no pueden modificarse.'
                        USING ERRCODE = '22000';
                END IF;

                RETURN NEW;
            END;
            $$;

            CREATE OR REPLACE FUNCTION fn_bloquear_mutacion_tesoreria()
            RETURNS TRIGGER
            LANGUAGE plpgsql
            AS $$
            BEGIN
                IF current_setting('app.depuracion_autorizada', true) = 'on' THEN
                    IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;
                    RETURN NEW;
                END IF;

                RAISE EXCEPTION 'Los registros de tesorería son inmutables y no pueden modificarse ni eliminarse.'
                    USING ERRCODE = '22000';
            END;
            $$;
            """);

        if (builder.Environment.IsDevelopment()
            && (builder.Configuration.GetValue<bool?>("BaseDatos:SembrarCuentasDemoAlInicio") ?? false))
        {
            var authServicio = scope.ServiceProvider.GetRequiredService<IAutenticacionServicio>();
            await authServicio.InicializarUsuariosPredeterminadosAsync();
        }
    }
    catch (Exception ex)
    {
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
        logger.LogError(ex, "Error al inicializar la base de datos o usuarios del sistema.");
        throw;
    }
}
}
else
{
    using var alcance = app.Services.CreateScope();
    var contexto = alcance.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    if (!await contexto.Database.CanConnectAsync())
    {
        throw new InvalidOperationException("La base de datos no esta disponible.");
    }
}

var crearPropietarioCli = args.Any(argumento =>
    string.Equals(argumento, "--crear-propietario", StringComparison.OrdinalIgnoreCase));

if (crearPropietarioCli)
{
    using var alcanceBootstrap = app.Services.CreateScope();
    var authBootstrap = alcanceBootstrap.ServiceProvider.GetRequiredService<IAutenticacionServicio>();
    await authBootstrap.CrearPropietarioProduccionDesdeEntornoAsync();
    return;
}

if (aplicarEsquema)
{
    return;
}

// Configure the HTTP request pipeline.
app.UseForwardedHeaders();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
else
{
    app.UseExceptionHandler(appError =>
    {
        appError.Run(async contexto =>
        {
            var logger = contexto.RequestServices.GetRequiredService<ILogger<Program>>();
            var detalleError = contexto.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>();
            var error = detalleError?.Error;
            if (error is not null)
            {
                logger.LogError(error, "Error interno no controlado en {Ruta}", contexto.Request.Path);
            }

            var esErrorBaseDatosTransitorio = EsErrorBaseDatosTransitorio(error);

            contexto.Response.StatusCode = esErrorBaseDatosTransitorio
                ? StatusCodes.Status503ServiceUnavailable
                : StatusCodes.Status500InternalServerError;
            contexto.Response.ContentType = "application/json; charset=utf-8";
            await contexto.Response.WriteAsJsonAsync(new
            {
                mensaje = esErrorBaseDatosTransitorio
                    ? "El servidor está experimentando alta demanda temporal. Intente nuevamente en unos segundos."
                    : "Ocurrió un error interno en el servidor. Intente nuevamente más tarde."
            });
        });
    });
    app.UseHsts();
    if (builder.Configuration.GetValue<bool?>("Seguridad:ExigirHttpsEnProduccion") ?? false)
    {
        app.Use(async (contexto, siguiente) =>
        {
            var esRutaSalud = contexto.Request.Path.StartsWithSegments("/health");
            if (!esRutaSalud && !contexto.Request.IsHttps)
            {
                contexto.Response.StatusCode = StatusCodes.Status426UpgradeRequired;
                contexto.Response.ContentType = "application/json; charset=utf-8";
                await contexto.Response.WriteAsJsonAsync(new
                {
                    mensaje = "Esta API requiere conexión cifrada HTTPS o un proxy TLS confiable."
                });
                return;
            }

            await siguiente();
        });
    }
    if (builder.Configuration.GetValue<bool?>("Seguridad:ForzarHttps") ?? true)
    {
        app.UseHttpsRedirection();
    }
}

app.UseResponseCompression();

// Cabeceras de seguridad globales para toda la API; evita cacheo de PII y respuestas sensibles.
app.Use(async (contexto, siguiente) =>
{
    var cabeceras = contexto.Response.Headers;
    var ruta = contexto.Request.Path;

    cabeceras["X-Content-Type-Options"] = "nosniff";
    cabeceras["X-Frame-Options"] = "DENY";
    cabeceras["Referrer-Policy"] = "no-referrer";
    cabeceras["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=(), usb=()";
    cabeceras["Cross-Origin-Opener-Policy"] = "same-origin";

    if (ruta.StartsWithSegments("/api"))
    {
        cabeceras["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";
        cabeceras.CacheControl = "no-store, no-cache, must-revalidate";
        cabeceras.Pragma = "no-cache";
    }

    await siguiente();
});
app.UseRouting();
app.UseCors("OrigenesFrontend");
app.UseRateLimiter();

app.MapControllers();

// Precalienta en segundo plano las llaves JWKS de Clerk una vez iniciado el servidor
app.Lifetime.ApplicationStarted.Register(() =>
{
    _ = Task.Run(async () =>
    {
        try
        {
            using var alcanceJwks = app.Services.CreateScope();
            var servicioAuth = alcanceJwks.ServiceProvider.GetRequiredService<IAutenticacionServicio>();
            await servicioAuth.PrecalentarJwksClerkAsync();
        }
        catch
        {
            // El precalentamiento JWKS es opcional y no debe afectar el ciclo de vida del host.
        }
    });
});

app.MapGet("/health/live", () => Results.Ok(new { estado = "Activo" }));
app.MapGet("/health/ready", async (ApplicationDbContext contexto, ILogger<Program> logger, CancellationToken cancelar) =>
{
    try
    {
        if (!await contexto.Database.CanConnectAsync(cancelar))
        {
            return Results.Json(
                new { estado = "NoDisponible", motivo = "Sin conexión a la base de datos." },
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        if (contexto.Database.IsNpgsql())
        {
            var conexion = contexto.Database.GetDbConnection();
            if (conexion.State != System.Data.ConnectionState.Open)
            {
                await conexion.OpenAsync(cancelar);
            }

            await using var comando = conexion.CreateCommand();
            comando.CommandText = """
                SELECT COUNT(*)::int
                FROM (VALUES
                    ('EmpresasColiseo'),
                    ('UsuariosSistema'),
                    ('EventosGallera'),
                    ('Galpones'),
                    ('GallosCombate'),
                    ('PeleasCombate'),
                    ('VentasTaquilla'),
                    ('MovimientosTesoreria'),
                    ('PagosInscripcion'),
                    ('ActasDepuracionDatos')
                ) AS requeridas(tabla)
                WHERE to_regclass('public."' || requeridas.tabla || '"') IS NULL;
                """;
            var resultado = await comando.ExecuteScalarAsync(cancelar);
            var tablasFaltantes = Convert.ToInt32(resultado ?? 0);
            if (tablasFaltantes > 0)
            {
                logger.LogError(
                    "La verificación de disponibilidad detectó {TablasFaltantes} tablas requeridas ausentes en PostgreSQL.",
                    tablasFaltantes);
                return Results.Json(
                    new { estado = "NoDisponible", motivo = "Esquema incompleto en la base de datos." },
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }
        }

        return Results.Ok(new { estado = "Disponible" });
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Error al verificar disponibilidad de la base de datos en /health/ready.");
        return Results.Json(
            new { estado = "NoDisponible", motivo = "Error al verificar la base de datos." },
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});

app.Run();

static bool EsErrorBaseDatosTransitorio(Exception? error)
{
    for (var actual = error; actual is not null; actual = actual.InnerException)
    {
        if (actual is Npgsql.PostgresException pgEx)
        {
            var codigo = pgEx.SqlState ?? string.Empty;
            // Solo saturación, apagado temporal, interrupción de red o bloqueos recuperables
            return codigo.StartsWith("08", StringComparison.Ordinal)
                || codigo is "40001" or "40P01"
                    or "53000" or "53100" or "53200" or "53300" or "53400"
                    or "57P01" or "57P02" or "57P03";
        }

        if (actual is Npgsql.NpgsqlException npgsqlEx)
        {
            if (npgsqlEx.IsTransient
                || npgsqlEx.InnerException is TimeoutException
                    or System.Net.Sockets.SocketException
                    or IOException)
            {
                return true;
            }
        }

        if (actual is TimeoutException)
        {
            return true;
        }
    }

    return false;
}
