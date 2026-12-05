using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SilogisApi.Atributos;
using SilogisApi.Filtros;
using SilogisApi.Models;
using SilogisApi.Services;

namespace SilogisApi.Controllers
{
    /// <summary>
    /// Controlador exclusivo del Propietario de la Plataforma.
    /// Gestiona únicamente el padrón global de personas registradas, sin acceder ni exponer
    /// información operativa ni financiera de ninguna empresa o coliseo.
    /// </summary>
    [ApiController]
    [Route("api/administracion-plataforma")]
    [RolesPermitidos(RolUsuario.PropietarioPlataforma)]
    public class AdministracionPlataformaController : ControllerBase
    {
        private readonly IAdministracionPlataformaServicio _plataformaServicio;
        private readonly IDepuracionDatosServicio _depuracionServicio;

        public AdministracionPlataformaController(
            IAdministracionPlataformaServicio plataformaServicio,
            IDepuracionDatosServicio depuracionServicio)
        {
            _plataformaServicio = plataformaServicio;
            _depuracionServicio = depuracionServicio;
        }

        [HttpGet("resumen")]
        public async Task<ActionResult<ResumenPersonasPlataformaDto>> ObtenerResumen()
        {
            var propietario = ObtenerPropietarioAutenticado();
            if (propietario is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión como Propietario de la Plataforma." });
            }

            var resumen = await _plataformaServicio.ObtenerResumenPersonasAsync();
            return Ok(resumen);
        }

        [HttpGet("contacto-soporte")]
        public async Task<ActionResult<ConfiguracionContactoPlataformaDto>> ObtenerContactoSoporte()
        {
            if (ObtenerPropietarioAutenticado() is null)
            {
                return Forbid();
            }

            var contacto = await _plataformaServicio.ObtenerContactoSoporteAsync();
            return Ok(contacto);
        }

        [HttpPut("contacto-soporte")]
        public async Task<ActionResult<ConfiguracionContactoPlataformaDto>> ActualizarContactoSoporte(
            [FromBody] PeticionActualizarContactoPlataformaDto peticion)
        {
            var propietario = ObtenerPropietarioAutenticado();
            if (propietario is null)
            {
                return Forbid();
            }

            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            try
            {
                var contacto = await _plataformaServicio.ActualizarContactoSoporteAsync(
                    propietario.Id,
                    propietario.NombreUsuario,
                    propietario.NombreCompleto,
                    peticion);
                return Ok(contacto);
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { mensaje = ex.Message });
            }
        }

        [HttpGet("duenios")]
        public async Task<ActionResult<ListadoDueniosPlataformaDto>> ObtenerDuenios(
            [FromQuery] string? busqueda = null,
            [FromQuery] string? estado = null)
        {
            var propietario = ObtenerPropietarioAutenticado();
            if (propietario is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión como Propietario de la Plataforma." });
            }

            var listado = await _plataformaServicio.ObtenerDueniosConConteoAsync(busqueda, estado);
            return Ok(listado);
        }

        [HttpGet("personas")]
        public async Task<ActionResult<ListadoPersonasPlataformaPaginadoDto>> ObtenerPersonas(
            [FromQuery] string? busqueda = null,
            [FromQuery] string? categoria = null,
            [FromQuery] string? estado = null,
            [FromQuery] string? proveedor = null,
            [FromQuery] int pagina = 1,
            [FromQuery] int tamanoPagina = 20)
        {
            var propietario = ObtenerPropietarioAutenticado();
            if (propietario is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión como Propietario de la Plataforma." });
            }

            var resultado = await _plataformaServicio.ObtenerPersonasPaginadasAsync(
                busqueda,
                categoria,
                estado,
                proveedor,
                pagina,
                tamanoPagina);

            return Ok(resultado);
        }

        [HttpGet("personas/{id:int}")]
        public async Task<ActionResult<PersonaRegistradaPlataformaDto>> ObtenerPersonaPorId(int id)
        {
            var propietario = ObtenerPropietarioAutenticado();
            if (propietario is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión como Propietario de la Plataforma." });
            }

            var persona = await _plataformaServicio.ObtenerPersonaPorIdAsync(id);
            if (persona is null)
            {
                return NotFound(new { mensaje = "La persona registrada no existe." });
            }

            return Ok(persona);
        }

