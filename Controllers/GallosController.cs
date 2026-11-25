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
    public class GallosController : ControllerBase
    {
        private readonly ApplicationDbContext _context;
        private readonly IAutenticacionServicio _autenticacionServicio;
        private readonly AdministradorTransmisionesTorneo _transmisionesTorneo;
        private readonly AdministradorTransmisionesApuestas _transmisionesApuestas;

        public GallosController(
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

        [HttpGet]
        public async Task<ActionResult<IEnumerable<GalloCombate>>> ObtenerTodos(
            [FromQuery] int? eventoId,
            [FromQuery] int? galponId,
            [FromQuery] bool incluirFotos = true)
        {
            var usuario = await ValidarUsuarioAsync();
            if (usuario is null)
            {
                return Unauthorized("Inicie sesión para consultar los gallos.");
            }

            var consulta = _context.GallosCombate
                .AsNoTracking()
                .AsQueryable();

            if (eventoId.HasValue)
            {
                consulta = consulta.Where(g => g.EventoId == eventoId.Value);
            }

            if (galponId.HasValue)
            {
                consulta = consulta.Where(g => g.GalponId == galponId.Value);
            }

            List<GalloCombate> gallos;
            if (!incluirFotos)
            {
                gallos = await consulta
                    .Select(g => new GalloCombate
                    {
                        Id = g.Id,
                        EmpresaId = g.EmpresaId,
                        EventoId = g.EventoId,
                        GalponId = g.GalponId,
                        NumeroAnillo = g.NumeroAnillo,
                        PesoGramos = g.PesoGramos,
                        ColorPluma = g.ColorPluma,
                        TipoArma = g.TipoArma,
                        EstadoSanitario = g.EstadoSanitario,
                        MotivoObservacion = g.MotivoObservacion,
                        CasillaJaula = g.CasillaJaula,
                        ParticipacionesPermitidas = g.ParticipacionesPermitidas,
                        FechaPesaje = g.FechaPesaje,
                        Galpon = g.Galpon == null ? null : new Galpon
                        {
                            Id = g.Galpon.Id,
                            EmpresaId = g.Galpon.EmpresaId,
                            EventoId = g.Galpon.EventoId,
                            NombreGalpon = g.Galpon.NombreGalpon,
                            NombreDuenio = g.Galpon.NombreDuenio,
                            DocumentoIdentidad = g.Galpon.DocumentoIdentidad,
                            Telefono = g.Galpon.Telefono,
                            Ciudad = g.Galpon.Ciudad,
                            Pais = g.Galpon.Pais,
                            FotoUrl = null,
                            Suspendida = g.Galpon.Suspendida,
                            MotivoSuspension = g.Galpon.MotivoSuspension,
                            FechaSuspension = g.Galpon.FechaSuspension,
                            FechaRegistro = g.Galpon.FechaRegistro
                        }
                    })
                    .ToListAsync();
            }
            else
            {
                gallos = await consulta
                    .Include(g => g.Galpon)
                    .ToListAsync();
            }

            return Ok(gallos.OrderBy(g => g.PesoGramos));
        }

        [HttpGet("{id:int}")]
        public async Task<ActionResult<GalloCombate>> ObtenerPorId(int id)
        {
            var usuario = await ValidarUsuarioAsync();
            if (usuario is null)
            {
                return Unauthorized("Inicie sesión para consultar el gallo.");
            }

            var gallo = await _context.GallosCombate
                .AsNoTracking()
                .Include(g => g.Galpon)
                .FirstOrDefaultAsync(g => g.Id == id);

            return gallo is null ? NotFound("Gallo no encontrado.") : Ok(gallo);
        }

        [HttpGet("elegibilidad")]
        public async Task<ActionResult<IEnumerable<ResultadoElegibilidadGallo>>> ObtenerElegibilidadEvento(
            [FromQuery] int eventoId)
        {
            var usuario = await ValidarUsuarioAsync();
            if (usuario is null)
            {
                return Unauthorized("Inicie sesión para consultar la elegibilidad de gallos.");
            }

            var gallos = await _context.GallosCombate
                .AsNoTracking()
                .Include(g => g.Galpon)
                .Where(g => g.EventoId == eventoId)
                .OrderBy(g => g.Galpon != null ? g.Galpon.NombreGalpon : string.Empty)
                .ThenBy(g => g.NumeroAnillo)
                .ToListAsync();

            var peleas = await _context.PeleasCombate
                .AsNoTracking()
                .Where(p => p.EventoId == eventoId)
                .ToListAsync();

            var resultado = gallos
                .Select(g => ReglasElegibilidadGallo.EvaluarGallo(g, peleas))
                .ToList();

            return Ok(resultado);
        }

        [RolesPermitidos(RolUsuario.Administrador, RolUsuario.MesaInscripcionBalanza)]
        [HttpPost("{id:int}/reingresar")]
        public async Task<ActionResult<ReingresoGalloDto>> ReingresarGalloParaNuevaParticipacion(
            int id,
            [FromBody] PeticionReingresoGalloDto peticion)
        {
            var usuario = await ValidarUsuarioAsync();
            if (usuario is null)
            {
                return Unauthorized("Inicie sesión para re-habilitar un gallo.");
            }

            if (!PuedeGestionarInscripciones(usuario))
            {
                return StatusCode(StatusCodes.Status403Forbidden);
            }

            if (string.IsNullOrWhiteSpace(peticion.Motivo))
            {
                return BadRequest("Indique el motivo de la re-habilitación sanitaria del gallo.");
            }

            await using var transaccion = await _context.Database.BeginTransactionAsync();
            try
            {
                var gallo = await _context.GallosCombate
                    .Include(g => g.Galpon)
                    .FirstOrDefaultAsync(g => g.Id == id);

                if (gallo is null)
                {
                    await transaccion.RollbackAsync();
                    return NotFound("Gallo no encontrado.");
                }

                var evento = await _context.EventosGallera
                    .AsNoTracking()
                    .FirstOrDefaultAsync(e => e.Id == gallo.EventoId);

                if (evento is null || evento.Estado == EstadoEvento.Finalizado)
                {
                    await transaccion.RollbackAsync();
                    return BadRequest("No se puede re-habilitar gallos en un evento finalizado.");
                }

                var peleasEvento = await _context.PeleasCombate
                    .AsNoTracking()
                    .Where(p => p.EventoId == gallo.EventoId)
                    .ToListAsync();

                var eval = ReglasElegibilidadGallo.EvaluarGallo(gallo, peleasEvento);
                if (!eval.PuedeReingresar)
                {
                    await transaccion.RollbackAsync();
                    return Conflict(new
                    {
                        mensaje = eval.Estado == EstadoElegibilidadGallo.EnPelea
                            ? "No se puede re-habilitar un gallo mientras está peleando en el ruedo."
                            : eval.Estado == EstadoElegibilidadGallo.Disponible || eval.Estado == EstadoElegibilidadGallo.HabilitadoReingreso
                                ? "Este gallo ya se encuentra habilitado para participar."
                                : eval.Motivo
                    });
                }

                var pesoVerificado = peticion.PesoVerificadoGramos.HasValue && peticion.PesoVerificadoGramos.Value > 0m
                    ? decimal.Round(peticion.PesoVerificadoGramos.Value, 2)
                    : gallo.PesoGramos;

                if (pesoVerificado < 100m || pesoVerificado > 10000m)
                {
                    await transaccion.RollbackAsync();
                    return BadRequest("El peso verificado debe estar entre 100 y 10,000 gramos.");
                }

                var nuevaParticipacion = eval.CantidadParticipacionesCompletadas + 1;
                gallo.ParticipacionesPermitidas = Math.Max(gallo.ParticipacionesPermitidas, nuevaParticipacion);
                gallo.PesoGramos = pesoVerificado;
                gallo.EstadoSanitario = EstadoSanitarioGallo.Aprobado;

                var ahora = DateTimeOffset.UtcNow;
                var reingreso = new ReingresoGallo
                {
                    EventoId = gallo.EventoId,
                    GalloId = gallo.Id,
                    GalponId = gallo.GalponId,
                    NumeroParticipacionAutorizada = nuevaParticipacion,
                    PesoVerificadoGramos = pesoVerificado,
                    EstadoSanitarioVerificado = EstadoSanitarioGallo.Aprobado,
                    Motivo = peticion.Motivo.Trim(),
                    UsuarioAutorizadorId = usuario.Id,
                    NombreUsuarioAutorizador = usuario.NombreCompleto,
                    FechaAutorizacionUtc = ahora
                };

                _context.ReingresosGallo.Add(reingreso);
                await _context.SaveChangesAsync();
                await transaccion.CommitAsync();

                _transmisionesTorneo.Publicar(gallo.EventoId, "GalloReingresado", gallo.Id);
                _transmisionesApuestas.Publicar(gallo.EventoId, "GalloReingresado");

                return Ok(new ReingresoGalloDto
                {
                    Id = reingreso.Id,
                    EventoId = reingreso.EventoId,
                    GalloId = reingreso.GalloId,
                    GalponId = reingreso.GalponId,
                    NumeroAnillo = gallo.NumeroAnillo,
                    NombreGalpon = gallo.Galpon?.NombreGalpon ?? "Sin galpón",
                    NumeroParticipacionAutorizada = reingreso.NumeroParticipacionAutorizada,
                    PesoVerificadoGramos = reingreso.PesoVerificadoGramos,
                    Motivo = reingreso.Motivo,
                    NombreUsuarioAutorizador = reingreso.NombreUsuarioAutorizador,
                    FechaAutorizacionUtc = reingreso.FechaAutorizacionUtc
                });
            }
            catch (DbUpdateException)
            {
                await transaccion.RollbackAsync();
                _context.ChangeTracker.Clear();
                return Conflict(new
                {
                    mensaje = "Ya se registró una re-habilitación concurrente para este gallo. Actualice la vista."
                });
            }
            catch
            {
                await transaccion.RollbackAsync();
                throw;
            }
        }

        [RolesPermitidos(RolUsuario.Administrador, RolUsuario.MesaInscripcionBalanza)]
        [HttpPost]
        public async Task<ActionResult<GalloCombate>> RegistrarPesaje(PeticionRegistrarGalloDto peticion)
        {
            var usuario = await ValidarUsuarioAsync();
            if (usuario is null)
            {
                return Unauthorized("Inicie sesión para registrar un gallo.");
            }

            if (!PuedeGestionarInscripciones(usuario))
            {
                return StatusCode(StatusCodes.Status403Forbidden);
            }

            if (string.IsNullOrWhiteSpace(peticion.NumeroAnillo))
            {
                return BadRequest("El número de anillo es obligatorio.");
            }

            if (peticion.PesoGramos <= 0 || peticion.PesoGramos > 10000m)
            {
                return BadRequest("El peso debe ser mayor a 0 y no superar 10,000 gramos.");
            }

            var evento = await _context.EventosGallera.FirstOrDefaultAsync(e => e.Id == peticion.EventoId);
            if (evento is null)
            {
                return NotFound("El evento especificado no existe.");
            }

            if (evento.Estado == EstadoEvento.InscripcionCerrada || evento.Estado == EstadoEvento.Finalizado)
            {
                return BadRequest("No se pueden registrar nuevos gallos; las inscripciones o el evento están cerrados.");
            }

            var galpon = await _context.Galpones.FirstOrDefaultAsync(t => t.Id == peticion.GalponId);
            if (galpon is null || galpon.EventoId != peticion.EventoId)
            {
                return BadRequest("La galpon especificada no pertenece a este evento.");
            }

            if (galpon.Suspendida)
            {
                return BadRequest("No se pueden agregar gallos porque esta galpon se encuentra suspendida.");
            }

            var cantidadActualGalpon = await _context.GallosCombate
                .CountAsync(g => g.EventoId == peticion.EventoId && g.GalponId == galpon.Id);

            var documentoDuenio = galpon.DocumentoIdentidad?.Trim();
            var cantidadActualPersona = !string.IsNullOrWhiteSpace(documentoDuenio)
                ? await _context.GallosCombate.CountAsync(g =>
                    g.EventoId == peticion.EventoId &&
                    g.Galpon != null &&
                    g.Galpon.DocumentoIdentidad == documentoDuenio)
                : cantidadActualGalpon;

            var errorCupo = ReglasInscripcion.ValidarCupoGallosPersona(
                cantidadActualGalpon,
                cantidadActualPersona,
                cantidadNueva: 1,
                documentoIdentidad: documentoDuenio);
            if (errorCupo is not null)
            {
                return BadRequest(errorCupo);
            }

            var anilloNormalizado = peticion.NumeroAnillo.Trim().ToUpperInvariant();

            // Validar que el anillo no esté duplicado en este evento
            var anilloDuplicado = await _context.GallosCombate
                .AnyAsync(g => g.EventoId == peticion.EventoId && g.NumeroAnillo.ToUpper() == anilloNormalizado);

            if (anilloDuplicado)
            {
                return BadRequest($"El número de anillo '{anilloNormalizado}' ya fue registrado en este evento.");
            }

            var nuevoGallo = new GalloCombate
            {
                EventoId = peticion.EventoId,
                GalponId = peticion.GalponId,
                NumeroAnillo = anilloNormalizado,
                PesoGramos = peticion.PesoGramos,
                ColorPluma = string.IsNullOrWhiteSpace(peticion.ColorPluma) ? "Giro" : peticion.ColorPluma.Trim(),
                TipoArma = string.IsNullOrWhiteSpace(peticion.TipoArma) ? "Carey" : peticion.TipoArma.Trim(),
                EstadoSanitario = peticion.EstadoSanitario,
                MotivoObservacion = peticion.MotivoObservacion?.Trim(),
                CasillaJaula = string.Empty,
                FechaPesaje = DateTimeOffset.UtcNow
            };

            await using var transaccion = await _context.Database.BeginTransactionAsync();
            _context.GallosCombate.Add(nuevoGallo);
            await _context.SaveChangesAsync();
            nuevoGallo.CasillaJaula = nuevoGallo.Id.ToString("D4");
            await _context.SaveChangesAsync();
            await transaccion.CommitAsync();
            _transmisionesTorneo.Publicar(nuevoGallo.EventoId, "GalloActualizado", nuevoGallo.Id);

            return CreatedAtAction(nameof(ObtenerPorId), new { id = nuevoGallo.Id }, nuevoGallo);
        }

        [RolesPermitidos(RolUsuario.Administrador, RolUsuario.MesaInscripcionBalanza)]
        [HttpPut("{id:int}")]
        public async Task<IActionResult> Actualizar(int id, GalloCombate gallo)
        {
            var usuario = await ValidarUsuarioAsync();
            if (usuario is null)
            {
                return Unauthorized("Inicie sesión para actualizar un gallo.");
            }

            if (!PuedeGestionarInscripciones(usuario))
            {
                return StatusCode(StatusCodes.Status403Forbidden);
            }

            if (id != gallo.Id)
            {
                return BadRequest("El identificador no coincide.");
            }

            var existente = await _context.GallosCombate.FirstOrDefaultAsync(g => g.Id == id);
            if (existente is null)
            {
                return NotFound("Gallo no encontrado.");
            }

            var evento = await _context.EventosGallera
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == existente.EventoId);
            if (evento?.Estado == EstadoEvento.Finalizado)
            {
                return BadRequest("No se pueden modificar gallos de un evento finalizado.");
            }

            if (string.IsNullOrWhiteSpace(gallo.NumeroAnillo))
            {
                return BadRequest("El número de anillo es obligatorio.");
            }

            if (gallo.PesoGramos <= 0 || gallo.PesoGramos > 10000m)
            {
                return BadRequest("El peso debe ser mayor a 0 y no superar 10,000 gramos.");
            }

            var anilloNormalizado = gallo.NumeroAnillo.Trim().ToUpperInvariant();
            var anilloDuplicado = await _context.GallosCombate
                .AnyAsync(g => g.EventoId == existente.EventoId
                    && g.Id != existente.Id
                    && g.NumeroAnillo.ToUpper() == anilloNormalizado);
            if (anilloDuplicado)
            {
                return BadRequest($"El número de anillo '{anilloNormalizado}' ya está registrado en este evento.");
            }

            existente.NumeroAnillo = anilloNormalizado;
            existente.PesoGramos = gallo.PesoGramos;
            existente.ColorPluma = string.IsNullOrWhiteSpace(gallo.ColorPluma) ? existente.ColorPluma : gallo.ColorPluma.Trim();
            existente.TipoArma = string.IsNullOrWhiteSpace(gallo.TipoArma) ? existente.TipoArma : gallo.TipoArma.Trim();
            existente.EstadoSanitario = gallo.EstadoSanitario;
            existente.MotivoObservacion = gallo.MotivoObservacion?.Trim();

            await _context.SaveChangesAsync();
            _transmisionesTorneo.Publicar(existente.EventoId, "GalloActualizado", existente.Id);
            return NoContent();
        }

        [RolesPermitidos(RolUsuario.Duenio)]
        [HttpDelete("{id:int}")]
        public async Task<IActionResult> Eliminar(int id)
        {
            var usuario = await ValidarUsuarioAsync();
            if (usuario is null)
            {
                return Unauthorized("Inicie sesión para eliminar un gallo.");
            }

            if (!ReglasInscripcion.PuedeEliminarInscripcion(usuario.Rol))
            {
                return StatusCode(
                    StatusCodes.Status403Forbidden,
                    new { mensaje = "Solo el Dueño del coliseo tiene permiso para eliminar gallos registrados." });
            }

            var gallo = await _context.GallosCombate.FirstOrDefaultAsync(g => g.Id == id);
            if (gallo is null)
            {
                return NotFound("Gallo no encontrado.");
            }

            var evento = await _context.EventosGallera
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == gallo.EventoId);
            if (evento?.Estado == EstadoEvento.Finalizado)
            {
                return BadRequest("No se pueden eliminar gallos de un evento finalizado.");
            }

            var tienePelea = await _context.PeleasCombate
                .AnyAsync(p => p.GalloRojoId == id || p.GalloAzulId == id);

            if (tienePelea)
            {
                return BadRequest("No se puede eliminar el ejemplar porque ya forma parte de una pelea programada.");
            }

            var eventoId = gallo.EventoId;
            _context.GallosCombate.Remove(gallo);
            await _context.SaveChangesAsync();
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
