using Microsoft.AspNetCore.Mvc;
using SilogisApi.Atributos;
using SilogisApi.Filtros;
using SilogisApi.Models;
using SilogisApi.Services;

namespace SilogisApi.Controllers
{
    [ApiController]
    [Route("api/tesoreria/eventos/{eventoId:int}")]
    [RolesPermitidos(RolUsuario.Tesorero, RolUsuario.Administrador)]
    public class TesoreriaController : ControllerBase
    {
        private readonly ITesoreriaServicio _tesoreriaServicio;
        private readonly IAutenticacionServicio _autenticacionServicio;

        public TesoreriaController(
            ITesoreriaServicio tesoreriaServicio,
            IAutenticacionServicio autenticacionServicio)
        {
            _tesoreriaServicio = tesoreriaServicio;
            _autenticacionServicio = autenticacionServicio;
        }

        [HttpGet("caja")]
        public async Task<ActionResult<EstadoCajaTesoreriaDto>> ObtenerEstadoCaja(int eventoId)
        {
            var usuario = await ValidarUsuarioAsync();
            if (usuario is null)
            {
                return Unauthorized(new { mensaje = "La sesión no es válida o ha vencido." });
            }

            if (!TieneAccesoTesoreria(usuario))
            {
                return StatusCode(StatusCodes.Status403Forbidden);
            }

            var resultado = await _tesoreriaServicio.ObtenerEstadoCajaAsync(eventoId);
            return ConvertirResultado(resultado);
        }

        [HttpPost("caja/abrir")]
        public async Task<ActionResult<AperturaCajaTesoreriaDto>> AbrirCaja(
            int eventoId,
            [FromBody] PeticionAbrirCajaTesoreriaDto peticion)
        {
            var usuario = await ValidarUsuarioAsync();
            if (usuario is null)
            {
                return Unauthorized(new { mensaje = "La sesión no es válida o ha vencido." });
            }

            if (!TieneAccesoTesoreria(usuario))
            {
                return StatusCode(StatusCodes.Status403Forbidden);
            }

            var resultado = await _tesoreriaServicio.AbrirCajaAsync(eventoId, peticion, usuario);
            return ConvertirResultado(resultado);
        }

        [HttpGet("movimientos")]
        public async Task<ActionResult<ResumenTesoreriaDto>> ObtenerMovimientos(int eventoId)
        {
            var usuario = await ValidarUsuarioAsync();
            if (usuario is null)
            {
                return Unauthorized(new { mensaje = "La sesión no es válida o ha vencido." });
            }

            if (!TieneAccesoTesoreria(usuario))
            {
                return StatusCode(StatusCodes.Status403Forbidden);
            }

            var resultado = await _tesoreriaServicio.ObtenerResumenMovimientosAsync(eventoId);
            return ConvertirResultado(resultado);
        }

        [HttpPost("movimientos")]
        public async Task<ActionResult<MovimientoTesoreriaDto>> RegistrarMovimiento(
            int eventoId,
            [FromBody] PeticionRegistrarMovimientoTesoreriaDto peticion)
        {
            var usuario = await ValidarUsuarioAsync();
            if (usuario is null)
            {
                return Unauthorized(new { mensaje = "La sesión no es válida o ha vencido." });
            }

            if (!TieneAccesoTesoreria(usuario))
            {
                return StatusCode(StatusCodes.Status403Forbidden);
            }

            var resultado = await _tesoreriaServicio.RegistrarMovimientoAsync(eventoId, peticion, usuario);
            return ConvertirResultado(resultado);
        }

        [HttpPost("movimientos/{movimientoId:int}/anular")]
        public async Task<ActionResult<MovimientoTesoreriaDto>> AnularMovimiento(
            int eventoId,
            int movimientoId,
            [FromBody] PeticionAnularMovimientoTesoreriaDto peticion)
        {
            var usuario = await ValidarUsuarioAsync();
            if (usuario is null)
            {
                return Unauthorized(new { mensaje = "La sesión no es válida o ha vencido." });
            }

            if (!TieneAccesoTesoreria(usuario))
            {
                return StatusCode(StatusCodes.Status403Forbidden);
            }

            var resultado = await _tesoreriaServicio.AnularMovimientoAsync(eventoId, movimientoId, peticion, usuario);
            return ConvertirResultado(resultado);
        }

