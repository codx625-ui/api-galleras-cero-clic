using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SilogisApi.Data;
using SilogisApi.Models;

namespace SilogisApi.Services
{
    /// <summary>
    /// Servicio en segundo plano que cierra automaticamente las ventanas de apuestas vencidas
    /// y difunde el cambio en vivo hacia TV/QR, Ventanilla de Apuestas y Consola de Ruedo.
    /// </summary>
    public sealed class ServicioCierreVentanasApuestas : BackgroundService
    {
        private readonly IServiceScopeFactory _fabricaAlcances;
        private readonly AdministradorTransmisionesApuestas _transmisionesApuestas;
        private readonly AdministradorTransmisionesTv _transmisionesTv;
        private readonly AdministradorTransmisionesTorneo _transmisionesTorneo;
        private readonly ILogger<ServicioCierreVentanasApuestas> _registro;

        public ServicioCierreVentanasApuestas(
            IServiceScopeFactory fabricaAlcances,
            AdministradorTransmisionesApuestas transmisionesApuestas,
            AdministradorTransmisionesTv transmisionesTv,
            AdministradorTransmisionesTorneo transmisionesTorneo,
            ILogger<ServicioCierreVentanasApuestas> registro)
        {
            _fabricaAlcances = fabricaAlcances;
            _transmisionesApuestas = transmisionesApuestas;
            _transmisionesTv = transmisionesTv;
            _transmisionesTorneo = transmisionesTorneo;
            _registro = registro;
        }

        protected override async Task ExecuteAsync(CancellationToken detener)
        {
            using var temporizador = new PeriodicTimer(TimeSpan.FromSeconds(1));

            try
            {
                while (await temporizador.WaitForNextTickAsync(detener))
                {
                    await CerrarVentanasVencidasAsync(detener);
                }
            }
            catch (OperationCanceledException) when (detener.IsCancellationRequested)
            {
                // Cierre ordenado de la API.
            }
        }

        private async Task CerrarVentanasVencidasAsync(CancellationToken detener)
        {
            try
            {
                using var alcance = _fabricaAlcances.CreateScope();
                var contexto = alcance.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var ahora = DateTimeOffset.UtcNow;
                var usarTransaccion = contexto.Database.IsRelational();
                await using var transaccion = usarTransaccion
                    ? await contexto.Database.BeginTransactionAsync(detener)
                    : null;

                List<VentanaApuestasPelea> vencidas;
                if (usarTransaccion)
                {
                    vencidas = await contexto.VentanasApuestasPelea
                        .FromSqlInterpolated($@"
                            SELECT * FROM ""VentanasApuestasPelea""
                            WHERE ""Estado"" IN (1, 5)
                              AND ""FechaFinProgramadaUtc"" IS NOT NULL
                              AND ""FechaFinProgramadaUtc"" <= {ahora}
                            FOR UPDATE SKIP LOCKED")
                        .IgnoreQueryFilters()
                        .ToListAsync(detener);
                }
                else
                {
                    vencidas = await contexto.VentanasApuestasPelea
                        .IgnoreQueryFilters()
                        .Where(v => (v.Estado == EstadoVentanaApuestas.CuentaRegresivaCierre
                                || v.Estado == EstadoVentanaApuestas.Abierta)
                            && v.FechaFinProgramadaUtc != null
                            && v.FechaFinProgramadaUtc <= ahora)
                        .ToListAsync(detener);
                }

                if (vencidas.Count == 0)
                {
                    if (transaccion is not null)
                    {
                        await transaccion.CommitAsync(detener);
                    }
                    return;
                }

                var eventosAfectados = new List<(int EventoId, int PeleaId)>();
                foreach (var ventana in vencidas)
                {
                    ventana.Estado = EstadoVentanaApuestas.CerradaPorTiempo;
                    ventana.FechaCierreRealUtc = ventana.FechaFinProgramadaUtc;
                    ventana.NombreUsuarioCierre = "Sistema (plazo vencido)";
                    ventana.MotivoCierre = "El tiempo de inscripción de apuestas concluyó automáticamente.";
                    eventosAfectados.Add((ventana.EventoId, ventana.PeleaId));
                }

                await contexto.SaveChangesAsync(detener);
                if (transaccion is not null)
                {
                    await transaccion.CommitAsync(detener);
                }

                var cotejo = alcance.ServiceProvider.GetRequiredService<ICotejoServicio>();
                var eventosTvActivos = _transmisionesTv.ObtenerEventosActivos().ToHashSet();

                foreach (var (eventoId, peleaId) in eventosAfectados)
                {
                    _transmisionesApuestas.Publicar(eventoId, "VentanaApuestasCerrada", peleaId);
                    _transmisionesTorneo.Publicar(eventoId, "VentanaApuestasCerrada", peleaId);

                    if (eventosTvActivos.Contains(eventoId))
                    {
                        try
                        {
                            var datosTv = await cotejo.ObtenerDatosTvEnVivoAsync(eventoId);
                            _transmisionesTv.Publicar(eventoId, datosTv);
                        }
                        catch (Exception ex)
                        {
                            _registro.LogWarning(
                                ex,
                                "No se pudo difundir a TV el cierre automático de ventana del evento {EventoId}.",
                                eventoId);
                        }
                    }
                }
            }
            catch (OperationCanceledException) when (detener.IsCancellationRequested)
            {
                // Detencion solicitada.
            }
            catch (Exception ex)
            {
                _registro.LogWarning(
                    ex,
                    "Error al verificar ventanas de apuestas vencidas en segundo plano.");
            }
        }
    }
}
