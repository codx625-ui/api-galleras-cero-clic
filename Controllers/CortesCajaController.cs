using Microsoft.AspNetCore.Mvc;
using SilogisApi.Atributos;
using SilogisApi.Filtros;
using SilogisApi.Models;
using SilogisApi.Services;

namespace SilogisApi.Controllers
{
    [ApiController]
    [Route("api/tesoreria/eventos/{eventoId:int}/cortes")]
    [RolesPermitidos(RolUsuario.Tesorero, RolUsuario.Administrador)]
    public class CortesCajaController : ControllerBase
    {
        private readonly ITesoreriaServicio _tesoreriaServicio;
        private readonly IAutenticacionServicio _autenticacionServicio;

        public CortesCajaController(
            ITesoreriaServicio tesoreriaServicio,
            IAutenticacionServicio autenticacionServicio)
        {
            _tesoreriaServicio = tesoreriaServicio;
            _autenticacionServicio = autenticacionServicio;
        }

        [HttpGet]
        public async Task<ActionResult<IEnumerable<CorteCajaTesoreriaDto>>> ObtenerCortes(int eventoId)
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

            var resultado = await _tesoreriaServicio.ObtenerCortesAsync(eventoId);
            if (!resultado.Exito)
            {
                return StatusCode(resultado.CodigoEstado, new { mensaje = resultado.MensajeError });
            }

            return Ok(resultado.Datos);
        }

        [HttpGet("previa")]
        public async Task<ActionResult<PreviaCorteCajaDto>> ObtenerPreviaCorte(int eventoId)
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

            var resultado = await _tesoreriaServicio.ObtenerPreviaCorteAsync(eventoId);
            if (!resultado.Exito)
            {
                return StatusCode(resultado.CodigoEstado, new { mensaje = resultado.MensajeError });
            }

            return Ok(resultado.Datos);
        }

        [HttpPost]
        public async Task<ActionResult<CorteCajaTesoreriaDto>> RegistrarCorte(
            int eventoId,
            [FromBody] PeticionRegistrarCorteCajaDto peticion)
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

            var resultado = await _tesoreriaServicio.RegistrarCorteAsync(eventoId, peticion, usuario);
            if (!resultado.Exito)
            {
                return StatusCode(resultado.CodigoEstado, new { mensaje = resultado.MensajeError });
            }

            return StatusCode(resultado.CodigoEstado, resultado.Datos);
        }

        [HttpPost("{corteId:int}/aclarar")]
        public async Task<ActionResult<CorteCajaTesoreriaDto>> RegistrarAclaracionCorte(
            int eventoId,
            int corteId,
            [FromBody] PeticionAclararCorteCajaDto peticion)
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

            var resultado = await _tesoreriaServicio.RegistrarAclaracionCorteAsync(eventoId, corteId, peticion, usuario);
            if (!resultado.Exito)
            {
                return StatusCode(resultado.CodigoEstado, new { mensaje = resultado.MensajeError });
            }

            return StatusCode(resultado.CodigoEstado, resultado.Datos);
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
