using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SilogisApi.Atributos;
using SilogisApi.Filtros;
using SilogisApi.Models;
using SilogisApi.Services;

namespace SilogisApi.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class UsuariosController : ControllerBase
    {
        private readonly IAutenticacionServicio _autenticacionServicio;
        private readonly IServicioCorreoElectronico _servicioCorreo;

        public UsuariosController(
            IAutenticacionServicio autenticacionServicio,
            IServicioCorreoElectronico servicioCorreo)
        {
            _autenticacionServicio = autenticacionServicio;
            _servicioCorreo = servicioCorreo;
        }

        [HttpGet("mi-perfil")]
        public async Task<ActionResult<UsuarioDto>> ObtenerMiPerfil()
        {
            var usuarioActual = ObtenerUsuarioAutenticado();
            if (usuarioActual is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión para consultar su perfil." });
            }

            var perfil = await _autenticacionServicio.ObtenerMiPerfilAsync(usuarioActual.EmpresaId, usuarioActual.Id);
            if (perfil is null)
            {
                return NotFound(new { mensaje = "No se encontró el perfil de la cuenta." });
            }

            return Ok(perfil);
        }

        [HttpPut("mi-perfil")]
        public async Task<ActionResult<UsuarioDto>> ActualizarMiPerfil(
            [FromBody] PeticionActualizarMiPerfilDto peticion)
        {
            var usuarioActual = ObtenerUsuarioAutenticado();
            if (usuarioActual is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión para actualizar su perfil." });
            }

            if (usuarioActual.Rol != RolUsuario.Duenio && usuarioActual.Rol != RolUsuario.PropietarioPlataforma)
            {
                return StatusCode(
                    StatusCodes.Status403Forbidden,
                    new { mensaje = "La identidad del personal solo puede ser modificada por el Dueño." });
            }

            try
            {
                var perfil = await _autenticacionServicio.ActualizarMiPerfilAsync(
                    usuarioActual.EmpresaId,
                    usuarioActual.Id,
                    peticion);

                if (perfil is null)
                {
                    return NotFound(new { mensaje = "No se encontró el perfil de la cuenta." });
                }

                return Ok(perfil);
            }
            catch (InvalidOperationException ex) when (ex.InnerException is Npgsql.NpgsqlException)
            {
                return StatusCode(
                    StatusCodes.Status503ServiceUnavailable,
                    new { mensaje = "El servidor está experimentando alta demanda. Intenta nuevamente en unos segundos." });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { mensaje = ex.Message });
            }
        }

        [HttpPut("mi-clave")]
        public async Task<IActionResult> CambiarMiClave([FromBody] PeticionCambiarMiClaveDto peticion)
        {
            var usuarioActual = ObtenerUsuarioAutenticado();
            if (usuarioActual is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión para cambiar su contraseña." });
            }

            if (usuarioActual.Rol != RolUsuario.Duenio && usuarioActual.Rol != RolUsuario.PropietarioPlataforma)
            {
                return StatusCode(
                    StatusCodes.Status403Forbidden,
                    new { mensaje = "Las credenciales del equipo solo las administra el Dueño." });
            }

            try
            {
                await _autenticacionServicio.CambiarMiClaveAsync(usuarioActual.EmpresaId, usuarioActual.Id, peticion);
                return Ok(new { mensaje = "Tu contraseña se actualizó correctamente." });
            }
            catch (InvalidOperationException ex) when (ex.InnerException is Npgsql.NpgsqlException)
            {
                return StatusCode(
                    StatusCodes.Status503ServiceUnavailable,
                    new { mensaje = "El servidor está experimentando alta demanda. Intenta nuevamente en unos segundos." });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { mensaje = ex.Message });
            }
        }

        [HttpPost("mi-codigo-recuperacion")]
        public async Task<ActionResult<RespuestaCodigoRecuperacionDto>> GenerarMiCodigoRecuperacion()
        {
            var usuarioActual = ObtenerUsuarioAutenticado();
            if (usuarioActual is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión para generar un código de recuperación." });
            }

            if (usuarioActual.Rol != RolUsuario.Duenio && usuarioActual.Rol != RolUsuario.PropietarioPlataforma)
            {
                return StatusCode(
                    StatusCodes.Status403Forbidden,
                    new { mensaje = "Los códigos de recuperación solo los administra el Dueño." });
            }

            try
            {
                var respuesta = await _autenticacionServicio.GenerarCodigoRecuperacionAsync(
                    usuarioActual.EmpresaId,
                    usuarioActual.Id);
                return Ok(respuesta);
            }
            catch (InvalidOperationException ex) when (ex.InnerException is Npgsql.NpgsqlException)
            {
                return StatusCode(
                    StatusCodes.Status503ServiceUnavailable,
                    new { mensaje = "El servidor está experimentando alta demanda. Intenta nuevamente en unos segundos." });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { mensaje = ex.Message });
            }
        }

        [RolesPermitidos(RolUsuario.Duenio)]
        [HttpGet]
        public async Task<ActionResult<List<UsuarioDto>>> ObtenerTodos()
        {
            var usuarioActual = ObtenerUsuarioAutenticado();
            if (usuarioActual is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión para consultar el equipo." });
            }

            var usuarios = await _autenticacionServicio.ObtenerUsuariosAsync(usuarioActual.EmpresaId);
            return Ok(usuarios);
        }

        [RolesPermitidos(RolUsuario.Duenio)]
        [HttpPost]
        public async Task<ActionResult<RespuestaCrearUsuarioConInvitacionDto>> CrearUsuario(
            [FromBody] PeticionCrearUsuarioDto peticion)
        {
            var usuarioActual = ObtenerUsuarioAutenticado();
            if (usuarioActual is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión para registrar personal." });
            }

            try
            {
                var resultado = await _autenticacionServicio.CrearUsuarioAsync(
                    usuarioActual.EmpresaId,
                    usuarioActual.Id,
                    peticion);
                return CreatedAtAction(nameof(ObtenerTodos), new { id = resultado.Usuario.Id }, resultado);
            }
            catch (InvalidOperationException ex) when (ex.InnerException is Npgsql.NpgsqlException)
            {
                return StatusCode(
                    StatusCodes.Status503ServiceUnavailable,
                    new { mensaje = "El servidor está experimentando alta demanda. Intenta nuevamente en unos segundos." });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { mensaje = ex.Message });
            }
        }

        [RolesPermitidos(RolUsuario.Duenio)]
        [EnableRateLimiting("inicio-sesion")]
        [HttpPost("{id:int}/reenviar-invitacion")]
        public async Task<IActionResult> ReenviarInvitacion(int id)
        {
            var usuarioActual = ObtenerUsuarioAutenticado();
            if (usuarioActual is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión para gestionar invitaciones." });
            }

            try
            {
                var exito = await _autenticacionServicio.ReenviarInvitacionAsync(
                    usuarioActual.EmpresaId,
                    usuarioActual.Id,
                    id);

                if (exito)
                {
                    return Ok(new { mensaje = "Invitación reenviada correctamente al correo.", exitoso = true });
                }

                var proveedor = _servicioCorreo.ObtenerProveedorActivo();
                var mensajeFallo = string.Equals(proveedor, "Clerk", StringComparison.OrdinalIgnoreCase)
                    ? "Clerk no pudo entregar el correo de invitación. Verifica la clave secreta de Clerk o la dirección del destinatario."
                    : "No se pudo entregar el correo. Verifica la configuración del servicio de correo o la dirección del destinatario.";

                return BadRequest(new
                {
                    mensaje = mensajeFallo,
                    exitoso = false
                });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { mensaje = ex.Message, exitoso = false });
            }
        }

        [RolesPermitidos(RolUsuario.Duenio)]
        [EnableRateLimiting("inicio-sesion")]
        [HttpPost("probar-correo")]
        public async Task<IActionResult> ProbarCorreo()
        {
            var usuarioActual = ObtenerUsuarioAutenticado();
            if (usuarioActual is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión para probar el correo." });
            }

            if (!_servicioCorreo.EstaConfigurado())
            {
                return BadRequest(new
                {
                    mensaje = "El servicio de correo no está configurado en el servidor.",
                    exitoso = false
                });
            }

            var correoDestino = usuarioActual.CorreoElectronico;
            if (string.IsNullOrWhiteSpace(correoDestino))
            {
                return BadRequest(new
                {
                    mensaje = "Su cuenta de Dueño no tiene un correo electrónico registrado en su perfil. Actualícelo en Perfil para recibir la prueba.",
                    exitoso = false
                });
            }

            var nombreColiseo = !string.IsNullOrWhiteSpace(usuarioActual.NombreEmpresa)
                ? usuarioActual.NombreEmpresa
                : (usuarioActual.Empresa?.NombreComercial ?? "Coliseo Gallero");
            var resultadoPrueba = await _servicioCorreo.EnviarCorreoPruebaDetalladoAsync(correoDestino, nombreColiseo);

            if (resultadoPrueba.Exitoso)
            {
                return Ok(new
                {
                    mensaje = $"Correo de prueba enviado con éxito a {correoDestino} mediante {resultadoPrueba.ProveedorUsado}. Revise su bandeja de entrada o spam.",
                    exitoso = true
                });
            }

            return BadRequest(new
            {
                mensaje = resultadoPrueba.ErrorDetalle
                    ?? "No se pudo enviar el correo de prueba con el proveedor configurado.",
                exitoso = false
            });
        }

        [RolesPermitidos(RolUsuario.Duenio)]
        [HttpPut("{id:int}")]
        public async Task<ActionResult<UsuarioDto>> ActualizarUsuario(
            int id,
            [FromBody] PeticionActualizarUsuarioDto peticion)
        {
            var usuarioActual = ObtenerUsuarioAutenticado();
            if (usuarioActual is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión para editar personal." });
            }

            try
            {
                var actualizado = await _autenticacionServicio.ActualizarUsuarioAsync(
                    usuarioActual.EmpresaId,
                    usuarioActual.Id,
                    id,
                    peticion);

                if (actualizado is null)
                {
                    return NotFound(new { mensaje = "Usuario no encontrado." });
                }

                return Ok(actualizado);
            }
            catch (InvalidOperationException ex) when (ex.InnerException is Npgsql.NpgsqlException)
            {
                return StatusCode(
                    StatusCodes.Status503ServiceUnavailable,
                    new { mensaje = "El servidor está experimentando alta demanda. Intenta nuevamente en unos segundos." });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { mensaje = ex.Message });
            }
        }

        [RolesPermitidos(RolUsuario.Duenio)]
        [HttpPut("{id:int}/clave")]
        public async Task<IActionResult> RestablecerClave(
            int id,
            [FromBody] PeticionCambiarClaveUsuarioDto peticion)
        {
            var usuarioActual = ObtenerUsuarioAutenticado();
            if (usuarioActual is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión para restablecer contraseñas." });
            }

            try
            {
                var exito = await _autenticacionServicio.RestablecerClaveUsuarioAsync(
                    usuarioActual.EmpresaId,
                    id,
                    peticion.NuevaClave);

                if (!exito)
                {
                    return NotFound(new { mensaje = "Usuario no encontrado." });
                }

                return Ok(new { mensaje = "Contraseña actualizada correctamente." });
            }
            catch (InvalidOperationException ex) when (ex.InnerException is Npgsql.NpgsqlException)
            {
                return StatusCode(
                    StatusCodes.Status503ServiceUnavailable,
                    new { mensaje = "El servidor está experimentando alta demanda. Intenta nuevamente en unos segundos." });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { mensaje = ex.Message });
            }
        }

        [RolesPermitidos(RolUsuario.Duenio)]
        [HttpPut("{id:int}/estado")]
        public async Task<IActionResult> CambiarEstado(int id, [FromBody] bool activo)
        {
            var usuarioActual = ObtenerUsuarioAutenticado();
            if (usuarioActual is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión para actualizar estados." });
            }

            try
            {
                var exito = await _autenticacionServicio.CambiarEstadoUsuarioAsync(
                    usuarioActual.EmpresaId,
                    usuarioActual.Id,
                    id,
                    activo);

                if (!exito)
                {
                    return NotFound(new { mensaje = "Usuario no encontrado." });
                }

                return Ok(new { mensaje = "Estado de usuario actualizado correctamente." });
            }
            catch (InvalidOperationException ex) when (ex.InnerException is Npgsql.NpgsqlException)
            {
                return StatusCode(
                    StatusCodes.Status503ServiceUnavailable,
                    new { mensaje = "El servidor está experimentando alta demanda. Intenta nuevamente en unos segundos." });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { mensaje = ex.Message });
            }
        }

        [RolesPermitidos(RolUsuario.Duenio, RolUsuario.Administrador)]
        [HttpPost("{id:int}/cerrar-sesiones")]
        public async Task<IActionResult> CerrarSesionesUsuario(int id)
        {
            var usuarioActual = ObtenerUsuarioAutenticado();
            if (usuarioActual is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión para cerrar sesiones del personal." });
            }

            try
            {
                var exito = await _autenticacionServicio.CerrarSesionesUsuarioEmpresaAsync(
                    usuarioActual.EmpresaId,
                    usuarioActual.Id,
                    id);

                if (!exito)
                {
                    return NotFound(new { mensaje = "Usuario no encontrado." });
                }

                return Ok(new { mensaje = "Sesiones del usuario cerradas y dispositivo liberado correctamente." });
            }
            catch (InvalidOperationException ex) when (ex.InnerException is Npgsql.NpgsqlException)
            {
                return StatusCode(
                    StatusCodes.Status503ServiceUnavailable,
                    new { mensaje = "El servidor está experimentando alta demanda. Intenta nuevamente en unos segundos." });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { mensaje = ex.Message });
            }
        }

        private UsuarioSistema? ObtenerUsuarioAutenticado()
        {
            return HttpContext.Items.TryGetValue(
                AutorizacionApiFiltro.ClaveUsuarioAutenticado,
                out var valor)
                ? valor as UsuarioSistema
                : null;
        }
    }
}
