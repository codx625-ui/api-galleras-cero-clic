using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SilogisApi.Atributos;
using SilogisApi.Data;
using SilogisApi.Filtros;
using SilogisApi.Models;

namespace SilogisApi.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class EmpresaController : ControllerBase
    {
        private static readonly Regex RegexRuc = new("^\\d{11}$", RegexOptions.Compiled);
        private static readonly Regex RegexCelular = new("^9\\d{8}$", RegexOptions.Compiled);

        private readonly ApplicationDbContext _contexto;

        public EmpresaController(ApplicationDbContext contexto)
        {
            _contexto = contexto;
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
            if (correoContacto is not null && correoContacto.Length > 150)
            {
                return BadRequest(new { mensaje = "El correo de contacto no puede exceder los 150 caracteres." });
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
