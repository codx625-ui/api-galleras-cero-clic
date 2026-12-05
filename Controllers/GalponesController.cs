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

        [RolesPermitidos(
            RolUsuario.Administrador,
            RolUsuario.MesaInscripcionBalanza,
            RolUsuario.OperadorEmparejamientosPactos,
            RolUsuario.OperadorApuestas,
            RolUsuario.JuezPelea,
            RolUsuario.Tesorero)]
        [HttpGet]
        public async Task<ActionResult<IEnumerable<Galpon>>> ObtenerTodas([FromQuery] int? eventoId)
        {
            var usuario = await ValidarUsuarioAsync();
            if (usuario is null)
            {
                return Unauthorized("Inicie sesión para consultar las galpones.");
            }

            var puedeVerPii = PuedeVerDatosContacto(usuario);
            var consulta = _context.Galpones.AsNoTracking().Include(t => t.Gallos).AsQueryable();

            if (eventoId.HasValue)
            {
                consulta = consulta.Where(t => t.EventoId == eventoId.Value);
            }

            var lista = await consulta.OrderBy(t => t.NombreGalpon).ToListAsync();
            if (!puedeVerPii)
            {
                foreach (var galpon in lista)
                {
                    OcultarPiiGalpon(galpon);
                }
            }

            return Ok(lista);
        }

        [RolesPermitidos(
            RolUsuario.Administrador,
            RolUsuario.MesaInscripcionBalanza,
            RolUsuario.OperadorEmparejamientosPactos,
            RolUsuario.OperadorApuestas,
            RolUsuario.JuezPelea,
            RolUsuario.Tesorero)]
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

            if (galpon is null)
            {
                return NotFound("Galpon no encontrada.");
            }

            if (!PuedeVerDatosContacto(usuario))
            {
                OcultarPiiGalpon(galpon);
            }

            return Ok(galpon);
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

                var eventoBloqueado = await _context.EventosGallera
                    .AsNoTracking()
                    .FirstOrDefaultAsync(e => e.Id == peticion.EventoId);
                if (eventoBloqueado is null
                    || eventoBloqueado.Estado == EstadoEvento.InscripcionCerrada
                    || eventoBloqueado.Estado == EstadoEvento.Finalizado)
                {
                    await transaccion.RollbackAsync();
                    return BadRequest("Las inscripciones para este evento ya se encuentran cerradas.");
                }
                evento = eventoBloqueado;

                var cantidadGallosPersona = string.IsNullOrWhiteSpace(documento)
                    ? 0
                    : await _context.GallosCombate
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
                    await transaccion.RollbackAsync();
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
                    await transaccion.RollbackAsync();
                    return BadRequest($"El número de anillo '{anilloExistente}' ya fue registrado en este evento.");
                }

                string? metodoPagoInicial = null;
                string? comprobantePagoInicial = null;
                string? observacionesPagoInicial = null;
                string? claveIdempotenciaPago = null;
                var cantidadGallosPagoInicial = peticion.GallosIniciales.Count;

                if (peticion.PagoInicial.CantidadGallos != peticion.GallosIniciales.Count)
                {
                    await transaccion.RollbackAsync();
                    return BadRequest("La cantidad cobrada debe coincidir exactamente con los gallos inscritos.");
                }

                if (peticion.PagoInicial is not null)
                {
                    claveIdempotenciaPago = string.IsNullOrWhiteSpace(peticion.PagoInicial.ClaveIdempotencia)
                        ? null
                        : peticion.PagoInicial.ClaveIdempotencia.Trim();
                    if (claveIdempotenciaPago is not null && claveIdempotenciaPago.Length > 80)
                    {
                        await transaccion.RollbackAsync();
                        return BadRequest("La clave de idempotencia del pago no puede superar los 80 caracteres.");
                    }

                    if (claveIdempotenciaPago is not null)
                    {
                        var pagoDuplicado = await _context.PagosInscripcion
                            .AsNoTracking()
                            .FirstOrDefaultAsync(p =>
                                p.EventoId == peticion.EventoId &&
                                p.ClaveIdempotencia == claveIdempotenciaPago);
                        if (pagoDuplicado is not null)
                        {
                            var galponExistente = await _context.Galpones
                                .AsNoTracking()
                                .Include(t => t.Gallos)
                                .FirstOrDefaultAsync(t => t.Id == pagoDuplicado.GalponId);
                            if (galponExistente is not null)
                            {
                                await transaccion.RollbackAsync();
                                if (!CoincideSolicitudInscripcionInicial(
                                    pagoDuplicado,
                                    galponExistente,
                                    peticion,
                                    documento,
                                    telefono))
                                {
                                    return Conflict("La clave de inscripción ya fue utilizada con datos distintos. Revise el historial antes de intentar nuevamente.");
                                }
                                return Ok(galponExistente);
                            }
                        }
                    }

                    cantidadGallosPagoInicial = peticion.PagoInicial.CantidadGallos > 0
                        ? peticion.PagoInicial.CantidadGallos
                        : peticion.GallosIniciales.Count;

                    var cantidadPagadaPersona = !string.IsNullOrWhiteSpace(documento)
                        ? await _context.PagosInscripcion
                            .Where(p => p.EventoId == peticion.EventoId
                                && p.Galpon != null
                                && p.Galpon.DocumentoIdentidad == documento)
                            .SumAsync(p => (int?)p.CantidadGallos) ?? 0
                        : 0;

                    var errorPago = ReglasInscripcion.ValidarPagoInscripcion(
                        cantidadGallosPagoInicial,
                        cantidadPagadaActualGalpon: 0,
                        cantidadPagadaActualPersona: cantidadPagadaPersona,
                        metodoPago: peticion.PagoInicial.MetodoPago,
                        numeroComprobante: peticion.PagoInicial.NumeroComprobante,
                        observaciones: peticion.PagoInicial.Observaciones,
                        cantidadMinimaRequerida: peticion.GallosIniciales.Count,
                        documentoIdentidad: documento);
                    if (errorPago is not null)
                    {
                        await transaccion.RollbackAsync();
                        return BadRequest(errorPago);
                    }

                    metodoPagoInicial = ReglasInscripcion.NormalizarMetodoPagoInscripcion(peticion.PagoInicial.MetodoPago)!;
                    comprobantePagoInicial = metodoPagoInicial == "Efectivo" || string.IsNullOrWhiteSpace(peticion.PagoInicial.NumeroComprobante)
                        ? null
                        : peticion.PagoInicial.NumeroComprobante.Trim();
                    observacionesPagoInicial = string.IsNullOrWhiteSpace(peticion.PagoInicial.Observaciones)
                        ? null
                        : peticion.PagoInicial.Observaciones.Trim();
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
                    Suspendida = false,
                    FechaRegistro = DateTimeOffset.UtcNow
                };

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

                if (metodoPagoInicial is not null)
                {
                    var tarifaUnitaria = decimal.Round(evento.TarifaInscripcionSoles, 2);
                    var totalPago = decimal.Round(tarifaUnitaria * cantidadGallosPagoInicial, 2);
                    var nombreCobrador = !string.IsNullOrWhiteSpace(usuario.NombreCompleto)
                        ? (usuario.NombreCompleto.Length > 100 ? usuario.NombreCompleto[..100] : usuario.NombreCompleto)
                        : usuario.NombreUsuario;

                    var pagoInicial = new PagoInscripcion
                    {
                        EventoId = peticion.EventoId,
                        GalponId = nuevaGalpon.Id,
                        CodigoTicket = string.Empty,
                        CantidadGallos = cantidadGallosPagoInicial,
                        TarifaUnitariaSoles = tarifaUnitaria,
                        TotalSoles = totalPago,
                        MetodoPago = metodoPagoInicial,
                        NumeroComprobante = comprobantePagoInicial,
                        NombrePagador = nuevaGalpon.NombreDuenio,
                        Observaciones = observacionesPagoInicial,
                        ClaveIdempotencia = claveIdempotenciaPago,
                        FechaPago = DateTimeOffset.UtcNow,
                        UsuarioCobradorId = usuario.Id,
                        NombreUsuarioCobrador = nombreCobrador
                    };

                    _context.PagosInscripcion.Add(pagoInicial);
                    await _context.SaveChangesAsync();
                    pagoInicial.CodigoTicket = $"INS-{pagoInicial.Id:D5}";
                }

                await _context.SaveChangesAsync();
                await transaccion.CommitAsync();

                _transmisionesTorneo.Publicar(nuevaGalpon.EventoId, "GalponActualizada", nuevaGalpon.Id);
                _transmisionesTorneo.Publicar(nuevaGalpon.EventoId, "GalloActualizado");
                _transmisionesTorneo.Publicar(nuevaGalpon.EventoId, "TesoreriaActualizada");
                _transmisionesApuestas.Publicar(nuevaGalpon.EventoId, "PadronActualizado");

                return CreatedAtAction(nameof(ObtenerPorId), new { id = nuevaGalpon.Id }, nuevaGalpon);
            }
            catch
            {
                await transaccion.RollbackAsync();
                throw;
            }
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
            var errorContacto = ReglasInscripcion.ValidarDatosCompletosDuenio(
                galpon.NombreGalpon,
                galpon.NombreDuenio,
                documento,
                telefono,
                galpon.Ciudad);
            if (errorContacto is not null)
            {
                return BadRequest(errorContacto);
            }

            var paisLimpio = string.IsNullOrWhiteSpace(galpon.Pais) ? "Perú" : galpon.Pais.Trim();
            if (paisLimpio.Length > 80)
            {
                return BadRequest("El país no puede superar los 80 caracteres.");
            }

            existente.NombreGalpon = galpon.NombreGalpon.Trim();
            existente.NombreDuenio = galpon.NombreDuenio.Trim();
            existente.DocumentoIdentidad = documento;
            existente.Telefono = telefono;
            existente.Ciudad = galpon.Ciudad.Trim();
            existente.Pais = paisLimpio;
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

            var tienePagos = await _context.PagosInscripcion
                .AnyAsync(p => p.GalponId == id);
            if (tienePagos)
            {
                return BadRequest("No se puede eliminar el galpón porque cuenta con pagos de inscripción registrados.");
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

        private static bool CoincideSolicitudInscripcionInicial(
            PagoInscripcion pago,
            Galpon galpon,
            PeticionRegistrarGalponDto peticion,
            string? documento,
            string? telefono)
        {
            var metodo = ReglasInscripcion.NormalizarMetodoPagoInscripcion(
                peticion.PagoInicial.MetodoPago);
            var comprobante = metodo == "Efectivo"
                || string.IsNullOrWhiteSpace(peticion.PagoInicial.NumeroComprobante)
                    ? null
                    : peticion.PagoInicial.NumeroComprobante.Trim();
            var observaciones = string.IsNullOrWhiteSpace(peticion.PagoInicial.Observaciones)
                ? null
                : peticion.PagoInicial.Observaciones.Trim();

            if (pago.EventoId != peticion.EventoId
                || pago.CantidadGallos != peticion.GallosIniciales.Count
                || pago.CantidadGallos != peticion.PagoInicial.CantidadGallos
                || !string.Equals(pago.MetodoPago, metodo, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(pago.NumeroComprobante, comprobante, StringComparison.Ordinal)
                || !string.Equals(pago.Observaciones, observaciones, StringComparison.Ordinal)
                || !string.Equals(galpon.NombreGalpon, peticion.NombreGalpon.Trim(), StringComparison.Ordinal)
                || !string.Equals(galpon.NombreDuenio, peticion.NombreDuenio.Trim(), StringComparison.Ordinal)
                || !string.Equals(galpon.DocumentoIdentidad, documento, StringComparison.Ordinal)
                || !string.Equals(galpon.Telefono, telefono, StringComparison.Ordinal)
                || !string.Equals(galpon.Ciudad, peticion.Ciudad.Trim(), StringComparison.Ordinal)
                || !string.Equals(galpon.Pais, string.IsNullOrWhiteSpace(peticion.Pais) ? "Perú" : peticion.Pais.Trim(), StringComparison.Ordinal))
            {
                return false;
            }

            var gallosExistentes = galpon.Gallos.OrderBy(g => g.Id).ToList();
            if (gallosExistentes.Count != peticion.GallosIniciales.Count) return false;

            for (var indice = 0; indice < gallosExistentes.Count; indice++)
            {
                var existente = gallosExistentes[indice];
                var solicitado = peticion.GallosIniciales[indice];
                if (!string.Equals(existente.NumeroAnillo, solicitado.NumeroAnillo.Trim().ToUpperInvariant(), StringComparison.Ordinal)
                    || existente.PesoGramos != decimal.Round(solicitado.PesoGramos, 2)
                    || !string.Equals(existente.ColorPluma, string.IsNullOrWhiteSpace(solicitado.ColorPluma) ? "Giro" : solicitado.ColorPluma.Trim(), StringComparison.Ordinal)
                    || !string.Equals(existente.TipoArma, string.IsNullOrWhiteSpace(solicitado.TipoArma) ? "Carey" : solicitado.TipoArma.Trim(), StringComparison.Ordinal)
                    || existente.EstadoSanitario != solicitado.EstadoSanitario
                    || !string.Equals(existente.MotivoObservacion, solicitado.MotivoObservacion?.Trim(), StringComparison.Ordinal))
                {
                    return false;
                }
            }

            return true;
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

        private static void OcultarPiiGalpon(Galpon galpon)
        {
            galpon.DocumentoIdentidad = null;
            galpon.Telefono = null;
        }
    }
}
