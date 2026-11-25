using Microsoft.Extensions.DependencyInjection;
using SilogisApi.Models;

namespace SilogisApi.Services
{
    public sealed class ServicioDifusionTv : BackgroundService
    {
        private readonly IServiceScopeFactory _fabricaAlcances;
        private readonly AdministradorTransmisionesTv _administrador;
        private readonly ILogger<ServicioDifusionTv> _registro;

        public ServicioDifusionTv(
            IServiceScopeFactory fabricaAlcances,
            AdministradorTransmisionesTv administrador,
            ILogger<ServicioDifusionTv> registro)
        {
            _fabricaAlcances = fabricaAlcances;
            _administrador = administrador;
            _registro = registro;
        }

        protected override async Task ExecuteAsync(CancellationToken detener)
        {
            // Ciclo ligero de respaldo: si no hay pelea en ruedo, solo refresca cada 15 segundos;
            // los cambios de reloj, dictamen o programa de combates se emiten de inmediato desde los controladores.
            using var temporizador = new PeriodicTimer(TimeSpan.FromSeconds(5));
            var ticksSinRuedo = 0;

            try
            {
                while (await temporizador.WaitForNextTickAsync(detener))
                {
                    ticksSinRuedo = (ticksSinRuedo + 1) % 3;

                    foreach (var eventoId in _administrador.ObtenerEventosActivos())
                    {
                        detener.ThrowIfCancellationRequested();

                        var tieneEnRuedo = _administrador.HayPeleaEnRuedoEnCache(eventoId);
                        if (!tieneEnRuedo && ticksSinRuedo != 0)
                        {
                            continue;
                        }

                        try
                        {
                            using var alcance = _fabricaAlcances.CreateScope();
                            var cotejo = alcance.ServiceProvider.GetRequiredService<ICotejoServicio>();
                            var datos = await cotejo.ObtenerDatosTvEnVivoAsync(eventoId);
                            if (MapeadorTvPublica.EstaFinalizadoORevocado(datos))
                            {
                                _administrador.PublicarCierreDefinitivo(eventoId);
                            }
                            else
                            {
                                _administrador.Publicar(eventoId, datos);
                            }
                        }
                        catch (OperationCanceledException) when (detener.IsCancellationRequested)
                        {
                            break;
                        }
                        catch (Exception excepcion)
                        {
                            _registro.LogWarning(
                                excepcion,
                                "No se pudo actualizar la transmisión de TV del evento {EventoId}.",
                                eventoId);
                        }
                    }
                }
            }
            catch (OperationCanceledException) when (detener.IsCancellationRequested)
            {
                // El servicio se detiene durante el cierre ordenado de la API.
            }
        }
    }
}
