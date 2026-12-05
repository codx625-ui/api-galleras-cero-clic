using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Npgsql;
using SilogisApi.Data;
using SilogisApi.Models;
using SilogisApi.Services;
using Xunit;

namespace PruebasGallera
{
    public class PruebasDepuracionYRetencion
    {
        private static ApplicationDbContext CrearContextoPostgres()
        {
            var cadena = ObtenerCadenaConexionPrueba();
            Assert.False(string.IsNullOrWhiteSpace(cadena));

            var opciones = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql(cadena)
                .Options;
            return new ApplicationDbContext(opciones);
        }

        private static DepuracionDatosServicio CrearServicio(ApplicationDbContext contexto)
        {
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>())
                .Build();
            return new DepuracionDatosServicio(
                contexto,
                new FabricaHttpPrueba(),
                new MemoryCache(new MemoryCacheOptions()),
                config);
        }

        private static async Task<(EmpresaColiseo Empresa, UsuarioSistema Duenio, List<EventoGallera> Eventos)>
            SembrarEmpresaConEventosAsync(ApplicationDbContext contexto, int cantidadEventos, bool inactiva = false)
        {
            var sufijo = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
            var empresa = new EmpresaColiseo
            {
                CodigoAcceso = $"TST-{sufijo}",
                NombreComercial = $"Coliseo Prueba Retencion {sufijo}",
                Ciudad = "Lima",
                Ruc = "20123456789",
                Activa = !inactiva,
                FechaRegistro = DateTimeOffset.UtcNow.AddDays(-90)
            };
            contexto.EmpresasColiseo.Add(empresa);
            await contexto.SaveChangesAsync();

            var duenio = new UsuarioSistema
            {
                EmpresaId = empresa.Id,
                NombreUsuario = $"duenio_{sufijo.ToLowerInvariant()}",
                NombreCompleto = "Dueño Prueba",
                ClaveHash = "hash",
                ClaveSalt = "salt",
                Rol = RolUsuario.Duenio,
                Activo = !inactiva,
                UltimoAcceso = inactiva ? DateTime.UtcNow.AddDays(-90) : DateTime.UtcNow
            };
            contexto.UsuariosSistema.Add(duenio);
            await contexto.SaveChangesAsync();

            var eventos = new List<EventoGallera>();
            for (var i = 1; i <= cantidadEventos; i++)
            {
                var ev = new EventoGallera
                {
                    EmpresaId = empresa.Id,
                    NumeroEvento = i,
                    CodigoPublico = $"ev_tst_{empresa.Id}_{i}_{sufijo.ToLowerInvariant()}",
                    Nombre = $"Evento Historico #{i}",
                    Fecha = DateTimeOffset.UtcNow.AddDays(-(cantidadEventos - i + 1) * 5),
                    Estado = EstadoEvento.Finalizado,
                    PrecioEntradaTaquillaSoles = 25m
                };
                contexto.EventosGallera.Add(ev);
                await contexto.SaveChangesAsync();
                eventos.Add(ev);

                var galpon = new Galpon
                {
                    EmpresaId = empresa.Id,
                    EventoId = ev.Id,
                    NombreGalpon = $"Galpon {i}",
                    NombreDuenio = "Titular"
                };
                contexto.Galpones.Add(galpon);
                await contexto.SaveChangesAsync();

                var galloA = new GalloCombate
                {
                    EmpresaId = empresa.Id,
                    EventoId = ev.Id,
                    GalponId = galpon.Id,
                    NumeroAnillo = $"A{i}-1",
                    PesoGramos = 2100m
                };
                var galloB = new GalloCombate
                {
                    EmpresaId = empresa.Id,
                    EventoId = ev.Id,
                    GalponId = galpon.Id,
                    NumeroAnillo = $"A{i}-2",
                    PesoGramos = 2100m
                };
                contexto.GallosCombate.AddRange(galloA, galloB);
                await contexto.SaveChangesAsync();

                var pelea = new PeleaCombate
                {
                    EmpresaId = empresa.Id,
                    EventoId = ev.Id,
                    NumeroPelea = 1,
                    GalloRojoId = galloA.Id,
                    GalloAzulId = galloB.Id,
                    Estado = EstadoPelea.Finalizada,
                    Resultado = ResultadoPelea.VictoriaRoja
                };
                contexto.PeleasCombate.Add(pelea);

                contexto.VentasTaquilla.Add(new VentaTaquilla
                {
                    EmpresaId = empresa.Id,
                    EventoId = ev.Id,
                    CantidadBoletos = 2,
                    PrecioUnitarioSoles = 25m,
                    TotalSoles = 50m,
                    NombreComprador = "Publico",
                    ClaveIdempotencia = $"taq-{ev.Id}-{sufijo}"
                });

                contexto.MovimientosTesoreria.Add(new MovimientoTesoreria
                {
                    EmpresaId = empresa.Id,
                    EventoId = ev.Id,
                    Tipo = TipoMovimientoTesoreria.Ingreso,
                    Categoria = CatalogosTesoreria.CategoriaComisionApuestas,
                    Concepto = $"Comision Pelea 1 Ev {i}",
                    MontoSoles = 20m,
                    MetodoPago = "Efectivo",
                    UsuarioResponsableId = duenio.Id,
                    NombreUsuarioResponsable = duenio.NombreUsuario,
                    RolResponsable = "Tesorería"
                });

                await contexto.SaveChangesAsync();
            }

            return (empresa, duenio, eventos);
        }

