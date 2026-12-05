using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SilogisApi.Models;
using SilogisApi.Services;

namespace SilogisApi.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [AllowAnonymous]
    public class AutenticacionController : ControllerBase
    {
        private readonly IAutenticacionServicio _autenticacionServicio;

        public AutenticacionController(IAutenticacionServicio autenticacionServicio)
        {
            _autenticacionServicio = autenticacionServicio;
        }

        [EnableRateLimiting("inicio-sesion")]
        [HttpPost("login")]
        public async Task<ActionResult<RespuestaLoginDto>> IniciarSesion([FromBody] PeticionLoginDto peticion)
        {
            try
            {
                var respuesta = await _autenticacionServicio.IniciarSesionAsync(
                    peticion.NombreUsuario,
                    peticion.Clave,
                    peticion.CodigoColiseo,
                    peticion.DispositivoId,
                    peticion.EtiquetaDispositivo);

                if (respuesta is null)
                {
                    return Unauthorized(new { mensaje = "Datos de acceso incorrectos." });
                }

                return Ok(respuesta);
            }
            catch (SeleccionColiseoRequeridaException ex)
            {
                return Conflict(new
                {
                    requiereSeleccionColiseo = true,
                    mensaje = ex.Message,
                    coliseos = ex.ColiseosDisponibles
                });
            }
            catch (SesionActivaEnOtroDispositivoException ex)
            {
                return Conflict(new
                {
                    sesionActivaEnOtroDispositivo = true,
                    mensaje = ex.Message,
                    etiquetaDispositivo = ex.EtiquetaDispositivoActivo,
                    ultimaActividadUtc = ex.UltimaActividadUtc
                });
            }
            catch (CuentaSuspendidaPlataformaException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new
                {
                    cuentaSuspendida = true,
                    mensaje = ex.Message,
                    motivo = ex.Motivo,
                    whatsappSoporte = ex.WhatsappSoporte,
                    correoSoporte = ex.CorreoSoporte
                });
            }
        }

        [HttpPost("cerrar-sesion")]
        public async Task<IActionResult> CerrarSesion()
        {
            var usuarioActual = await ObtenerUsuarioDesdeAutorizacionAsync();
            if (usuarioActual is null)
            {
                return Ok(new { mensaje = "Sesión cerrada." });
            }

            await _autenticacionServicio.CerrarSesionAsync(usuarioActual.EmpresaId, usuarioActual.Id, usuarioActual.Rol);
            return Ok(new { mensaje = "Sesión cerrada correctamente." });
        }

        [HttpGet("mi-estado-plataforma")]
        public async Task<IActionResult> ObtenerMiEstadoPlataforma()
        {
            var usuarioActual = await ObtenerUsuarioDesdeAutorizacionAsync();
            if (usuarioActual is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión para consultar el estado de su cuenta." });
            }

            var estado = await _autenticacionServicio.ObtenerEstadoUsuarioComunAsync(usuarioActual.Id);
            if (estado is null)
            {
                return NotFound(new { mensaje = "No se encontró el usuario." });
            }

            return Ok(estado);
        }

        [HttpPut("mi-solicitud-duenio")]
        public async Task<IActionResult> ActualizarMiSolicitudDuenio([FromBody] PeticionActualizarSolicitudDuenioDto peticion)
        {
            var usuarioActual = await ObtenerUsuarioDesdeAutorizacionAsync();
            if (usuarioActual is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión para actualizar su solicitud." });
            }

            try
            {
                var estado = await _autenticacionServicio.ActualizarSolicitudDuenioAsync(
                    usuarioActual.Id,
                    peticion);
                if (estado is null)
                {
                    return NotFound(new { mensaje = "No se encontró el usuario." });
                }

                return Ok(estado);
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { mensaje = ex.Message });
            }
        }

        [HttpPost("acceso-rapido/registrar")]
        public async Task<ActionResult<RespuestaAccesoRapidoDto>> RegistrarAccesoRapido(
            [FromBody] PeticionRegistrarAccesoRapidoDto peticion)
        {
            var usuarioActual = await ObtenerUsuarioDesdeAutorizacionAsync();
            if (usuarioActual is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión para guardar el acceso rápido en este dispositivo." });
            }

            try
            {
                var respuesta = await _autenticacionServicio.RegistrarAccesoRapidoAsync(
                    usuarioActual.EmpresaId,
                    usuarioActual.Id,
                    peticion);
                return Ok(respuesta);
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { mensaje = ex.Message });
            }
        }

        [EnableRateLimiting("acceso-rapido")]
        [HttpPost("acceso-rapido/iniciar")]
        public async Task<ActionResult<RespuestaLoginDto>> IniciarSesionRapida(
            [FromBody] PeticionIniciarSesionRapidaDto peticion)
        {
            try
            {
                var respuesta = await _autenticacionServicio.IniciarSesionRapidaAsync(peticion);
                if (respuesta is null)
                {
                    return Unauthorized(new
                    {
                        accesoRapidoInvalido = true,
                        mensaje = "El acceso rápido guardado ya no es válido o expiró. Inicia sesión con tus credenciales."
                    });
                }

                return Ok(respuesta);
            }
            catch (SeleccionColiseoRequeridaException ex)
            {
                return Conflict(new
                {
                    requiereSeleccionColiseo = true,
                    mensaje = ex.Message,
                    coliseos = ex.ColiseosDisponibles
                });
            }
            catch (SesionActivaEnOtroDispositivoException ex)
            {
                return Conflict(new
                {
                    sesionActivaEnOtroDispositivo = true,
                    mensaje = ex.Message,
                    etiquetaDispositivo = ex.EtiquetaDispositivoActivo,
                    ultimaActividadUtc = ex.UltimaActividadUtc
                });
            }
            catch (CuentaSuspendidaPlataformaException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new
                {
                    cuentaSuspendida = true,
                    mensaje = ex.Message,
                    motivo = ex.Motivo,
                    whatsappSoporte = ex.WhatsappSoporte,
                    correoSoporte = ex.CorreoSoporte
                });
            }
        }

        [EnableRateLimiting("acceso-rapido")]
        [HttpPost("acceso-rapido/revocar")]
        public async Task<IActionResult> RevocarAccesoRapido(
            [FromBody] PeticionRevocarAccesoRapidoDto peticion)
        {
            await _autenticacionServicio.RevocarAccesoRapidoAsync(peticion);
            return Ok(new { mensaje = "Acceso rápido eliminado de este dispositivo." });
        }

        [EnableRateLimiting("inicio-sesion")]
        [HttpPost("clerk-sincronizar")]
        public async Task<ActionResult<RespuestaSincronizarClerkDto>> SincronizarConClerk(
            [FromBody] PeticionSincronizarClerkDto peticion)
        {
            try
            {
                var respuesta = await _autenticacionServicio.SincronizarSesionClerkAsync(peticion);
                return Ok(respuesta);
            }
            catch (SeleccionColiseoRequeridaException ex)
            {
                return Conflict(new
                {
                    requiereSeleccionColiseo = true,
                    mensaje = ex.Message,
                    coliseos = ex.ColiseosDisponibles
                });
            }
            catch (SesionActivaEnOtroDispositivoException ex)
            {
                return Conflict(new
                {
                    sesionActivaEnOtroDispositivo = true,
                    mensaje = ex.Message,
                    etiquetaDispositivo = ex.EtiquetaDispositivoActivo,
                    ultimaActividadUtc = ex.UltimaActividadUtc
                });
            }
            catch (CuentaSuspendidaPlataformaException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new
                {
                    cuentaSuspendida = true,
                    mensaje = ex.Message,
                    motivo = ex.Motivo,
                    whatsappSoporte = ex.WhatsappSoporte,
                    correoSoporte = ex.CorreoSoporte
                });
            }
            catch (UnauthorizedAccessException ex)
            {
                return Unauthorized(new { mensaje = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { mensaje = ex.Message });
            }
        }

        [EnableRateLimiting("inicio-sesion")]
        [HttpPost("recuperar-clave")]
        public async Task<IActionResult> RecuperarClave([FromBody] PeticionRecuperarClaveDto peticion)
        {
            try
            {
                await _autenticacionServicio.RecuperarClaveConCodigoAsync(peticion);
                return Ok(new { mensaje = "Contraseña restablecida correctamente. Ya puedes iniciar sesión." });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { mensaje = ex.Message });
            }
        }

        [EnableRateLimiting("inicio-sesion")]
        [HttpGet("invitacion/{token}")]
        public async Task<ActionResult<DetalleInvitacionPublicaDto>> ConsultarInvitacion(string token)
        {
            var detalle = await _autenticacionServicio.ObtenerDetalleInvitacionAsync(token);
            if (detalle is null)
            {
                return NotFound(new { mensaje = "El enlace de invitación es inválido o no existe." });
            }

            return Ok(detalle);
        }

        [EnableRateLimiting("inicio-sesion")]
        [HttpPost("aceptar-invitacion")]
        public async Task<ActionResult<RespuestaLoginDto>> AceptarInvitacion(
            [FromBody] PeticionAceptarInvitacionDto peticion)
        {
            try
            {
                var sesion = await _autenticacionServicio.AceptarInvitacionAsync(peticion);
                return Ok(sesion);
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { mensaje = ex.Message });
            }
        }

        [HttpGet("roles")]
        public ActionResult<IEnumerable<object>> ObtenerRolesDisponibles()
        {
            var roles = Enum.GetValues<RolUsuario>()
                .Where(r =>
                    r != RolUsuario.SecretarioActa
                    && r != RolUsuario.PropietarioPlataforma
                    && r != RolUsuario.UsuarioComun)
                .OrderBy(JerarquiaRoles.ObtenerNivelJerarquico)
                .Select(r => new
                {
                    Valor = (int)r,
                    Clave = r.ToString(),
                    Nivel = JerarquiaRoles.ObtenerNivelJerarquico(r),
                    Nombre = JerarquiaRoles.ObtenerEtiquetaRol(r)
                });

            return Ok(roles);
        }

        private async Task<UsuarioSistema?> ObtenerUsuarioDesdeAutorizacionAsync()
        {
            var cabecera = Request.Headers.Authorization.ToString();
            if (string.IsNullOrWhiteSpace(cabecera)
                || !cabecera.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var token = cabecera["Bearer ".Length..].Trim();
            if (string.IsNullOrWhiteSpace(token))
            {
                return null;
            }

            return await _autenticacionServicio.ValidarTokenAsync(token);
        }
    }

}
