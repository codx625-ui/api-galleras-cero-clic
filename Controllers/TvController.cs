using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using SilogisApi.Atributos;
using SilogisApi.Data;
using SilogisApi.Models;
using SilogisApi.Services;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SilogisApi.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class TvController : ControllerBase
    {
        private static readonly JsonSerializerOptions OpcionesJsonTransmision = CrearOpcionesJsonTransmision();
        private const string MensajeEventoFinalizado =
            "Este evento ya finalizó. La pantalla pública y su código QR fueron desactivados permanentemente.";

        private readonly ApplicationDbContext _contexto;
        private readonly ICotejoServicio _cotejoServicio;
        private readonly AdministradorTransmisionesTv _administradorTransmisiones;
        private readonly IHostEnvironment _entorno;

        public TvController(
            ApplicationDbContext contexto,
            ICotejoServicio cotejoServicio,
            AdministradorTransmisionesTv administradorTransmisiones,
            IHostEnvironment entorno)
        {
            _contexto = contexto;
            _cotejoServicio = cotejoServicio;
            _administradorTransmisiones = administradorTransmisiones;
            _entorno = entorno;
        }

        [RolesPermitidos(RolUsuario.Administrador, RolUsuario.OperadorEmparejamientosPactos, RolUsuario.JuezPelea)]
        [HttpGet("en-vivo/{eventoId:int}")]
        public async Task<ActionResult<DatosTvEnVivoDto>> ObtenerDatosEnVivo(int eventoId)
        {
            var eventoExiste = await _contexto.EventosGallera
                .AsNoTracking()
                .AnyAsync(e => e.Id == eventoId);
            if (!eventoExiste)
            {
                return NotFound(new { mensaje = "El evento solicitado no existe." });
            }

            try
            {
                var datos = await _cotejoServicio.ObtenerDatosTvEnVivoAsync(eventoId);
                return Ok(datos);
            }
            catch (InvalidOperationException ex)
            {
                return NotFound(new { mensaje = ex.Message });
            }
        }

        [RolesPermitidos(RolUsuario.Administrador, RolUsuario.OperadorEmparejamientosPactos, RolUsuario.JuezPelea)]
        [HttpGet("en-vivo/{eventoId:int}/transmision")]
        public async Task TransmitirEnVivo(int eventoId, CancellationToken cancelar)
        {
            var eventoExiste = await _contexto.EventosGallera
                .AsNoTracking()
                .AnyAsync(e => e.Id == eventoId, cancelar);
            if (!eventoExiste)
            {
                Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            DatosTvEnVivoDto inicial;
            try
            {
                inicial = await _cotejoServicio.ObtenerDatosTvEnVivoAsync(eventoId);
            }
            catch (InvalidOperationException)
            {
                Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            HttpContext.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
            Response.StatusCode = StatusCodes.Status200OK;
            Response.ContentType = "text/event-stream; charset=utf-8";
            Response.Headers.CacheControl = "no-cache, no-transform";
            Response.Headers["X-Accel-Buffering"] = "no";

            try
            {
                await Response.WriteAsync("retry: 3000\n", cancelar);
                var contenidoInicial = JsonSerializer.Serialize(inicial, OpcionesJsonTransmision);
                await Response.WriteAsync($"data: {contenidoInicial}\n\n", cancelar);
                await Response.Body.FlushAsync(cancelar);

                _administradorTransmisiones.ActualizarCache(eventoId, inicial);

                await foreach (var datos in _administradorTransmisiones.SuscribirseAsync(
                    eventoId,
                    cancelar,
                    enviarSnapshotInicial: false))
                {
                    var contenido = JsonSerializer.Serialize(datos, OpcionesJsonTransmision);
                    await Response.WriteAsync($"data: {contenido}\n\n", cancelar);
                    await Response.Body.FlushAsync(cancelar);
                }
            }
            catch (OperationCanceledException) when (cancelar.IsCancellationRequested)
            {
                // El cliente cerró la conexión SSE.
            }
        }

        [AllowAnonymous]
        [EnableRateLimiting("tv-publico")]
        [HttpGet("publico/{codigoPublico}")]
        public async Task<ActionResult<DatosTvPublicoDto>> ObtenerDatosPublicos(string codigoPublico)
        {
            var resolucion = await ResolverEventoPublicoAsync(codigoPublico);
            if (resolucion is null)
            {
                return BadRequest(new { mensaje = "El código de pantalla pública no tiene un formato válido o no existe." });
            }

            if (resolucion.Value.EsVacio)
            {
                return Ok(MapeadorTvPublica.CrearVacio());
            }

            if (resolucion.Value.FinalizadoORevocado)
            {
                return StatusCode(StatusCodes.Status410Gone, new
                {
                    eventoFinalizado = true,
                    mensaje = MensajeEventoFinalizado
                });
            }

            var eventoId = resolucion.Value.EventoId;
            var enCache = _administradorTransmisiones.ObtenerSnapshotEnCache(eventoId);
            DatosTvEnVivoDto snapshot;
            if (enCache is not null && !MapeadorTvPublica.EstaFinalizadoORevocado(enCache))
            {
                snapshot = enCache;
            }
            else
            {
                try
                {
                    snapshot = await _cotejoServicio.ObtenerDatosTvEnVivoAsync(eventoId);
                }
                catch (InvalidOperationException)
                {
                    return NotFound(new { mensaje = "La pantalla solicitada no existe." });
                }

                if (MapeadorTvPublica.EstaFinalizadoORevocado(snapshot))
                {
                    _administradorTransmisiones.PublicarCierreDefinitivo(eventoId);
                    return StatusCode(StatusCodes.Status410Gone, new
                    {
                        eventoFinalizado = true,
                        mensaje = MensajeEventoFinalizado
                    });
                }

                if (_administradorTransmisiones.ObtenerEventosActivos().Contains(eventoId))
                {
                    _administradorTransmisiones.ActualizarCache(eventoId, snapshot);
                }
            }

            return Ok(MapeadorTvPublica.Convertir(snapshot));
        }

        [AllowAnonymous]
        [EnableRateLimiting("tv-publico-transmision")]
        [HttpGet("publico/{codigoPublico}/transmision")]
        public async Task TransmitirPublico(string codigoPublico, CancellationToken cancelar)
        {
            var resolucion = await ResolverEventoPublicoAsync(codigoPublico);
            if (resolucion is null)
            {
                Response.StatusCode = StatusCodes.Status400BadRequest;
                await Response.WriteAsJsonAsync(
                    new { mensaje = "El código de pantalla pública no tiene un formato válido o no existe." },
                    cancelar);
                return;
            }

            HttpContext.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
            Response.StatusCode = StatusCodes.Status200OK;
            Response.ContentType = "text/event-stream; charset=utf-8";
            Response.Headers.CacheControl = "no-store, no-cache, no-transform";
            Response.Headers["X-Accel-Buffering"] = "no";

            if (resolucion.Value.EsVacio)
            {
                try
                {
                    await Response.WriteAsync("retry: 5000\n", cancelar);
                    var contenidoVacio = JsonSerializer.Serialize(
                        MapeadorTvPublica.CrearVacio(),
                        OpcionesJsonTransmision);
                    await Response.WriteAsync($"data: {contenidoVacio}\n\n", cancelar);
                    await Response.Body.FlushAsync(cancelar);
                    await Task.Delay(Timeout.Infinite, cancelar);
                }
                catch (OperationCanceledException) when (cancelar.IsCancellationRequested)
                {
                    // Cliente cerró la conexión
                }
                return;
            }

            if (resolucion.Value.FinalizadoORevocado)
            {
                Response.StatusCode = StatusCodes.Status410Gone;
                await Response.WriteAsJsonAsync(
                    new { eventoFinalizado = true, mensaje = MensajeEventoFinalizado },
                    cancelar);
                return;
            }

            var eventoId = resolucion.Value.EventoId;
            DatosTvEnVivoDto inicial;
            var enCache = _administradorTransmisiones.ObtenerSnapshotEnCache(eventoId);
            if (enCache is not null && !MapeadorTvPublica.EstaFinalizadoORevocado(enCache))
            {
                inicial = enCache;
            }
            else
            {
                try
                {
                    inicial = await _cotejoServicio.ObtenerDatosTvEnVivoAsync(eventoId);
                }
                catch (InvalidOperationException)
                {
                    Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }

                if (MapeadorTvPublica.EstaFinalizadoORevocado(inicial))
                {
                    _administradorTransmisiones.PublicarCierreDefinitivo(eventoId);
                    Response.StatusCode = StatusCodes.Status410Gone;
                    await Response.WriteAsJsonAsync(
                        new { eventoFinalizado = true, mensaje = MensajeEventoFinalizado },
                        cancelar);
                    return;
                }

                _administradorTransmisiones.ActualizarCache(eventoId, inicial);
            }

            try
            {
                await Response.WriteAsync("retry: 3000\n", cancelar);
                var contenidoInicial = JsonSerializer.Serialize(
                    MapeadorTvPublica.Convertir(inicial),
                    OpcionesJsonTransmision);
                await Response.WriteAsync($"data: {contenidoInicial}\n\n", cancelar);
                await Response.Body.FlushAsync(cancelar);

                await foreach (var mensaje in _administradorTransmisiones.SuscribirseConCierreAsync(
                    eventoId,
                    cancelar,
                    enviarSnapshotInicial: false))
                {
                    if (mensaje.EventoFinalizado
                        || mensaje.Datos is null
                        || MapeadorTvPublica.EstaFinalizadoORevocado(mensaje.Datos))
                    {
                        var cierreJson = JsonSerializer.Serialize(
                            new { eventoFinalizado = true, mensaje = MensajeEventoFinalizado },
                            OpcionesJsonTransmision);
                        await Response.WriteAsync($"event: cierre\ndata: {cierreJson}\n\n", cancelar);
                        await Response.Body.FlushAsync(cancelar);
                        break;
                    }

                    var contenido = JsonSerializer.Serialize(
                        MapeadorTvPublica.Convertir(mensaje.Datos),
                        OpcionesJsonTransmision);
                    await Response.WriteAsync($"data: {contenido}\n\n", cancelar);
                    await Response.Body.FlushAsync(cancelar);
                }
            }
            catch (OperationCanceledException) when (cancelar.IsCancellationRequested)
            {
                // El cliente cerró la conexión SSE.
            }
        }

        private async Task<(int EventoId, string CodigoPublico, bool FinalizadoORevocado, bool EsVacio)?> ResolverEventoPublicoAsync(string codigoPublico)
        {
            if (string.Equals(codigoPublico, "activo", StringComparison.OrdinalIgnoreCase))
            {
                if (!_entorno.IsDevelopment())
                {
                    return null;
                }

                var activo = await _cotejoServicio.ObtenerEventoActivoParaTvAsync();
                if (activo is null)
                {
                    return (0, string.Empty, false, true);
                }

                return (activo.Value.EventoId, activo.Value.CodigoPublico, activo.Value.FinalizadoORevocado, false);
            }

            if (!CodigoPublicoEvento.EsValido(codigoPublico))
            {
                return null;
            }

            var estado = await _cotejoServicio.ObtenerEstadoEventoPorCodigoPublicoAsync(codigoPublico);
            if (estado is null)
            {
                return null;
            }

            return (estado.Value.EventoId, codigoPublico, estado.Value.FinalizadoORevocado, false);
        }

        private static JsonSerializerOptions CrearOpcionesJsonTransmision()
        {
            var opciones = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            opciones.Converters.Add(new JsonStringEnumConverter());
            return opciones;
        }
    }
}