        [Fact]
        public async Task DepuracionManual_ConCincoEventos_DebeConservarSoloLosDosMasRecientesYGenerarActa()
        {
            await using var contexto = CrearContextoPostgres();
            await PruebasHardeningYSeguridad.AsegurarEsquemaPostgresAsync(contexto);
            await using var transaccion = await contexto.Database.BeginTransactionAsync();
            try
            {
                var (empresa, duenio, _) = await SembrarEmpresaConEventosAsync(contexto, 5);
                var servicio = CrearServicio(contexto);

                var previa = await servicio.ObtenerPreviaEmpresaAsync(empresa.Id);
                Assert.Equal(5, previa.TotalEventosActuales);
                Assert.Equal(3, previa.EventosExcedentes);
                Assert.Equal(2, previa.EventosConservar.Count);

                var acta = await servicio.EjecutarDepuracionEmpresaAsync(
                    empresa.Id,
                    duenio,
                    new PeticionEjecutarDepuracionEmpresaDto
                    {
                        Modo = "ConservarUltimosDos",
                        TextoConfirmacion = "ELIMINAR",
                        Motivo = "Limpieza a 2 eventos activos"
                    });

                Assert.StartsWith("BLQ-", acta.CodigoActa);
                Assert.Equal(3, acta.TotalEventosEliminados);
                Assert.Equal(2, acta.TotalEventosConservados);
                Assert.Equal(150m, acta.TotalTaquillaEliminadaSoles);
                Assert.Equal(60m, acta.TotalComisionesEliminadasSoles);
                Assert.False(string.IsNullOrWhiteSpace(acta.HuellaSha256));

                var eventosRestantes = await contexto.EventosGallera
                    .Where(e => e.EmpresaId == empresa.Id)
                    .OrderBy(e => e.NumeroEvento)
                    .ToListAsync();
                Assert.Equal(2, eventosRestantes.Count);
                Assert.Equal(new[] { 4, 5 }, eventosRestantes.Select(e => e.NumeroEvento).ToArray());
                Assert.Equal(2, await contexto.Galpones.CountAsync(g => g.EmpresaId == empresa.Id));
                Assert.Equal(4, await contexto.GallosCombate.CountAsync(g => g.EmpresaId == empresa.Id));

                var actasEmpresa = await contexto.ActasDepuracionDatos
                    .Where(a => a.EmpresaId == empresa.Id)
                    .ToListAsync();
                Assert.Single(actasEmpresa);
            }
            finally
            {
                await transaccion.RollbackAsync();
            }
        }

        [Fact]
        public async Task RetencionAutomatica_ConTresEventos_DebeEliminarElMasAntiguoYDejarDos()
        {
            await using var contexto = CrearContextoPostgres();
            await PruebasHardeningYSeguridad.AsegurarEsquemaPostgresAsync(contexto);
            await using var transaccion = await contexto.Database.BeginTransactionAsync();
            try
            {
                var (empresa, duenio, _) = await SembrarEmpresaConEventosAsync(contexto, 3);
                var servicio = CrearServicio(contexto);

                var acta = await servicio.AplicarRetencionAutomaticaDosEventosAsync(
                    empresa.Id,
                    duenio.Id,
                    duenio.NombreUsuario,
                    duenio.NombreCompleto,
                    "Dueño");

                Assert.NotNull(acta);
                Assert.Equal(1, acta!.TotalEventosEliminados);
                Assert.Equal(2, acta.TotalEventosConservados);

                var restantes = await contexto.EventosGallera
                    .Where(e => e.EmpresaId == empresa.Id)
                    .OrderBy(e => e.NumeroEvento)
                    .Select(e => e.NumeroEvento)
                    .ToListAsync();
                Assert.Equal(new[] { 2, 3 }, restantes);
            }
            finally
            {
                await transaccion.RollbackAsync();
            }
        }