        [HttpPut("personas/{id:int}")]
        public async Task<ActionResult<PersonaRegistradaPlataformaDto>> ActualizarDatosPersona(
            int id,
            [FromBody] PeticionActualizarPersonaPlataformaDto peticion)
        {
            var propietario = ObtenerPropietarioAutenticado();
            if (propietario is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión como Propietario de la Plataforma." });
            }

            try
            {
                var actualizada = await _plataformaServicio.ActualizarDatosPersonaAsync(
                    propietario.Id,
                    propietario.NombreUsuario,
                    propietario.NombreCompleto,
                    id,
                    peticion);

                if (actualizada is null)
                {
                    return NotFound(new { mensaje = "La persona registrada no existe." });
                }

                return Ok(actualizada);
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { mensaje = ex.Message });
            }
        }

        [HttpPut("personas/{id:int}/suspender")]
        public async Task<ActionResult<PersonaRegistradaPlataformaDto>> SuspenderPersona(
            int id,
            [FromBody] PeticionSuspenderPersonaPlataformaDto peticion)
        {
            var propietario = ObtenerPropietarioAutenticado();
            if (propietario is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión como Propietario de la Plataforma." });
            }

            try
            {
                var actualizada = await _plataformaServicio.SuspenderPersonaAsync(
                    propietario.Id,
                    propietario.NombreUsuario,
                    propietario.NombreCompleto,
                    id,
                    peticion);

                if (actualizada is null)
                {
                    return NotFound(new { mensaje = "La persona registrada no existe." });
                }

                return Ok(actualizada);
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { mensaje = ex.Message });
            }
        }

        [HttpPut("personas/{id:int}/estado")]
        public async Task<ActionResult<PersonaRegistradaPlataformaDto>> CambiarEstadoActivoPersona(
            int id,
            [FromBody] PeticionCambiarEstadoActivoPersonaDto peticion)
        {
            var propietario = ObtenerPropietarioAutenticado();
            if (propietario is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión como Propietario de la Plataforma." });
            }

            try
            {
                var actualizada = await _plataformaServicio.CambiarEstadoActivoPersonaAsync(
                    propietario.Id,
                    propietario.NombreUsuario,
                    propietario.NombreCompleto,
                    id,
                    peticion);

                if (actualizada is null)
                {
                    return NotFound(new { mensaje = "La persona registrada no existe." });
                }

                return Ok(actualizada);
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { mensaje = ex.Message });
            }
        }

        [HttpPut("personas/{id:int}/clave")]
        public async Task<IActionResult> RestablecerClavePersona(
            int id,
            [FromBody] PeticionRestablecerClavePersonaPlataformaDto peticion)
        {
            var propietario = ObtenerPropietarioAutenticado();
            if (propietario is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión como Propietario de la Plataforma." });
            }

            try
            {
                var exito = await _plataformaServicio.RestablecerClavePersonaAsync(
                    propietario.Id,
                    propietario.NombreUsuario,
                    propietario.NombreCompleto,
                    id,
                    peticion);

                if (!exito)
                {
                    return NotFound(new { mensaje = "La persona registrada no existe." });
                }

                return Ok(new { mensaje = "Contraseña actualizada y sesiones previas cerradas correctamente." });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { mensaje = ex.Message });
            }
        }

        [HttpPost("personas/{id:int}/codigo-recuperacion")]
        public async Task<ActionResult<RespuestaCodigoRecuperacionDto>> GenerarCodigoRecuperacionPersona(int id)
        {
            var propietario = ObtenerPropietarioAutenticado();
            if (propietario is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión como Propietario de la Plataforma." });
            }

            try
            {
                var respuesta = await _plataformaServicio.GenerarCodigoRecuperacionPersonaAsync(
                    propietario.Id,
                    propietario.NombreUsuario,
                    propietario.NombreCompleto,
                    id);

                return Ok(respuesta);
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { mensaje = ex.Message });
            }
        }

        [HttpPost("personas/{id:int}/cerrar-sesiones")]
        public async Task<ActionResult<PersonaRegistradaPlataformaDto>> CerrarSesionesPersona(
            int id,
            [FromBody] PeticionSuspenderPersonaPlataformaDto? peticion = null)
        {
            var propietario = ObtenerPropietarioAutenticado();
            if (propietario is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión como Propietario de la Plataforma." });
            }

            var actualizada = await _plataformaServicio.RevocarSesionesPersonaAsync(
                propietario.Id,
                propietario.NombreUsuario,
                propietario.NombreCompleto,
                id,
                peticion?.Motivo);

            if (actualizada is null)
            {
                return NotFound(new { mensaje = "La persona registrada no existe." });
            }

            return Ok(actualizada);
        }

        [HttpGet("bitacora")]
        public async Task<ActionResult<HistorialBitacoraPlataformaPaginadoDto>> ObtenerBitacora(
            [FromQuery] int? usuarioAfectadoId = null,
            [FromQuery] string? busqueda = null,
            [FromQuery] int pagina = 1,
            [FromQuery] int tamanoPagina = 20)
        {
            var propietario = ObtenerPropietarioAutenticado();
            if (propietario is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión como Propietario de la Plataforma." });
            }

            var bitacora = await _plataformaServicio.ObtenerBitacoraPaginadaAsync(
                usuarioAfectadoId,
                busqueda,
                pagina,
                tamanoPagina);

            return Ok(bitacora);
        }

        [HttpGet("depuracion/sugerencias")]
        public async Task<ActionResult<ResumenSugerenciasPlataformaDto>> ObtenerSugerenciasDepuracion()
        {
            var propietario = ObtenerPropietarioAutenticado();
            if (propietario is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión como Propietario de la Plataforma." });
            }

            var sugerencias = await _depuracionServicio.ObtenerSugerenciasPlataformaAsync();
            return Ok(sugerencias);
        }

        [HttpPost("depuracion/ejecutar")]
        public async Task<ActionResult<ActaDepuracionDatosDto>> EjecutarDepuracionPlataforma(
            [FromBody] PeticionEjecutarDepuracionPlataformaDto peticion)
        {
            var propietario = ObtenerPropietarioAutenticado();
            if (propietario is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión como Propietario de la Plataforma." });
            }

            try
            {
                var acta = await _depuracionServicio.EjecutarDepuracionPlataformaAsync(
                    propietario.Id,
                    propietario.NombreUsuario,
                    propietario.NombreCompleto,
                    peticion);
                return Ok(acta);
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { mensaje = ex.Message });
            }
        }

        [HttpGet("depuracion/actas")]
        public async Task<ActionResult<List<ActaDepuracionDatosDto>>> ObtenerActasDepuracion()
        {
            var propietario = ObtenerPropietarioAutenticado();
            if (propietario is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión como Propietario de la Plataforma." });
            }

            var actas = await _depuracionServicio.ObtenerActasPlataformaAsync();
            return Ok(actas);
        }

        [HttpGet("depuracion/actas/{actaId:int}")]
        public async Task<ActionResult<ActaDepuracionDatosDto>> ObtenerActaDepuracionPorId(int actaId)
        {
            var propietario = ObtenerPropietarioAutenticado();
            if (propietario is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión como Propietario de la Plataforma." });
            }

            var acta = await _depuracionServicio.ObtenerActaPlataformaPorIdAsync(actaId);
            if (acta is null)
            {
                return NotFound(new { mensaje = "El acta de depuración solicitada no existe." });
            }

            return Ok(acta);
        }

        private UsuarioSistema? ObtenerPropietarioAutenticado()
        {
            if (HttpContext.Items.TryGetValue(
                AutorizacionApiFiltro.ClaveUsuarioAutenticado,
                out var valor)
                && valor is UsuarioSistema usuario
                && usuario.Rol == RolUsuario.PropietarioPlataforma)
            {
                return usuario;
            }

            return null;
        }

        // ── Usuarios Comunes ─────────────────────────────────────────────────────

        /// <summary>
        /// Lista los usuarios comunes registrados (sin coliseo), con filtros opcionales.
        /// Solo accesible para el Propietario de la plataforma.
        /// </summary>
        [HttpGet("usuarios-comunes")]
        public async Task<ActionResult<ListadoUsuariosComunesDto>> ObtenerUsuariosComunes(
            [FromQuery] string? busqueda = null,
            [FromQuery] string? estado = null,
            [FromQuery] int pagina = 1,
            [FromQuery] int tamanoPagina = 20)
        {
            var propietario = ObtenerPropietarioAutenticado();
            if (propietario is null)
                return Forbid();

            var resultado = await _plataformaServicio.ObtenerUsuariosComunesPaginadosAsync(busqueda, estado, pagina, tamanoPagina);
            return Ok(resultado);
        }

        /// <summary>
        /// Convierte un usuario común en Dueño creando su empresa/coliseo.
        /// Solo accesible para el Propietario de la plataforma.
        /// </summary>
        [HttpPost("usuarios-comunes/{id:int}/asignar-duenio")]
        public async Task<ActionResult<DuenioResumenPlataformaDto>> AsignarDuenio(
            int id,
            [FromBody] PeticionAsignarDuenioPlataformaDto peticion)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            var propietario = ObtenerPropietarioAutenticado();
            if (propietario is null)
                return Forbid();

            try
            {
                var resultado = await _plataformaServicio.AsignarDuenioDesdeUsuarioComunAsync(
                    propietario.Id,
                    propietario.NombreUsuario,
                    propietario.NombreCompleto,
                    id,
                    peticion);

                return Ok(resultado);
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { mensaje = ex.Message });
            }
        }

        [HttpPost("usuarios-comunes/{id:int}/rechazar-solicitud")]
        public async Task<IActionResult> RechazarSolicitudDuenio(
            int id,
            [FromBody] PeticionRechazarSolicitudDuenioDto peticion)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            var propietario = ObtenerPropietarioAutenticado();
            if (propietario is null)
                return Forbid();

            try
            {
                await _plataformaServicio.RechazarSolicitudDuenioAsync(
                    propietario.Id,
                    propietario.NombreUsuario,
                    propietario.NombreCompleto,
                    id,
                    peticion);

                return Ok(new { mensaje = "La solicitud fue rechazada y el usuario podrá volver a enviarla." });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { mensaje = ex.Message });
            }
        }
    }
}
