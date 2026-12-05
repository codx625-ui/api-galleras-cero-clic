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

        [RolesPermitidos(
            RolUsuario.Administrador,
            RolUsuario.MesaInscripcionBalanza,
            RolUsuario.OperadorEmparejamientosPactos,
            RolUsuario.OperadorApuestas,
            RolUsuario.JuezPelea)]
        [HttpGet]
        public async Task<ActionResult<IEnumerable<GalloCombate>>> ObtenerTodos(
            [FromQuery] int? eventoId,
            [FromQuery] int? galponId,
            [FromQuery] bool respuestaLigera = false)
        {
            var usuario = await ValidarUsuarioAsync();
            if (usuario is null)
            {
                return Unauthorized("Inicie sesión para consultar los gallos.");
            }

            var puedeVerPii = PuedeVerDatosContacto(usuario);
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
            if (respuestaLigera)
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
                            DocumentoIdentidad = puedeVerPii ? g.Galpon.DocumentoIdentidad : null,
                            Telefono = puedeVerPii ? g.Galpon.Telefono : null,
                            Ciudad = g.Galpon.Ciudad,
                            Pais = g.Galpon.Pais,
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

                if (!puedeVerPii)
                {
                    foreach (var g in gallos)
                    {
                        OcultarPiiGalponGallo(g);
                    }
                }
            }

            return Ok(gallos.OrderBy(g => g.PesoGramos));
        }

        [RolesPermitidos(
            RolUsuario.Administrador,
            RolUsuario.MesaInscripcionBalanza,
            RolUsuario.OperadorEmparejamientosPactos,
            RolUsuario.OperadorApuestas,
            RolUsuario.JuezPelea)]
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

            if (gallo is null)
            {
                return NotFound("Gallo no encontrado.");
            }

            if (!PuedeVerDatosContacto(usuario))
            {
                OcultarPiiGalponGallo(gallo);
            }

            return Ok(gallo);
        }

        [RolesPermitidos(
            RolUsuario.Administrador,
            RolUsuario.MesaInscripcionBalanza,
            RolUsuario.OperadorEmparejamientosPactos,
            RolUsuario.OperadorApuestas,
            RolUsuario.JuezPelea)]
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

            if (string.IsNullOrWhiteSpace(peticion.NumeroAnillo) || peticion.NumeroAnillo.Trim().Length > 40)
            {
                return BadRequest("El número de anillo es obligatorio y no debe superar los 40 caracteres.");
            }

            if (!Enum.IsDefined(peticion.EstadoSanitario))
            {
                return BadRequest("El estado sanitario indicado no es válido.");
            }

            if (peticion.PesoGramos < 100m || peticion.PesoGramos > 10000m)
            {
                return BadRequest("El peso debe estar entre 100 y 10,000 gramos.");
            }

            var colorLimpio = string.IsNullOrWhiteSpace(peticion.ColorPluma) ? "Giro" : peticion.ColorPluma.Trim();
            var armaLimpia = string.IsNullOrWhiteSpace(peticion.TipoArma) ? "Carey" : peticion.TipoArma.Trim();
            var obsLimpia = string.IsNullOrWhiteSpace(peticion.MotivoObservacion) ? null : peticion.MotivoObservacion.Trim();
            if (colorLimpio.Length > 60 || armaLimpia.Length > 60 || (obsLimpia?.Length ?? 0) > 200)
            {
                return BadRequest("Los campos de pluma, arma u observación superan el largo máximo permitido.");
            }

            if ((peticion.EstadoSanitario == EstadoSanitarioGallo.Observado || peticion.EstadoSanitario == EstadoSanitarioGallo.Rechazado)
                && string.IsNullOrWhiteSpace(obsLimpia))
            {
                return BadRequest("Indique el motivo al marcar un gallo como observado o rechazado.");
            }

            await using var transaccion = await _context.Database.BeginTransactionAsync();
            try
            {
                if (_context.Database.IsRelational())
                {
                    await _context.EventosGallera
                        .FromSqlInterpolated($"SELECT * FROM \"EventosGallera\" WHERE \"Id\" = {peticion.EventoId} FOR UPDATE")
                        .IgnoreQueryFilters()
                        .AsNoTracking()
                        .FirstOrDefaultAsync();
                }

                var evento = await _context.EventosGallera
                    .AsNoTracking()
                    .FirstOrDefaultAsync(e => e.Id == peticion.EventoId);
                if (evento is null)
                {
                    await transaccion.RollbackAsync();
                    return NotFound("El evento especificado no existe.");
                }

                if (evento.Estado == EstadoEvento.InscripcionCerrada || evento.Estado == EstadoEvento.Finalizado)
                {
                    await transaccion.RollbackAsync();
                    return BadRequest("No se pueden registrar nuevos gallos; las inscripciones o el evento están cerrados.");
                }

                var galpon = await _context.Galpones.FirstOrDefaultAsync(t => t.Id == peticion.GalponId);
                if (galpon is null || galpon.EventoId != peticion.EventoId)
                {
                    await transaccion.RollbackAsync();
                    return BadRequest("La galpon especificada no pertenece a este evento.");
                }

                if (galpon.Suspendida)
                {
                    await transaccion.RollbackAsync();
                    return BadRequest("No se pueden agregar gallos porque esta galpon se encuentra suspendida.");
                }

                var cantidadActualGalpon = await _context.GallosCombate
                    .CountAsync(g => g.EventoId == peticion.EventoId && g.GalponId == galpon.Id);

                var cantidadPagadaGalpon = await _context.PagosInscripcion
                    .Where(p => p.EventoId == peticion.EventoId && p.GalponId == galpon.Id)
                    .SumAsync(p => (int?)p.CantidadGallos) ?? 0;

                if (cantidadPagadaGalpon <= cantidadActualGalpon)
                {
                    await transaccion.RollbackAsync();
                    return BadRequest("Debe pagar la tarifa de inscripción en Pagos antes de registrar este gallo.");
                }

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
                    await transaccion.RollbackAsync();
                    return BadRequest(errorCupo);
                }

                var anilloNormalizado = peticion.NumeroAnillo.Trim().ToUpperInvariant();

                // Validar que el anillo no esté duplicado en este evento
                var anilloDuplicado = await _context.GallosCombate
                    .AnyAsync(g => g.EventoId == peticion.EventoId && g.NumeroAnillo.ToUpper() == anilloNormalizado);

                if (anilloDuplicado)
                {
                    await transaccion.RollbackAsync();
                    return BadRequest($"El número de anillo '{anilloNormalizado}' ya fue registrado en este evento.");
                }

                var nuevoGallo = new GalloCombate
                {
                    EventoId = peticion.EventoId,
                    GalponId = peticion.GalponId,
                    NumeroAnillo = anilloNormalizado,
                    PesoGramos = decimal.Round(peticion.PesoGramos, 2),
                    ColorPluma = colorLimpio,
                    TipoArma = armaLimpia,
                    EstadoSanitario = peticion.EstadoSanitario,
                    MotivoObservacion = obsLimpia,
                    CasillaJaula = string.Empty,
                    FechaPesaje = DateTimeOffset.UtcNow
                };

                _context.GallosCombate.Add(nuevoGallo);
                await _context.SaveChangesAsync();
                nuevoGallo.CasillaJaula = nuevoGallo.Id.ToString("D4");
                await _context.SaveChangesAsync();
                await transaccion.CommitAsync();
                _transmisionesTorneo.Publicar(nuevoGallo.EventoId, "GalloActualizado", nuevoGallo.Id);

                return CreatedAtAction(nameof(ObtenerPorId), new { id = nuevoGallo.Id }, nuevoGallo);
            }
            catch
            {
                await transaccion.RollbackAsync();
                throw;
            }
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

            if (string.IsNullOrWhiteSpace(gallo.NumeroAnillo) || gallo.NumeroAnillo.Trim().Length > 40)
            {
                return BadRequest("El número de anillo es obligatorio y no debe superar los 40 caracteres.");
            }

            if (!Enum.IsDefined(gallo.EstadoSanitario))
            {
                return BadRequest("El estado sanitario indicado no es válido.");
            }

            if (gallo.PesoGramos < 100m || gallo.PesoGramos > 10000m)
            {
                return BadRequest("El peso debe estar entre 100 y 10,000 gramos.");
            }

            var colorLimpio = string.IsNullOrWhiteSpace(gallo.ColorPluma) ? existente.ColorPluma : gallo.ColorPluma.Trim();
            var armaLimpia = string.IsNullOrWhiteSpace(gallo.TipoArma) ? existente.TipoArma : gallo.TipoArma.Trim();
            var obsLimpia = string.IsNullOrWhiteSpace(gallo.MotivoObservacion) ? null : gallo.MotivoObservacion.Trim();
            if (colorLimpio.Length > 60 || armaLimpia.Length > 60 || (obsLimpia?.Length ?? 0) > 200)
            {
                return BadRequest("Los campos de pluma, arma u observación superan el largo máximo permitido.");
            }

            if ((gallo.EstadoSanitario == EstadoSanitarioGallo.Observado || gallo.EstadoSanitario == EstadoSanitarioGallo.Rechazado)
                && string.IsNullOrWhiteSpace(obsLimpia))
            {
                return BadRequest("Indique el motivo al marcar un gallo como observado o rechazado.");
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
            existente.PesoGramos = decimal.Round(gallo.PesoGramos, 2);
            existente.ColorPluma = colorLimpio;
            existente.TipoArma = armaLimpia;
            existente.EstadoSanitario = gallo.EstadoSanitario;
            existente.MotivoObservacion = obsLimpia;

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

        private static bool PuedeVerDatosContacto(UsuarioSistema usuario)
        {
            return JerarquiaRoles.EsRolDirectivo(usuario.Rol)
                || usuario.Rol == RolUsuario.MesaInscripcionBalanza;
        }

        private static void OcultarPiiGalponGallo(GalloCombate gallo)
        {
            if (gallo.Galpon is null)
            {
                return;
            }

            gallo.Galpon.DocumentoIdentidad = null;
            gallo.Galpon.Telefono = null;
        }
    }
}
