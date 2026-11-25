using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SilogisApi.Atributos;
using SilogisApi.Data;
using SilogisApi.Models;

namespace SilogisApi.Controllers
{
    [ApiController]
    [Route("api/auditoria")]
    [RolesPermitidos(RolUsuario.Duenio, RolUsuario.Administrador)]
    public class AuditoriaController : ControllerBase
    {
        private readonly ApplicationDbContext _context;

        public AuditoriaController(ApplicationDbContext context)
        {
            _context = context;
        }

        [HttpGet("eventos/{eventoId:int}")]
        public async Task<ActionResult<AuditoriaEventoDto>> ObtenerAuditoriaEvento(
            int eventoId,
            [FromQuery] RolUsuario? rol = null,
            [FromQuery] int pagina = 1)
        {
            if (rol.HasValue && !Enum.IsDefined(rol.Value))
            {
                return BadRequest("El rol indicado no es válido.");
            }

            if (pagina < 1 || pagina > 1000000)
            {
                return BadRequest("El número de página debe estar dentro del rango permitido.");
            }

            var eventoExiste = await _context.EventosGallera
                .AsNoTracking()
                .AnyAsync(evento => evento.Id == eventoId);
            if (!eventoExiste)
            {
                return NotFound("El evento no fue encontrado.");
            }

            var directivos = await _context.UsuariosSistema
                .AsNoTracking()
                .Where(usuario => usuario.Rol == RolUsuario.Administrador || usuario.Rol == RolUsuario.Duenio)
                .Select(usuario => new { usuario.Id, usuario.Rol })
                .ToListAsync();

            var adminIds = directivos
                .Where(u => u.Rol == RolUsuario.Administrador)
                .Select(u => u.Id)
                .ToHashSet();

            var duenioIds = directivos
                .Where(u => u.Rol == RolUsuario.Duenio)
                .Select(u => u.Id)
                .ToHashSet();

            var consulta = _context.RegistrosAuditoria
                .AsNoTracking()
                .Where(registro => registro.EventoId == eventoId);

            var resumenPorActor = await consulta
                .GroupBy(registro => new { registro.Rol, registro.UsuarioSistemaId })
                .Select(grupo => new
                {
                    grupo.Key.Rol,
                    grupo.Key.UsuarioSistemaId,
                    CantidadAcciones = grupo.Count(),
                    MontoTotalOperacionesSoles = grupo.Sum(registro => registro.MontoRegistradoSoles),
                    UltimaActividad = grupo.Max(registro => (DateTimeOffset?)registro.FechaRegistro)
                })
                .ToListAsync();

            var resumen = resumenPorActor
                .GroupBy(item => item.Rol)
                .Select(grupo => new ResumenAuditoriaRolDto
                {
                    Rol = grupo.Key,
                    CantidadAcciones = grupo.Sum(item => item.CantidadAcciones),
                    CantidadPorAdministrador = grupo
                        .Where(item => adminIds.Contains(item.UsuarioSistemaId))
                        .Sum(item => item.CantidadAcciones),
                    CantidadPorDuenio = grupo
                        .Where(item => duenioIds.Contains(item.UsuarioSistemaId))
                        .Sum(item => item.CantidadAcciones),
                    MontoTotalOperacionesSoles = grupo.Sum(item => item.MontoTotalOperacionesSoles),
                    UltimaActividad = grupo.Max(item => item.UltimaActividad)
                })
                .OrderBy(resumenRol => JerarquiaRoles.ObtenerNivelJerarquico(resumenRol.Rol))
                .ToList();

            if (rol.HasValue)
            {
                consulta = consulta.Where(registro => registro.Rol == rol.Value);
            }

            const int tamanoPagina = 100;
            var cantidadTotalRegistros = await consulta.CountAsync();
            var cantidadPaginas = Math.Max(1, (int)Math.Ceiling(cantidadTotalRegistros / (double)tamanoPagina));
            var paginaEfectiva = Math.Min(pagina, cantidadPaginas);
            var registros = await consulta
                .OrderByDescending(registro => registro.FechaRegistro)
                .ThenByDescending(registro => registro.Id)
                .Skip((paginaEfectiva - 1) * tamanoPagina)
                .Take(tamanoPagina)
                .Select(registro => new RegistroAuditoriaDto
                {
                    Id = registro.Id,
                    UsuarioSistemaId = registro.UsuarioSistemaId,
                    NombreUsuario = registro.NombreUsuario,
                    NombreCompleto = registro.NombreCompleto,
                    Rol = registro.Rol,
                    HechoPorAdministrador = adminIds.Contains(registro.UsuarioSistemaId)
                        || registro.NombreCompleto.Contains("Hecho por el Admin"),
                    HechoPorDuenio = duenioIds.Contains(registro.UsuarioSistemaId)
                        || registro.NombreCompleto.Contains("Hecho por el Dueño")
                        || registro.NombreCompleto.Contains("Gobierno Dueño"),
                    EventoId = registro.EventoId,
                    Modulo = registro.Modulo,
                    Accion = registro.Accion,
                    MetodoHttp = registro.MetodoHttp,
                    Ruta = registro.Ruta,
                    RegistroId = registro.RegistroId,
                    MontoRegistradoSoles = registro.MontoRegistradoSoles,
                    CodigoRespuesta = registro.CodigoRespuesta,
                    FechaRegistro = registro.FechaRegistro
                })
                .ToListAsync();

            return Ok(new AuditoriaEventoDto
            {
                EventoId = eventoId,
                Pagina = paginaEfectiva,
                TamanoPagina = tamanoPagina,
                CantidadTotalRegistros = cantidadTotalRegistros,
                ResumenPorRol = resumen,
                Registros = registros
            });
        }
    }
}
