using Microsoft.AspNetCore.Authorization;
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
    public class GalponesController : ControllerBase
    {
        private readonly ApplicationDbContext _context;
        private readonly IAutenticacionServicio _autenticacionServicio;
        private readonly AdministradorTransmisionesTorneo _transmisionesTorneo;
        private readonly AdministradorTransmisionesApuestas _transmisionesApuestas;

        public GalponesController(
            ApplicationDbContext context,
            IAutenticacionServicio autenticacionServicio,
            AdministradorTransmisionesTorneo transmisionesTorneo,
            AdministradorTransmisionesApuestas transmisionesApuestas)
        {
            _context = context;
            _autenticacionServicio = autenticacionServicio;
            _transmisionesTorneo = transmisionesTorneo;
            _transmisionesApuestas = transmisionesApuestas;
        }

        [AllowAnonymous]
        [HttpGet("{id:int}/foto")]
        public async Task<IActionResult> ObtenerFoto(int id, [FromQuery] string? v = null)
        {
            var registro = await _context.Galpones
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(t => t.Id == id)
                .Select(t => new { t.EmpresaId, t.FotoUrl })
                .FirstOrDefaultAsync();

            var decodificada = UtilidadesFotos.DecodificarDataUrl(registro?.FotoUrl);
            if (registro is null || decodificada is null)
            {
                return NotFound();
            }

            var huellaReal = UtilidadesFotos.CalcularHuellaCorta(registro.FotoUrl!);
            var usuarioFoto = await ValidarUsuarioAsync();
            var autorizadoPorToken = usuarioFoto is not null && usuarioFoto.EmpresaId == registro.EmpresaId;

            if (!autorizadoPorToken && !string.Equals(v?.Trim(), huellaReal, StringComparison.Ordinal))
            {
                return NotFound();
            }

            var etag = $"\"galpon-{id}-{huellaReal}\"";
            if (Request.Headers.IfNoneMatch.Contains(etag))
            {
                return StatusCode(StatusCodes.Status304NotModified);
            }

            Response.Headers.ETag = etag;
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            Response.Headers["Content-Security-Policy"] = "default-src 'none'; sandbox";
            Response.Headers.CacheControl = string.IsNullOrWhiteSpace(v)
                ? "public, max-age=300"
                : "public, max-age=86400, immutable";

            return File(decodificada.Value.Datos, decodificada.Value.TipoContenido);
        }

        [HttpGet]
        public async Task<ActionResult<IEnumerable<Galpon>>> ObtenerTodas([FromQuery] int? eventoId)
        {
            var usuario = await ValidarUsuarioAsync();
            if (usuario is null)
            {
                return Unauthorized("Inicie sesión para consultar las galpones.");
            }

            var consulta = _context.Galpones.AsNoTracking().Include(t => t.Gallos).AsQueryable();

            if (eventoId.HasValue)
            {
                consulta = consulta.Where(t => t.EventoId == eventoId.Value);
            }

            return Ok(await consulta.OrderBy(t => t.NombreGalpon).ToListAsync());
        }

        [HttpGet("{id:int}")]
        public async Task<ActionResult<Galpon>> ObtenerPorId(int id)
        {
            var usuario = await ValidarUsuarioAsync();
            if (usuario is null)
            {
                return Unauthorized("Inicie sesión para consultar la galpon.");
            }

            var galpon = await _context.Galpones
                .AsNoTracking()
                .Include(t => t.Gallos)
                .FirstOrDefaultAsync(t => t.Id == id);

            return galpon is null ? NotFound("Galpon no encontrada.") : Ok(galpon);
        }

        [RolesPermitidos(RolUsuario.Administrador, RolUsuario.MesaInscripcionBalanza)]
        [HttpPost]
        public async Task<ActionResult<Galpon>> RegistrarExpress(PeticionRegistrarGalponDto peticion)
        {
            var usuario = await ValidarUsuarioAsync();
            if (usuario is null)
            {
                return Unauthorized("Inicie sesión para registrar una galpon.");
            }

            if (!PuedeGestionarInscripciones(usuario))
            {
                return StatusCode(StatusCodes.Status403Forbidden);
            }

            var documento = peticion.DocumentoIdentidad?.Trim();
            var telefono = peticion.Telefono?.Trim();
            var errorDuenio = ReglasInscripcion.ValidarDatosCompletosDuenio(
                peticion.NombreGalpon,
                peticion.NombreDuenio,
                documento,
                telefono,
                peticion.Ciudad);
            if (errorDuenio is not null)
            {
                return BadRequest(errorDuenio);
            }

            var errorGallos = ReglasInscripcion.ValidarListaGallosIniciales(peticion.GallosIniciales);
            if (errorGallos is not null)
            {
                return BadRequest(errorGallos);
            }

            var evento = await _context.EventosGallera.FirstOrDefaultAsync(e => e.Id == peticion.EventoId);
            if (evento is null)
            {
                return NotFound("El evento especificado no existe.");
            }

            if (evento.Estado == EstadoEvento.InscripcionCerrada || evento.Estado == EstadoEvento.Finalizado)
            {
                return BadRequest("Las inscripciones para este evento ya se encuentran cerradas.");
            }

            var cantidadGallosPersona = await _context.GallosCombate
                .CountAsync(g => g.EventoId == peticion.EventoId
                    && g.Galpon != null
                    && g.Galpon.DocumentoIdentidad == documento);

            var errorCupo = ReglasInscripcion.ValidarCupoGallosPersona(
                cantidadActualGalpon: 0,
                cantidadActualPersonaEvento: cantidadGallosPersona,
                cantidadNueva: peticion.GallosIniciales.Count,
                documentoIdentidad: documento);
            if (errorCupo is not null)
            {
                return BadRequest(errorCupo);
            }

            var anillosSolicitados = peticion.GallosIniciales
                .Select(g => g.NumeroAnillo.Trim().ToUpperInvariant())
                .ToList();

            var anilloExistente = await _context.GallosCombate
                .AsNoTracking()
                .Where(g => g.EventoId == peticion.EventoId && anillosSolicitados.Contains(g.NumeroAnillo.ToUpper()))
                .Select(g => g.NumeroAnillo)
                .FirstOrDefaultAsync();

            if (anilloExistente is not null)
            {
                return BadRequest($"El número de anillo '{anilloExistente}' ya fue registrado en este evento.");
            }

            var errorFoto = UtilidadesFotos.ValidarFotoUrlEntrada(peticion.FotoUrl);
            if (errorFoto is not null)
            {
                return BadRequest(errorFoto);
            }

            var nuevaGalpon = new Galpon
            {
                EventoId = peticion.EventoId,
                NombreGalpon = peticion.NombreGalpon.Trim(),
                NombreDuenio = peticion.NombreDuenio.Trim(),
                DocumentoIdentidad = documento,
                Telefono = telefono,
                Ciudad = peticion.Ciudad.Trim(),
                Pais = string.IsNullOrWhiteSpace(peticion.Pais) ? "Perú" : peticion.Pais.Trim(),
                FotoUrl = string.IsNullOrWhiteSpace(peticion.FotoUrl) ? null : peticion.FotoUrl.Trim(),
                Suspendida = false,
                FechaRegistro = DateTimeOffset.UtcNow
            };

            await using var transaccion = await _context.Database.BeginTransactionAsync();
            try
            {
                _context.Galpones.Add(nuevaGalpon);
                await _context.SaveChangesAsync();

                var nuevosGallos = peticion.GallosIniciales.Select(item => new GalloCombate
                {
                    EventoId = peticion.EventoId,
                    GalponId = nuevaGalpon.Id,
                    NumeroAnillo = item.NumeroAnillo.Trim().ToUpperInvariant(),
                    PesoGramos = item.PesoGramos,
                    ColorPluma = string.IsNullOrWhiteSpace(item.ColorPluma) ? "Giro" : item.ColorPluma.Trim(),
                    TipoArma = string.IsNullOrWhiteSpace(item.TipoArma) ? "Carey" : item.TipoArma.Trim(),
                    EstadoSanitario = item.EstadoSanitario,
                    MotivoObservacion = item.MotivoObservacion?.Trim(),
                    CasillaJaula = string.Empty,
                    FechaPesaje = DateTimeOffset.UtcNow
                }).ToList();

                _context.GallosCombate.AddRange(nuevosGallos);
                await _context.SaveChangesAsync();

                foreach (var gallo in nuevosGallos)
                {
                    gallo.CasillaJaula = gallo.Id.ToString("D4");
                }

                await _context.SaveChangesAsync();
                await transaccion.CommitAsync();
            }
            catch
            {
                await transaccion.RollbackAsync();
                throw;
            }

            _transmisionesTorneo.Publicar(nuevaGalpon.EventoId, "GalponActualizada", nuevaGalpon.Id);
            _transmisionesTorneo.Publicar(nuevaGalpon.EventoId, "GalloActualizado");
            _transmisionesApuestas.Publicar(nuevaGalpon.EventoId, "PadronActualizado");

            return CreatedAtAction(nameof(ObtenerPorId), new { id = nuevaGalpon.Id }, nuevaGalpon);
        }

        [RolesPermitidos(RolUsuario.Administrador, RolUsuario.MesaInscripcionBalanza)]
        [HttpPut("{id:int}/suspension")]
        public async Task<ActionResult<Galpon>> CambiarSuspension(int id, PeticionCambiarSuspensionGalponDto peticion)
        {
            var usuario = await ValidarUsuarioAsync();
            if (usuario is null)
            {
                return Unauthorized("Inicie sesión para gestionar la suspensión de una galpon.");
            }

            if (!PuedeGestionarInscripciones(usuario))
            {
                return StatusCode(StatusCodes.Status403Forbidden);
            }

            var galpon = await _context.Galpones.FirstOrDefaultAsync(t => t.Id == id);
            if (galpon is null)
            {
                return NotFound("Galpon no encontrada.");
            }

            var eventoSuspension = await _context.EventosGallera
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == galpon.EventoId);
            if (eventoSuspension?.Estado == EstadoEvento.Finalizado)
            {
                return BadRequest("No se puede suspender ni reactivar galpones en un evento finalizado.");
            }

            if (peticion.Suspendida)
            {
                var tienePeleaEnCurso = await _context.PeleasCombate
                    .AnyAsync(p =>
                        (p.Estado == EstadoPelea.EnRuedo || p.Estado == EstadoPelea.Pausada) &&
                        ((p.GalloRojo != null && p.GalloRojo.GalponId == id) ||
                         (p.GalloAzul != null && p.GalloAzul.GalponId == id)));

                if (tienePeleaEnCurso)
                {
                    return BadRequest("No se puede suspender la galpon mientras uno de sus gallos está combatiendo en el ruedo.");
                }

                galpon.Suspendida = true;
                galpon.MotivoSuspension = string.IsNullOrWhiteSpace(peticion.Motivo)
                    ? "Suspendida temporalmente por inscripción y balanza."
                    : peticion.Motivo.Trim();
                galpon.FechaSuspension = DateTimeOffset.UtcNow;
            }
            else
            {
                galpon.Suspendida = false;
                galpon.MotivoSuspension = null;
                galpon.FechaSuspension = null;
            }

            await _context.SaveChangesAsync();
            _transmisionesTorneo.Publicar(galpon.EventoId, "GalponActualizada", galpon.Id);
            _transmisionesTorneo.Publicar(galpon.EventoId, "GalloActualizado");
            _transmisionesApuestas.Publicar(galpon.EventoId, "PadronActualizado");
            return Ok(galpon);
        }

        [RolesPermitidos(RolUsuario.Administrador, RolUsuario.MesaInscripcionBalanza)]
        [HttpPut("{id:int}")]
        public async Task<IActionResult> Actualizar(int id, Galpon galpon)
        {
            var usuario = await ValidarUsuarioAsync();
            if (usuario is null)
            {
                return Unauthorized("Inicie sesión para actualizar una galpon.");
            }

            if (!PuedeGestionarInscripciones(usuario))
            {
                return StatusCode(StatusCodes.Status403Forbidden);
            }

            if (id != galpon.Id)
            {
                return BadRequest("El identificador no coincide.");
            }

            var existente = await _context.Galpones.FirstOrDefaultAsync(t => t.Id == id);
            if (existente is null)
            {
                return NotFound("Galpon no encontrada.");
            }

            var eventoActualizar = await _context.EventosGallera
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == existente.EventoId);
            if (eventoActualizar?.Estado == EstadoEvento.Finalizado)
            {
                return BadRequest("No se pueden modificar galpones en un evento finalizado.");
            }

            var documento = galpon.DocumentoIdentidad?.Trim();
            var telefono = galpon.Telefono?.Trim();
            var errorContacto = ReglasInscripcion.ValidarContactoOpcionalPeruano(documento, telefono);
            if (errorContacto is not null)
            {
                return BadRequest(errorContacto);
            }

            if (!string.IsNullOrWhiteSpace(galpon.FotoUrl))
            {
                var errorFotoActualizar = UtilidadesFotos.ValidarFotoUrlEntrada(galpon.FotoUrl);
                if (errorFotoActualizar is not null)
                {
                    return BadRequest(errorFotoActualizar);
                }
            }

            existente.NombreGalpon = galpon.NombreGalpon;
            existente.NombreDuenio = galpon.NombreDuenio;
            existente.DocumentoIdentidad = documento;
            existente.Telefono = telefono;
            existente.Ciudad = galpon.Ciudad;
            existente.Pais = string.IsNullOrWhiteSpace(galpon.Pais) ? "Perú" : galpon.Pais.Trim();
            if (!string.IsNullOrWhiteSpace(galpon.FotoUrl))
            {
                existente.FotoUrl = galpon.FotoUrl.Trim();
            }

            await _context.SaveChangesAsync();
            _transmisionesTorneo.Publicar(existente.EventoId, "GalponActualizada", existente.Id);
            return NoContent();
        }

        [RolesPermitidos(RolUsuario.Duenio)]
        [HttpDelete("{id:int}")]
        public async Task<IActionResult> Eliminar(int id)
        {
            var usuario = await ValidarUsuarioAsync();
            if (usuario is null)
            {
                return Unauthorized("Inicie sesión para eliminar una galpon.");
            }

            if (!ReglasInscripcion.PuedeEliminarInscripcion(usuario.Rol))
            {
                return StatusCode(
                    StatusCodes.Status403Forbidden,
                    new { mensaje = "Solo el Dueño del coliseo tiene permiso para eliminar galpones registradas." });
            }

            var galpon = await _context.Galpones.FirstOrDefaultAsync(t => t.Id == id);
            if (galpon is null)
            {
                return NotFound("Galpon no encontrada.");
            }

            var eventoEliminar = await _context.EventosGallera
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == galpon.EventoId);
            if (eventoEliminar?.Estado == EstadoEvento.Finalizado)
            {
                return BadRequest("No se pueden eliminar galpones de un evento finalizado.");
            }

            var tieneReingresos = await _context.ReingresosGallo
                .AnyAsync(r => r.GalponId == id);
            if (tieneReingresos)
            {
                return BadRequest("No se puede eliminar el galpón porque cuenta con reingresos sanitarios registrados.");
            }

            var gallosDeGalpon = await _context.GallosCombate
                .Where(g => g.GalponId == id)
                .ToListAsync();

            if (gallosDeGalpon.Count > 0)
            {
                var idsGallos = gallosDeGalpon.Select(g => g.Id).ToList();
                var tienePeleas = await _context.PeleasCombate
                    .AnyAsync(p => idsGallos.Contains(p.GalloRojoId) || idsGallos.Contains(p.GalloAzulId));

                if (tienePeleas)
                {
                    return BadRequest("No se puede eliminar la galpon porque uno o más de sus gallos ya participan en peleas registradas.");
                }
            }

            var eventoId = galpon.EventoId;
            await using var transaccion = await _context.Database.BeginTransactionAsync();
            try
            {
                if (gallosDeGalpon.Count > 0)
                {
                    _context.GallosCombate.RemoveRange(gallosDeGalpon);
                    await _context.SaveChangesAsync();
                }

                _context.Galpones.Remove(galpon);
                await _context.SaveChangesAsync();
                await transaccion.CommitAsync();
            }
            catch
            {
                await transaccion.RollbackAsync();
                throw;
            }

            _transmisionesTorneo.Publicar(eventoId, "GalponActualizada");
            _transmisionesTorneo.Publicar(eventoId, "GalloActualizado");
            return NoContent();
        }

        private async Task<UsuarioSistema?> ValidarUsuarioAsync()
        {
            if (HttpContext.Items.TryGetValue(AutorizacionApiFiltro.ClaveUsuarioAutenticado, out var autenticado)
                && autenticado is UsuarioSistema usuarioFiltro)
            {
                return usuarioFiltro;
            }

            var encabezado = Request.Headers.Authorization.ToString();
            if (!encabezado.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var token = encabezado["Bearer ".Length..].Trim();
            return string.IsNullOrWhiteSpace(token)
                ? null
                : await _autenticacionServicio.ValidarTokenAsync(token);
        }

        private static bool PuedeGestionarInscripciones(UsuarioSistema usuario)
        {
            return JerarquiaRoles.EsRolDirectivo(usuario.Rol)
                || usuario.Rol == RolUsuario.MesaInscripcionBalanza;
        }
    }
}
