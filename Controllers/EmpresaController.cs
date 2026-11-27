using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SilogisApi.Atributos;
using SilogisApi.Data;
using SilogisApi.Filtros;
using SilogisApi.Models;
using SilogisApi.Services;

namespace SilogisApi.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class EmpresaController : ControllerBase
    {
        private static readonly Regex RegexRuc = new("^\\d{11}$", RegexOptions.Compiled);
        private static readonly Regex RegexCelular = new("^9\\d{8}$", RegexOptions.Compiled);
        private static readonly Regex RegexCorreo = new(
            "^[^\\s@]+@[^\\s@]+\\.[^\\s@]{2,}$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private readonly ApplicationDbContext _contexto;
        private readonly IDepuracionDatosServicio _depuracionServicio;

        public EmpresaController(
            ApplicationDbContext contexto,
            IDepuracionDatosServicio depuracionServicio)
        {
            _contexto = contexto;
            _depuracionServicio = depuracionServicio;
        }

        [RolesPermitidos(RolUsuario.Duenio)]
        [HttpGet("actual")]
        public async Task<ActionResult<EmpresaColiseoDto>> ObtenerEmpresaActual()
        {
            var usuario = HttpContext.Items.TryGetValue(
                AutorizacionApiFiltro.ClaveUsuarioAutenticado,
                out var valor)
                ? valor as UsuarioSistema
                : null;

            if (usuario is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión para consultar la empresa." });
            }

            var empresa = await _contexto.EmpresasColiseo
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == usuario.EmpresaId);

            if (empresa is null)
            {
                return NotFound(new { mensaje = "Empresa no encontrada." });
            }

            var totalEventos = await _contexto.EventosGallera.CountAsync();
            var totalUsuariosActivos = await _contexto.UsuariosSistema
                .CountAsync(u => u.Activo && u.Rol != RolUsuario.SecretarioActa);

            return Ok(MapearDto(empresa, totalEventos, totalUsuariosActivos));
        }

        [RolesPermitidos(RolUsuario.Duenio)]
        [HttpPut("actual")]
        public async Task<ActionResult<EmpresaColiseoDto>> ActualizarEmpresaActual(
            [FromBody] PeticionActualizarEmpresaDto peticion)
        {
            var usuario = HttpContext.Items.TryGetValue(
                AutorizacionApiFiltro.ClaveUsuarioAutenticado,
                out var valor)
                ? valor as UsuarioSistema
                : null;

            if (usuario is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión para actualizar la empresa." });
            }

            var nombreComercial = peticion.NombreComercial?.Trim() ?? string.Empty;
            if (nombreComercial.Length < 3 || nombreComercial.Length > 150)
            {
                return BadRequest(new { mensaje = "El nombre comercial debe tener entre 3 y 150 caracteres." });
            }

            var ruc = string.IsNullOrWhiteSpace(peticion.Ruc) ? null : peticion.Ruc.Trim();
            if (ruc is not null && !RegexRuc.IsMatch(ruc))
            {
                return BadRequest(new { mensaje = "El RUC debe tener exactamente 11 dígitos numéricos." });
            }

            var telefono = string.IsNullOrWhiteSpace(peticion.Telefono) ? null : peticion.Telefono.Trim();
            if (telefono is not null && !RegexCelular.IsMatch(telefono))
            {
                return BadRequest(new { mensaje = "El teléfono debe tener 9 dígitos e iniciar con 9." });
            }

            var ciudad = string.IsNullOrWhiteSpace(peticion.Ciudad) ? "Lima" : peticion.Ciudad.Trim();
            if (ciudad.Length > 80)
            {
                return BadRequest(new { mensaje = "La ciudad no puede exceder los 80 caracteres." });
            }

            var razonSocial = string.IsNullOrWhiteSpace(peticion.RazonSocial) ? null : peticion.RazonSocial.Trim();
            if (razonSocial is not null && razonSocial.Length > 180)
            {
                return BadRequest(new { mensaje = "La razón social no puede exceder los 180 caracteres." });
            }

            var direccion = string.IsNullOrWhiteSpace(peticion.Direccion) ? null : peticion.Direccion.Trim();
            if (direccion is not null && direccion.Length > 200)
            {
                return BadRequest(new { mensaje = "La dirección no puede exceder los 200 caracteres." });
            }

            var correoContacto = string.IsNullOrWhiteSpace(peticion.CorreoContacto) ? null : peticion.CorreoContacto.Trim();
            if (correoContacto is not null && (correoContacto.Length > 150 || !RegexCorreo.IsMatch(correoContacto)))
            {
                return BadRequest(new { mensaje = "Ingrese un correo de contacto válido (máximo 150 caracteres)." });
            }

            var empresa = await _contexto.EmpresasColiseo
                .FirstOrDefaultAsync(e => e.Id == usuario.EmpresaId);

            if (empresa is null)
            {
                return NotFound(new { mensaje = "Empresa no encontrada." });
            }

            empresa.NombreComercial = nombreComercial;
            empresa.RazonSocial = razonSocial;
            empresa.Ruc = ruc;
            empresa.Ciudad = ciudad;
            empresa.Direccion = direccion;
            empresa.Telefono = telefono;
            empresa.CorreoContacto = correoContacto;

            await _contexto.SaveChangesAsync();

            var totalEventos = await _contexto.EventosGallera.CountAsync();
            var totalUsuariosActivos = await _contexto.UsuariosSistema
                .CountAsync(u => u.Activo && u.Rol != RolUsuario.SecretarioActa);

            return Ok(MapearDto(empresa, totalEventos, totalUsuariosActivos));
        }

        [RolesPermitidos(RolUsuario.Duenio)]
        [HttpGet("depuracion/previa")]
        public async Task<ActionResult<PreviaDepuracionEmpresaDto>> ObtenerPreviaDepuracion()
        {
            var usuario = ObtenerUsuarioAutenticado();
            if (usuario is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión como Dueño para consultar la depuración." });
            }

            var previa = await _depuracionServicio.ObtenerPreviaEmpresaAsync(usuario.EmpresaId);
            return Ok(previa);
        }

        [RolesPermitidos(RolUsuario.Duenio)]
        [HttpPost("depuracion/ejecutar")]
        public async Task<ActionResult<ActaDepuracionDatosDto>> EjecutarDepuracion(
            [FromBody] PeticionEjecutarDepuracionEmpresaDto peticion)
        {
            var usuario = ObtenerUsuarioAutenticado();
            if (usuario is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión como Dueño para ejecutar el blanqueo de datos." });
            }

            try
            {
                var acta = await _depuracionServicio.EjecutarDepuracionEmpresaAsync(
                    usuario.EmpresaId,
                    usuario,
                    peticion);
                return Ok(acta);
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { mensaje = ex.Message });
            }
        }

        [RolesPermitidos(RolUsuario.Duenio)]
        [HttpGet("depuracion/actas")]
        public async Task<ActionResult<List<ActaDepuracionDatosDto>>> ObtenerActasDepuracion()
        {
            var usuario = ObtenerUsuarioAutenticado();
            if (usuario is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión como Dueño para consultar el historial de reportes." });
            }

            var actas = await _depuracionServicio.ObtenerActasEmpresaAsync(usuario.EmpresaId);
            return Ok(actas);
        }

        [RolesPermitidos(RolUsuario.Duenio)]
        [HttpGet("depuracion/actas/{actaId:int}")]
        public async Task<ActionResult<ActaDepuracionDatosDto>> ObtenerActaDepuracionPorId(int actaId)
        {
            var usuario = ObtenerUsuarioAutenticado();
            if (usuario is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión como Dueño para consultar el acta." });
            }

            var acta = await _depuracionServicio.ObtenerActaEmpresaPorIdAsync(usuario.EmpresaId, actaId);
            if (acta is null)
            {
                return NotFound(new { mensaje = "El acta de depuración solicitada no existe." });
            }

            return Ok(acta);
        }

        private UsuarioSistema? ObtenerUsuarioAutenticado()
        {
            return HttpContext.Items.TryGetValue(
                AutorizacionApiFiltro.ClaveUsuarioAutenticado,
                out var valor)
                ? valor as UsuarioSistema
                : null;
        }

        private static EmpresaColiseoDto MapearDto(
            EmpresaColiseo empresa,
            int totalEventos,
            int totalUsuariosActivos)
        {
            return new EmpresaColiseoDto
            {
                Id = empresa.Id,
                CodigoAcceso = empresa.CodigoAcceso,
                NombreComercial = empresa.NombreComercial,
                RazonSocial = empresa.RazonSocial,
                Ruc = empresa.Ruc,
                Ciudad = empresa.Ciudad,
                Direccion = empresa.Direccion,
                Telefono = empresa.Telefono,
                CorreoContacto = empresa.CorreoContacto,
                Activa = empresa.Activa,
                FechaRegistro = empresa.FechaRegistro,
                TotalEventos = totalEventos,
                TotalUsuariosActivos = totalUsuariosActivos
            };
        }
    }
}
