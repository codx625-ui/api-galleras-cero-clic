using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using SilogisApi.Atributos;
using SilogisApi.Data;
using SilogisApi.Filtros;
using SilogisApi.Models;
using SilogisApi.Services;

namespace SilogisApi.Controllers
{
    /// <summary>
    /// Controlador exclusivo del Dueño (Nivel 0) para operar el Modo Gobierno:
    /// congelamiento de puestos en vivo, blindaje de eventos y control de intervenciones.
    /// </summary>
    [ApiController]
    [Route("api/[controller]")]
    [RolesPermitidos(RolUsuario.Duenio)]
    public class GobiernoController : ControllerBase
    {
        public static string ObtenerClaveCachePuestosCongelados(int empresaId) =>
            $"gobierno-puestos-congelados:{empresaId}";

        private readonly ApplicationDbContext _contexto;
        private readonly IAutenticacionServicio _autenticacionServicio;
        private readonly IMemoryCache _memoria;
        private readonly AdministradorTransmisionesTorneo _transmisionesTorneo;

        public GobiernoController(
            ApplicationDbContext contexto,
            IAutenticacionServicio autenticacionServicio,
            IMemoryCache memoria,
            AdministradorTransmisionesTorneo transmisionesTorneo)
        {
            _contexto = contexto;
            _autenticacionServicio = autenticacionServicio;
            _memoria = memoria;
            _transmisionesTorneo = transmisionesTorneo;
        }

        [HttpGet("estado")]
        public async Task<ActionResult<EstadoGobiernoEmpresaDto>> ObtenerEstado(
            [FromQuery] int? eventoId = null)
        {
            var usuario = ObtenerUsuarioAutenticado();
            if (usuario is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión como Dueño para consultar el Modo Gobierno." });
            }

            var estado = await ConstruirEstadoAsync(usuario.EmpresaId, eventoId);
            if (estado is null)
            {
                return NotFound(new { mensaje = "Empresa no encontrada." });
            }

            return Ok(estado);
        }

        [HttpPut("puestos/congelar")]
        public async Task<ActionResult<EstadoGobiernoEmpresaDto>> CongelarPuesto(
            [FromBody] PeticionCongelarPuestoDto peticion,
            [FromQuery] int? eventoId = null)
        {
            var usuario = ObtenerUsuarioAutenticado();
            if (usuario is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión como Dueño para operar el Modo Gobierno." });
            }

            if (!JerarquiaRoles.EsRolSubordinadoValido(peticion.Rol))
            {
                return BadRequest(new { mensaje = "Solo se pueden congelar o reanudar los 7 puestos subordinados." });
            }

            var motivo = peticion.Motivo?.Trim() ?? string.Empty;
            if (motivo.Length < 5 || motivo.Length > 300)
            {
                return BadRequest(new { mensaje = "Indique un motivo de gobierno entre 5 y 300 caracteres." });
            }

            var empresa = await _contexto.EmpresasColiseo
                .FirstOrDefaultAsync(e => e.Id == usuario.EmpresaId);

            if (empresa is null)
            {
                return NotFound(new { mensaje = "Empresa no encontrada." });
            }

            var puestosActuales = ParsearPuestosCongelados(empresa.PuestosCongeladosJson);
            if (peticion.Congelado)
            {
                puestosActuales.Add(peticion.Rol);
            }
            else
            {
                puestosActuales.Remove(peticion.Rol);
            }

            var listaOrdenada = puestosActuales
                .OrderBy(JerarquiaRoles.ObtenerNivelJerarquico)
                .ToList();

            empresa.PuestosCongeladosJson = listaOrdenada.Count == 0
                ? null
                : JsonSerializer.Serialize(listaOrdenada.Select(r => r.ToString()));

            await _contexto.SaveChangesAsync();
            _memoria.Remove(ObtenerClaveCachePuestosCongelados(usuario.EmpresaId));

            var estado = await ConstruirEstadoAsync(usuario.EmpresaId, eventoId);
            return Ok(estado);
        }