        [HttpPost("movimientos/{movimientoId:int}/corregir")]
        public async Task<ActionResult<MovimientoTesoreriaDto>> CorregirMovimiento(
            int eventoId,
            int movimientoId,
            [FromBody] PeticionCorregirMovimientoTesoreriaDto peticion)
        {
            var usuario = await ValidarUsuarioAsync();
            if (usuario is null)
            {
                return Unauthorized(new { mensaje = "La sesión no es válida o ha vencido." });
            }

            if (!TieneAccesoTesoreria(usuario))
            {
                return StatusCode(StatusCodes.Status403Forbidden);
            }

            var resultado = await _tesoreriaServicio.CorregirMovimientoAsync(eventoId, movimientoId, peticion, usuario);
            return ConvertirResultado(resultado);
        }

        [HttpGet("totales-sistema")]
        public async Task<ActionResult<TotalesSistemaLecturaDto>> ObtenerTotalesSistema(int eventoId)
        {
            var usuario = await ValidarUsuarioAsync();
            if (usuario is null)
            {
                return Unauthorized(new { mensaje = "La sesión no es válida o ha vencido." });
            }

            if (!TieneAccesoTesoreria(usuario))
            {
                return StatusCode(StatusCodes.Status403Forbidden);
            }

            var resultado = await _tesoreriaServicio.ObtenerTotalesSistemaLecturaAsync(eventoId);
            return ConvertirResultado(resultado);
        }

        [HttpGet("historial")]
        public async Task<ActionResult<HistorialTesoreriaPaginadoDto>> ObtenerHistorial(
            int eventoId,
            [FromQuery] string? tipoAccion = null,
            [FromQuery] string? responsable = null,
            [FromQuery] string? busqueda = null,
            [FromQuery] int pagina = 1,
            [FromQuery] int tamanoPagina = 25)
        {
            var usuario = await ValidarUsuarioAsync();
            if (usuario is null)
            {
                return Unauthorized(new { mensaje = "La sesión no es válida o ha vencido." });
            }

            if (!TieneAccesoTesoreria(usuario))
            {
                return StatusCode(StatusCodes.Status403Forbidden);
            }

            var resultado = await _tesoreriaServicio.ObtenerHistorialAsync(
                eventoId,
                tipoAccion,
                responsable,
                busqueda,
                pagina,
                tamanoPagina);
            return ConvertirResultado(resultado);
        }

        [HttpGet("reporte")]
        public async Task<ActionResult<ReporteConsolidadoTesoreriaDto>> ObtenerReporteConsolidado(int eventoId)
        {
            var usuario = await ValidarUsuarioAsync();
            if (usuario is null)
            {
                return Unauthorized(new { mensaje = "La sesión no es válida o ha vencido." });
            }

            if (!TieneAccesoTesoreria(usuario))
            {
                return StatusCode(StatusCodes.Status403Forbidden);
            }

            var resultado = await _tesoreriaServicio.ObtenerReporteConsolidadoAsync(eventoId, usuario);
            return ConvertirResultado(resultado);
        }

        private ActionResult<T> ConvertirResultado<T>(ResultadoOperacionTesoreria<T> resultado)
        {
            if (resultado.Exito)
            {
                return StatusCode(resultado.CodigoEstado, resultado.Datos);
            }

            return StatusCode(
                resultado.CodigoEstado,
                new { mensaje = resultado.MensajeError ?? "No se pudo procesar la operación de tesorería." });
        }

        private static bool TieneAccesoTesoreria(UsuarioSistema usuario)
        {
            return usuario.Rol == RolUsuario.Tesorero || JerarquiaRoles.EsRolDirectivo(usuario.Rol);
        }

        private async Task<UsuarioSistema?> ValidarUsuarioAsync()
        {
            if (HttpContext.Items.TryGetValue(AutorizacionApiFiltro.ClaveUsuarioAutenticado, out var autenticado)
                && autenticado is UsuarioSistema usuarioFiltro)
            {
                return usuarioFiltro;
            }

            var encabezado = Request.Headers["Authorization"].ToString();
            if (!encabezado.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var token = encabezado["Bearer ".Length..].Trim();
            return string.IsNullOrWhiteSpace(token)
                ? null
                : await _autenticacionServicio.ValidarTokenAsync(token);
        }
    }
}