        [Fact]
        public async Task Plataforma_SugerenciasYDepuracion_DebeDetectarExcesoYAbandonoYEliminarConBitacora()
        {
            await using var contexto = CrearContextoPostgres();
            await PruebasHardeningYSeguridad.AsegurarEsquemaPostgresAsync(contexto);
            await using var transaccion = await contexto.Database.BeginTransactionAsync();
            try
            {
                var (empActivaConExceso, _, _) = await SembrarEmpresaConEventosAsync(contexto, 4, inactiva: false);
                var (empAbandonada, _, _) = await SembrarEmpresaConEventosAsync(contexto, 1, inactiva: true);

                var sufijoProp = Guid.NewGuid().ToString("N")[..6].ToLowerInvariant();
                var prop = new PropietarioPlataforma
                {
                    NombreUsuario = $"prop_{sufijoProp}",
                    NombreCompleto = "Propietario Plataforma Prueba",
                    ClaveHash = "h",
                    ClaveSalt = "s"
                };
                contexto.PropietariosPlataforma.Add(prop);
                await contexto.SaveChangesAsync();

                var servicio = CrearServicio(contexto);
                var sugerencias = await servicio.ObtenerSugerenciasPlataformaAsync();

                Assert.Contains(
                    sugerencias.EmpresasConExcesoEventos,
                    e => e.EmpresaId == empActivaConExceso.Id && e.EventosExcedentesSobreDos == 2);
                Assert.Contains(
                    sugerencias.EmpresasAbandonadasSugeridas,
                    e => e.EmpresaId == empAbandonada.Id);

                var acta = await servicio.EjecutarDepuracionPlataformaAsync(
                    prop.Id,
                    prop.NombreUsuario,
                    prop.NombreCompleto,
                    new PeticionEjecutarDepuracionPlataformaDto
                    {
                        EmpresaIdsRecortarADosEventos = new List<int> { empActivaConExceso.Id },
                        EmpresaIdsEliminar = new List<int> { empAbandonada.Id },
                        TextoConfirmacion = "ELIMINAR",
                        Motivo = "Limpieza programada"
                    });

                Assert.Equal(1, acta.TotalEmpresasEliminadas);
                Assert.Equal(3, acta.TotalEventosEliminados);
                Assert.Null(await contexto.EmpresasColiseo.FirstOrDefaultAsync(e => e.Id == empAbandonada.Id));
                Assert.Equal(2, await contexto.EventosGallera.CountAsync(e => e.EmpresaId == empActivaConExceso.Id));
                Assert.True(await contexto.BitacoraPlataforma.AnyAsync(b => b.PropietarioId == prop.Id && b.TipoAccion == "DepuracionDatos"));
            }
            finally
            {
                await transaccion.RollbackAsync();
            }
        }

        private static string? ObtenerCadenaConexionPrueba()
        {
            var directa = Environment.GetEnvironmentVariable("ConnectionStrings__PostgresConnection");
            if (!string.IsNullOrWhiteSpace(directa)) return directa;

            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null)
            {
                var rutaEnv = Path.Combine(dir.FullName, "apigallera", ".env");
                if (File.Exists(rutaEnv))
                {
                    var valores = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var linea in File.ReadAllLines(rutaEnv))
                    {
                        var l = linea.Trim();
                        if (string.IsNullOrWhiteSpace(l) || l.StartsWith('#')) continue;
                        var sep = l.IndexOf('=');
                        if (sep <= 0) continue;
                        valores[l[..sep].Trim()] = l[(sep + 1)..].Trim().Trim('"').Trim('\'');
                    }

                    if (valores.TryGetValue("DB_HOST", out var host)
                        && valores.TryGetValue("DB_USERNAME", out var usuario)
                        && valores.TryGetValue("DB_PASSWORD", out var claveBd)
                        && valores.TryGetValue("DB_DATABASE", out var bd))
                    {
                        var puerto = valores.TryGetValue("DB_PORT", out var p) && int.TryParse(p, out var numPuerto)
                            ? numPuerto
                            : 5432;
                        return new NpgsqlConnectionStringBuilder
                        {
                            Host = host,
                            Port = puerto,
                            Username = usuario,
                            Password = claveBd,
                            Database = bd
                        }.ConnectionString;
                    }
                }
                dir = dir.Parent;
            }
            return null;
        }

        private sealed class FabricaHttpPrueba : IHttpClientFactory
        {
            public HttpClient CreateClient(string name) => new();
        }
    }
}