        [HttpPut("eventos/{eventoId:int}/blindar")]
        public async Task<ActionResult<EstadoGobiernoEmpresaDto>> BlindarEvento(
            int eventoId,
            [FromBody] PeticionBlindarEventoDto peticion)
        {
            var usuario = ObtenerUsuarioAutenticado();
            if (usuario is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión como Dueño para blindar el evento." });
            }

            var motivo = peticion.Motivo?.Trim() ?? string.Empty;
            if (motivo.Length < 5 || motivo.Length > 300)
            {
                return BadRequest(new { mensaje = "Indique un motivo de gobierno entre 5 y 300 caracteres." });
            }

            var evento = await _contexto.EventosGallera
                .FirstOrDefaultAsync(e => e.Id == eventoId && e.EmpresaId == usuario.EmpresaId);

            if (evento is null)
            {
                return NotFound(new { mensaje = "Evento no encontrado." });
            }

            evento.BlindadoPorDuenio = peticion.Blindado;
            await _contexto.SaveChangesAsync();
            _transmisionesTorneo.Publicar(eventoId, "EventoActualizado");

            var estado = await ConstruirEstadoAsync(usuario.EmpresaId, eventoId);
            return Ok(estado);
        }

        public static HashSet<RolUsuario> ParsearPuestosCongelados(string? json)
        {
            var resultado = new HashSet<RolUsuario>();
            if (string.IsNullOrWhiteSpace(json))
            {
                return resultado;
            }

            try
            {
                var nombres = JsonSerializer.Deserialize<List<string>>(json);
                if (nombres is null)
                {
                    return resultado;
                }

                foreach (var nombre in nombres)
                {
                    if (Enum.TryParse<RolUsuario>(nombre, ignoreCase: true, out var rol)
                        && JerarquiaRoles.EsRolSubordinadoValido(rol))
                    {
                        resultado.Add(rol);
                    }
                }
            }
            catch (JsonException)
            {
                // Ignorar contenido malformado y retornar vacío de forma segura
            }

            return resultado;
        }

        private async Task<EstadoGobiernoEmpresaDto?> ConstruirEstadoAsync(int empresaId, int? eventoId)
        {
            var empresa = await _contexto.EmpresasColiseo
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == empresaId);

            if (empresa is null)
            {
                return null;
            }

            EventoGallera? evento = null;
            if (eventoId.HasValue && eventoId.Value > 0)
            {
                evento = await _contexto.EventosGallera
                    .AsNoTracking()
                    .FirstOrDefaultAsync(e => e.Id == eventoId.Value && e.EmpresaId == empresaId);
            }
            else
            {
                evento = await _contexto.EventosGallera
                    .AsNoTracking()
                    .Where(e => e.EmpresaId == empresaId)
                    .OrderByDescending(e => e.Fecha)
                    .FirstOrDefaultAsync();
            }

            var usuarios = await _autenticacionServicio.ObtenerUsuariosAsync(empresaId);
            var subordinados = usuarios.Where(u => u.Rol != RolUsuario.Duenio).ToList();

            var intervenciones = await _contexto.RegistrosAuditoria
                .AsNoTracking()
                .Where(r =>
                    r.EmpresaId == empresaId
                    && (r.Modulo == "Gobierno" || r.NombreCompleto.Contains("Gobierno Dueño")))
                .OrderByDescending(r => r.FechaRegistro)
                .ThenByDescending(r => r.Id)
                .Take(15)
                .Select(r => new RegistroAuditoriaDto
                {
                    Id = r.Id,
                    UsuarioSistemaId = r.UsuarioSistemaId,
                    NombreUsuario = r.NombreUsuario,
                    NombreCompleto = r.NombreCompleto,
                    Rol = r.Rol,
                    HechoPorAdministrador = false,
                    HechoPorDuenio = true,
                    EventoId = r.EventoId,
                    Modulo = r.Modulo,
                    Accion = r.Accion,
                    MetodoHttp = r.MetodoHttp,
                    Ruta = r.Ruta,
                    RegistroId = r.RegistroId,
                    MontoRegistradoSoles = r.MontoRegistradoSoles,
                    CodigoRespuesta = r.CodigoRespuesta,
                    FechaRegistro = r.FechaRegistro
                })
                .ToListAsync();

            var puestosCongelados = ParsearPuestosCongelados(empresa.PuestosCongeladosJson)
                .OrderBy(JerarquiaRoles.ObtenerNivelJerarquico)
                .ToList();

            return new EstadoGobiernoEmpresaDto
            {
                PuestosCongelados = puestosCongelados,
                EventoId = evento?.Id,
                NombreEvento = evento?.Nombre,
                EstadoEvento = evento?.Estado,
                EventoBlindadoPorDuenio = evento?.BlindadoPorDuenio ?? false,
                PersonalSubordinado = subordinados,
                IntervencionesRecientes = intervenciones
            };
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
