using Microsoft.AspNetCore.Mvc;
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
    public class CotejoController : ControllerBase
    {
        private static readonly JsonSerializerOptions OpcionesJsonTransmision = CrearOpcionesJsonTransmision();

        private readonly ApplicationDbContext _context;
        private readonly ICotejoServicio _cotejoServicio;
        private readonly AdministradorTransmisionesApuestas _transmisionesApuestas;
        private readonly AdministradorTransmisionesTv _transmisionesTv;
        private readonly AdministradorTransmisionesTorneo _transmisionesTorneo;
        private readonly ILogger<CotejoController> _registro;

        public CotejoController(
            ApplicationDbContext context,
            ICotejoServicio cotejoServicio,
            AdministradorTransmisionesApuestas transmisionesApuestas,
            AdministradorTransmisionesTv transmisionesTv,
            AdministradorTransmisionesTorneo transmisionesTorneo,
            ILogger<CotejoController> registro)
        {
            _context = context;
            _cotejoServicio = cotejoServicio;
            _transmisionesApuestas = transmisionesApuestas;
            _transmisionesTv = transmisionesTv;
            _transmisionesTorneo = transmisionesTorneo;
            _registro = registro;
        }

        [RolesPermitidos(RolUsuario.Administrador, RolUsuario.OperadorEmparejamientosPactos)]
        [HttpPost("generar/{eventoId:int}")]
        public async Task<ActionResult<ResultadoCotejoDto>> GenerarCotejo(int eventoId)
        {
            try
            {
                var resultado = await _cotejoServicio.GenerarCotejoAutomaticoAsync(eventoId);
                _transmisionesApuestas.Publicar(eventoId, "ProgramaCombatesActualizado");
                _transmisionesTorneo.Publicar(eventoId, "CotejoGenerado");
                await PublicarActualizacionTvSiActivaAsync(eventoId);
                return Ok(resultado);
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { mensaje = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { mensaje = ex.Message });
            }
        }

        [RolesPermitidos(RolUsuario.Administrador, RolUsuario.OperadorEmparejamientosPactos)]
        [HttpPost("pacto-manual")]
        public async Task<ActionResult<PeleaCombate>> RegistrarPactoManual(PeticionPactoManualDto peticion)
        {
            try
            {
                var pelea = await _cotejoServicio.RegistrarPactoManualAsync(peticion);
                _transmisionesApuestas.Publicar(pelea.EventoId, "ProgramaCombatesActualizado", pelea.Id);
                _transmisionesTorneo.Publicar(pelea.EventoId, "PactoRegistrado", pelea.Id);
                await PublicarActualizacionTvSiActivaAsync(pelea.EventoId);
                return Ok(pelea);
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { mensaje = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { mensaje = ex.Message });
            }
        }

        [RolesPermitidos(
            RolUsuario.Administrador,
            RolUsuario.OperadorEmparejamientosPactos,
            RolUsuario.JuezPelea,
            RolUsuario.MesaInscripcionBalanza,
            RolUsuario.OperadorApuestas)]
        [HttpGet("leaderboard/{eventoId:int}")]
        public async Task<ActionResult<IEnumerable<ElementoLeaderboardDto>>> ObtenerLeaderboard(int eventoId)
        {
            var eventoExiste = await _context.EventosGallera
                .AsNoTracking()
                .AnyAsync(e => e.Id == eventoId);
            if (!eventoExiste)
            {
                return NotFound(new { mensaje = "El evento solicitado no existe." });
            }

            var leaderboard = await _cotejoServicio.ObtenerLeaderboardAsync(eventoId);
            return Ok(leaderboard);
        }

        [RolesPermitidos(
            RolUsuario.Administrador,
            RolUsuario.OperadorEmparejamientosPactos,
            RolUsuario.JuezPelea,
            RolUsuario.MesaInscripcionBalanza,
            RolUsuario.OperadorApuestas)]
        [HttpGet("pelea-mas-rapida/{eventoId:int}")]
        public async Task<ActionResult<PremioEspecialDto?>> ObtenerPeleaMasRapida(int eventoId)
        {
            var eventoExiste = await _context.EventosGallera
                .AsNoTracking()
                .AnyAsync(e => e.Id == eventoId);
            if (!eventoExiste)
            {
                return NotFound(new { mensaje = "El evento solicitado no existe." });
            }

            var premio = await _cotejoServicio.ObtenerPeleaMasRapidaAsync(eventoId);
            return Ok(premio);
        }

        [RolesPermitidos(
            RolUsuario.Administrador,
            RolUsuario.OperadorEmparejamientosPactos,
            RolUsuario.OperadorApuestas,
            RolUsuario.JuezPelea,
            RolUsuario.MesaInscripcionBalanza,
            RolUsuario.Tesorero,
            RolUsuario.Taquilla)]
        [HttpGet("transmision/{eventoId:int}")]
        public async Task TransmitirActualizacionesTorneo(int eventoId, CancellationToken cancelar)
        {
            var eventoExiste = await _context.EventosGallera
                .AsNoTracking()
                .AnyAsync(e => e.Id == eventoId, cancelar);

            if (!eventoExiste)
            {
                Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            HttpContext.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpResponseBodyFeature>()?.DisableBuffering();
            Response.StatusCode = StatusCodes.Status200OK;
            Response.ContentType = "text/event-stream; charset=utf-8";
            Response.Headers.CacheControl = "no-cache, no-transform";
            Response.Headers["X-Accel-Buffering"] = "no";

            try
            {
                await Response.WriteAsync("retry: 3000\n", cancelar);
                var inicial = JsonSerializer.Serialize(
                    new EventoActualizacionTorneoDto
                    {
                        EventoId = eventoId,
                        TipoEvento = "Conectado",
                        FechaUtc = DateTimeOffset.UtcNow
                    },
                    OpcionesJsonTransmision);
                await Response.WriteAsync($"data: {inicial}\n\n", cancelar);
                await Response.Body.FlushAsync(cancelar);

                await foreach (var mensaje in _transmisionesTorneo.SuscribirseAsync(eventoId, cancelar))
                {
                    var contenido = JsonSerializer.Serialize(mensaje, OpcionesJsonTransmision);
                    await Response.WriteAsync($"data: {contenido}\n\n", cancelar);
                    await Response.Body.FlushAsync(cancelar);
                }
            }
            catch (OperationCanceledException) when (cancelar.IsCancellationRequested)
            {
                // El cliente cerró la conexión SSE.
            }
        }

        private async Task PublicarActualizacionTvSiActivaAsync(int eventoId)
        {
            if (!_transmisionesTv.ObtenerEventosActivos().Contains(eventoId))
            {
                return;
            }

            try
            {
                var datosTv = await _cotejoServicio.ObtenerDatosTvEnVivoAsync(eventoId);
                _transmisionesTv.Publicar(eventoId, datosTv);
            }
            catch (Exception excepcion)
            {
                _registro.LogWarning(
                    excepcion,
                    "No se pudo publicar la actualización inmediata de TV para el evento {EventoId}.",
                    eventoId);
            }
        }

        private static JsonSerializerOptions CrearOpcionesJsonTransmision()
        {
            var opciones = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            opciones.Converters.Add(new JsonStringEnumConverter());
            return opciones;
        }
    }
}
