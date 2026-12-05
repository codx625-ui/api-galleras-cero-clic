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
    [Route("api/pagos-inscripcion")]
    public class PagosInscripcionController : ControllerBase
    {
        private readonly ApplicationDbContext _context;
        private readonly IAutenticacionServicio _autenticacionServicio;
        private readonly AdministradorTransmisionesTorneo _transmisionesTorneo;

        public PagosInscripcionController(
            ApplicationDbContext context,
            IAutenticacionServicio autenticacionServicio,
            AdministradorTransmisionesTorneo transmisionesTorneo)
        {
            _context = context;
            _autenticacionServicio = autenticacionServicio;
            _transmisionesTorneo = transmisionesTorneo;
        }

        [RolesPermitidos(RolUsuario.Administrador, RolUsuario.MesaInscripcionBalanza, RolUsuario.Tesorero)]
        [HttpGet]
        public async Task<ActionResult<ResumenPagosInscripcionDto>> ObtenerResumen([FromQuery] int eventoId)
        {
            var usuario = await ValidarUsuarioAsync();
            if (usuario is null)
            {
                return Unauthorized(new { mensaje = "Inicie sesión para consultar los pagos de inscripción." });
            }

            if (!PuedeConsultarPagos(usuario))
            {
                return StatusCode(StatusCodes.Status403Forbidden);
            }

            var evento = await _context.EventosGallera
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == eventoId);
            if (evento is null)
            {
                return NotFound(new { mensaje = "Evento no encontrado." });
            }

            var pagos = await _context.PagosInscripcion
                .AsNoTracking()
                .Include(p => p.Galpon)
                .Where(p => p.EventoId == eventoId)
                .OrderByDescending(p => p.FechaPago)
                .ThenByDescending(p => p.Id)
                .ToListAsync();

            var anillosPorGalpon = await _context.GallosCombate
                .AsNoTracking()
                .Where(g => g.EventoId == eventoId)
                .OrderBy(g => g.Id)
                .Select(g => new { g.GalponId, g.NumeroAnillo })
                .ToListAsync();

            var mapaAnillos = anillosPorGalpon
                .GroupBy(g => g.GalponId)
                .ToDictionary(g => g.Key, g => g.Select(x => x.NumeroAnillo).ToList());

            var pagosDto = MapearPagosDto(pagos, mapaAnillos);

            var recaudacionPorMetodo = pagos
                .GroupBy(p => string.IsNullOrWhiteSpace(p.MetodoPago) ? "Efectivo" : p.MetodoPago.Trim())
                .ToDictionary(g => g.Key, g => decimal.Round(g.Sum(x => x.TotalSoles), 2));

            return Ok(new ResumenPagosInscripcionDto
            {
                EventoId = eventoId,
                TarifaInscripcionSoles = evento.TarifaInscripcionSoles,
                TotalPagos = pagosDto.Count,
                TotalGallosPagados = pagos.Sum(p => p.CantidadGallos),
                TotalRecaudadoSoles = decimal.Round(pagos.Sum(p => p.TotalSoles), 2),
                RecaudacionPorMetodo = recaudacionPorMetodo,
                Pagos = pagosDto
            });
        }

        [RolesPermitidos(RolUsuario.Administrador, RolUsuario.MesaInscripcionBalanza)]
        [HttpPost]
        public async Task<ActionResult<PagoInscripcionDto>> RegistrarPago(
            [FromBody] PeticionRegistrarPagoInscripcionDto peticion)
        {
            var usuario = await ValidarUsuarioAsync();
            if (usuario is null)
            {
                return Unauthorized(new { mensaje = "La sesión no es válida o ha vencido." });
            }

            if (!PuedeCobrarInscripcion(usuario))
            {
                return StatusCode(
                    StatusCodes.Status403Forbidden,
                    new { mensaje = "Solo el rol de Inscripción y Balanza puede cobrar inscripciones de gallos." });
            }

            var evento = await _context.EventosGallera
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == peticion.EventoId);
            if (evento is null)
            {
                return NotFound(new { mensaje = "Evento no encontrado." });
            }

            if (evento.Estado == EstadoEvento.Finalizado)
            {
                return BadRequest(new { mensaje = "No se pueden registrar pagos de inscripción en un evento finalizado." });
            }

            var galpon = await _context.Galpones
                .AsNoTracking()
                .FirstOrDefaultAsync(g => g.Id == peticion.GalponId && g.EventoId == peticion.EventoId);
            if (galpon is null)
            {
                return NotFound(new { mensaje = "El galpón especificado no pertenece a este evento." });
            }

            if (galpon.Suspendida)
            {
                return BadRequest(new { mensaje = "No se pueden registrar pagos para un galpón suspendido." });
            }

            var claveIdempotencia = string.IsNullOrWhiteSpace(peticion.ClaveIdempotencia)
                ? null
                : peticion.ClaveIdempotencia.Trim();
            if (claveIdempotencia is not null && claveIdempotencia.Length > 80)
            {
                return BadRequest(new { mensaje = "La clave de idempotencia no puede superar los 80 caracteres." });
            }

            if (claveIdempotencia is not null)
            {
                var pagoExistente = await _context.PagosInscripcion
                    .AsNoTracking()
                    .FirstOrDefaultAsync(p => p.EventoId == peticion.EventoId && p.ClaveIdempotencia == claveIdempotencia);
                if (pagoExistente is not null)
                {
                    if (!await CoincideSolicitudPagoAsync(pagoExistente, galpon, peticion))
                    {
                        return Conflict(new { mensaje = "La clave de cobro ya fue utilizada con datos distintos. Revise el historial antes de intentar nuevamente." });
                    }
                    return Ok(await ObtenerPagoDtoAsync(pagoExistente, galpon));
                }
            }

            var usarTransaccion = _context.Database.IsRelational();
            await using var transaccion = usarTransaccion
                ? await _context.Database.BeginTransactionAsync()
                : null;

            PagoInscripcion pago;
            GalloCombate? nuevoGallo = null;
            try
            {
                if (usarTransaccion)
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
                if (eventoBloqueado is null)
                {
                    if (transaccion is not null) await transaccion.RollbackAsync();
                    return NotFound(new { mensaje = "Evento no encontrado." });
                }
                if (eventoBloqueado.Estado == EstadoEvento.Finalizado
                    || (peticion.GalloPorRegistrar is not null
                        && eventoBloqueado.Estado == EstadoEvento.InscripcionCerrada))
                {
                    if (transaccion is not null) await transaccion.RollbackAsync();
                    return BadRequest(new { mensaje = "No se puede cobrar o inscribir gallos porque el evento ya cerró la operación correspondiente." });
                }
                evento = eventoBloqueado;

                if (claveIdempotencia is not null)
                {
                    var pagoExistenteEnBloqueo = await _context.PagosInscripcion
                        .AsNoTracking()
                        .FirstOrDefaultAsync(p => p.EventoId == peticion.EventoId && p.ClaveIdempotencia == claveIdempotencia);
                    if (pagoExistenteEnBloqueo is not null)
                    {
                        if (!await CoincideSolicitudPagoAsync(pagoExistenteEnBloqueo, galpon, peticion))
                        {
                            if (transaccion is not null) await transaccion.RollbackAsync();
                            return Conflict(new { mensaje = "La clave de cobro ya fue utilizada con datos distintos. Revise el historial antes de intentar nuevamente." });
                        }
                        if (transaccion is not null)
                        {
                            await transaccion.RollbackAsync();
                        }
                        return Ok(await ObtenerPagoDtoAsync(pagoExistenteEnBloqueo, galpon));
                    }
                }

                var cantidadPagadaGalpon = await _context.PagosInscripcion
                    .Where(p => p.EventoId == peticion.EventoId && p.GalponId == galpon.Id)
                    .SumAsync(p => (int?)p.CantidadGallos) ?? 0;

                var cantidadRegistradaGalpon = await _context.GallosCombate
                    .CountAsync(g => g.EventoId == peticion.EventoId && g.GalponId == galpon.Id);
                var cantidadPendienteGalpon = Math.Max(0, cantidadRegistradaGalpon - cantidadPagadaGalpon);
                var cantidadEsperadaCobro = cantidadPendienteGalpon
                    + (peticion.GalloPorRegistrar is null ? 0 : 1);

                if (cantidadEsperadaCobro <= 0)
                {
                    if (transaccion is not null) await transaccion.RollbackAsync();
                    return BadRequest(new { mensaje = "No hay gallos pendientes de pago. Registre el pesaje del nuevo gallo para cobrar su tarifa antes de inscribirlo." });
                }

                if (peticion.CantidadGallos != cantidadEsperadaCobro)
                {
                    if (transaccion is not null) await transaccion.RollbackAsync();
                    return BadRequest(new { mensaje = $"Debe cobrar exactamente {cantidadEsperadaCobro} gallo(s): los pendientes de pago" + (peticion.GalloPorRegistrar is null ? "." : " y el nuevo gallo que se está inscribiendo.") });
                }

                var documentoDuenio = galpon.DocumentoIdentidad?.Trim();
                var cantidadPagadaPersona = !string.IsNullOrWhiteSpace(documentoDuenio)
                    ? await _context.PagosInscripcion
                        .Where(p => p.EventoId == peticion.EventoId
                            && p.Galpon != null
                            && p.Galpon.DocumentoIdentidad == documentoDuenio)
                        .SumAsync(p => (int?)p.CantidadGallos) ?? 0
                    : cantidadPagadaGalpon;

                var cantidadRegistradaPersona = !string.IsNullOrWhiteSpace(documentoDuenio)
                    ? await _context.GallosCombate.CountAsync(g =>
                        g.EventoId == peticion.EventoId
                        && g.Galpon != null
                        && g.Galpon.DocumentoIdentidad == documentoDuenio)
                    : cantidadRegistradaGalpon;

                var errorPago = ReglasInscripcion.ValidarPagoInscripcion(
                    peticion.CantidadGallos,
                    cantidadPagadaGalpon,
                    cantidadPagadaPersona,
                    peticion.MetodoPago,
                    peticion.NumeroComprobante,
                    peticion.Observaciones,
                    cantidadMinimaRequerida: cantidadEsperadaCobro,
                    documentoIdentidad: documentoDuenio);
                if (errorPago is not null)
                {
                    if (transaccion is not null)
                    {
                        await transaccion.RollbackAsync();
                    }
                    return BadRequest(new { mensaje = errorPago });
                }

                if (peticion.GalloPorRegistrar is not null)
                {
                    var gallo = peticion.GalloPorRegistrar;
                    var anillo = gallo.NumeroAnillo?.Trim().ToUpperInvariant() ?? string.Empty;
                    var pluma = gallo.ColorPluma?.Trim() ?? string.Empty;
                    var arma = gallo.TipoArma?.Trim() ?? string.Empty;
                    var motivo = gallo.MotivoObservacion?.Trim();

                    if (string.IsNullOrWhiteSpace(anillo) || anillo.Length > 40)
                    {
                        if (transaccion is not null) await transaccion.RollbackAsync();
                        return BadRequest(new { mensaje = "El número de anillo es obligatorio y no debe superar los 40 caracteres." });
                    }
                    if (gallo.PesoGramos < 100m || gallo.PesoGramos > 10000m)
                    {
                        if (transaccion is not null) await transaccion.RollbackAsync();
                        return BadRequest(new { mensaje = "El peso debe estar entre 100 y 10,000 gramos." });
                    }
                    if (pluma.Length > 60 || arma.Length > 60 || (motivo?.Length ?? 0) > 200)
                    {
                        if (transaccion is not null) await transaccion.RollbackAsync();
                        return BadRequest(new { mensaje = "Los datos sanitarios, de pluma o arma superan el largo máximo permitido." });
                    }
                    if (!Enum.IsDefined(gallo.EstadoSanitario))
                    {
                        if (transaccion is not null) await transaccion.RollbackAsync();
                        return BadRequest(new { mensaje = "El estado sanitario indicado no es válido." });
                    }
                    if ((gallo.EstadoSanitario == EstadoSanitarioGallo.Observado
                        || gallo.EstadoSanitario == EstadoSanitarioGallo.Rechazado)
                        && string.IsNullOrWhiteSpace(motivo))
                    {
                        if (transaccion is not null) await transaccion.RollbackAsync();
                        return BadRequest(new { mensaje = "Indique el motivo al marcar un gallo como observado o rechazado." });
                    }

                    var cupoPersona = ReglasInscripcion.ValidarCupoGallosPersona(
                        cantidadActualGalpon: cantidadRegistradaGalpon,
                        cantidadActualPersonaEvento: cantidadRegistradaPersona,
                        cantidadNueva: 1,
                        documentoIdentidad: documentoDuenio);
                    if (cupoPersona is not null)
                    {
                        if (transaccion is not null) await transaccion.RollbackAsync();
                        return BadRequest(new { mensaje = cupoPersona });
                    }

                    var anilloDuplicado = await _context.GallosCombate
                        .AnyAsync(g => g.EventoId == peticion.EventoId
                            && g.NumeroAnillo.ToUpper() == anillo);
                    if (anilloDuplicado)
                    {
                        if (transaccion is not null) await transaccion.RollbackAsync();
                        return BadRequest(new { mensaje = $"El número de anillo '{anillo}' ya fue registrado en este evento." });
                    }

                    nuevoGallo = new GalloCombate
                    {
                        EventoId = peticion.EventoId,
                        GalponId = galpon.Id,
                        NumeroAnillo = anillo,
                        PesoGramos = decimal.Round(gallo.PesoGramos, 2),
                        ColorPluma = string.IsNullOrWhiteSpace(pluma) ? "Giro" : pluma,
                        TipoArma = string.IsNullOrWhiteSpace(arma) ? "Carey" : arma,
                        EstadoSanitario = gallo.EstadoSanitario,
                        MotivoObservacion = string.IsNullOrWhiteSpace(motivo) ? null : motivo,
                        CasillaJaula = string.Empty,
                        FechaPesaje = DateTimeOffset.UtcNow
                    };
                    _context.GallosCombate.Add(nuevoGallo);
                    await _context.SaveChangesAsync();
                    nuevoGallo.CasillaJaula = nuevoGallo.Id.ToString("D4");
                    await _context.SaveChangesAsync();
                }

                var metodoNormalizado = ReglasInscripcion.NormalizarMetodoPagoInscripcion(peticion.MetodoPago)!;
                var comprobante = string.IsNullOrWhiteSpace(peticion.NumeroComprobante)
                    ? null
                    : peticion.NumeroComprobante.Trim();
                var observaciones = string.IsNullOrWhiteSpace(peticion.Observaciones)
                    ? null
                    : peticion.Observaciones.Trim();

                var tarifaUnitaria = decimal.Round(evento.TarifaInscripcionSoles, 2);
                var totalSoles = decimal.Round(tarifaUnitaria * peticion.CantidadGallos, 2);
                var nombreCobrador = !string.IsNullOrWhiteSpace(usuario.NombreCompleto)
                    ? (usuario.NombreCompleto.Length > 100 ? usuario.NombreCompleto[..100] : usuario.NombreCompleto)
                    : usuario.NombreUsuario;

                pago = new PagoInscripcion
                {
                    EventoId = peticion.EventoId,
                    GalponId = galpon.Id,
                    CodigoTicket = string.Empty,
                    CantidadGallos = peticion.CantidadGallos,
                    TarifaUnitariaSoles = tarifaUnitaria,
                    TotalSoles = totalSoles,
                    MetodoPago = metodoNormalizado,
                    NumeroComprobante = metodoNormalizado == "Efectivo" ? null : comprobante,
                    NombrePagador = galpon.NombreDuenio,
                    Observaciones = observaciones,
                    ClaveIdempotencia = claveIdempotencia,
                    FechaPago = DateTimeOffset.UtcNow,
                    UsuarioCobradorId = usuario.Id,
                    NombreUsuarioCobrador = nombreCobrador
                };

                _context.PagosInscripcion.Add(pago);
                await _context.SaveChangesAsync();

                pago.CodigoTicket = $"INS-{pago.Id:D5}";
                await _context.SaveChangesAsync();

                if (transaccion is not null)
                {
                    await transaccion.CommitAsync();
                }
            }
            catch (DbUpdateException) when (claveIdempotencia is not null)
            {
                if (transaccion is not null)
                {
                    await transaccion.RollbackAsync();
                }
                _context.ChangeTracker.Clear();

                var existenteConcurrente = await _context.PagosInscripcion
                    .AsNoTracking()
                    .FirstOrDefaultAsync(p => p.EventoId == peticion.EventoId && p.ClaveIdempotencia == claveIdempotencia);
                if (existenteConcurrente is not null)
                {
                    var galponConcurrente = await _context.Galpones
                        .AsNoTracking()
                        .FirstOrDefaultAsync(g => g.Id == peticion.GalponId && g.EventoId == peticion.EventoId);
                    if (galponConcurrente is null
                        || !await CoincideSolicitudPagoAsync(existenteConcurrente, galponConcurrente, peticion))
                    {
                        return Conflict(new { mensaje = "La clave de cobro ya fue utilizada con datos distintos. Revise el historial antes de intentar nuevamente." });
                    }
                    return Ok(await ObtenerPagoDtoAsync(existenteConcurrente, galpon));
                }

                throw;
            }
            catch
            {
                if (transaccion is not null)
                {
                    await transaccion.RollbackAsync();
                }
                throw;
            }

            _transmisionesTorneo.Publicar(peticion.EventoId, "GalponActualizada", galpon.Id);
            if (nuevoGallo is not null)
            {
                _transmisionesTorneo.Publicar(peticion.EventoId, "GalloActualizado", nuevoGallo.Id);
            }
            _transmisionesTorneo.Publicar(peticion.EventoId, "TesoreriaActualizada");

            return Ok(await ObtenerPagoDtoAsync(pago, galpon));
        }

        private async Task<List<string>> ObtenerAnillosGalponAsync(int eventoId, int galponId)
        {
            return await _context.GallosCombate
                .AsNoTracking()
                .Where(g => g.EventoId == eventoId && g.GalponId == galponId)
                .OrderBy(g => g.Id)
                .Select(g => g.NumeroAnillo)
                .ToListAsync();
        }

        private static PagoInscripcionDto MapearPagoDto(
            PagoInscripcion pago,
            Galpon? galpon,
            List<string> anillosGallos)
        {
            return new PagoInscripcionDto
            {
                Id = pago.Id,
                EventoId = pago.EventoId,
                GalponId = pago.GalponId,
                CodigoTicket = string.IsNullOrWhiteSpace(pago.CodigoTicket)
                    ? $"INS-{pago.Id:D5}"
                    : pago.CodigoTicket,
                CantidadGallos = pago.CantidadGallos,
                TarifaUnitariaSoles = pago.TarifaUnitariaSoles,
                TotalSoles = pago.TotalSoles,
                MetodoPago = pago.MetodoPago,
                NumeroComprobante = pago.NumeroComprobante,
                NombrePagador = string.IsNullOrWhiteSpace(pago.NombrePagador)
                    ? (galpon?.NombreDuenio ?? string.Empty)
                    : pago.NombrePagador,
                Observaciones = pago.Observaciones,
                FechaPago = pago.FechaPago,
                NombreUsuarioCobrador = pago.NombreUsuarioCobrador,
                NombreGalpon = galpon?.NombreGalpon ?? $"Galpón #{pago.GalponId}",
                NombreDuenio = galpon?.NombreDuenio ?? pago.NombrePagador,
                DocumentoIdentidad = galpon?.DocumentoIdentidad,
                Telefono = galpon?.Telefono,
                Ciudad = galpon?.Ciudad ?? string.Empty,
                Pais = galpon?.Pais ?? "Perú",
                AnillosGallos = anillosGallos
            };
        }

        private async Task<PagoInscripcionDto> ObtenerPagoDtoAsync(PagoInscripcion pago, Galpon galpon)
        {
            var pagosGalpon = await _context.PagosInscripcion
                .AsNoTracking()
                .Include(p => p.Galpon)
                .Where(p => p.EventoId == pago.EventoId && p.GalponId == pago.GalponId)
                .OrderBy(p => p.Id)
                .ToListAsync();
            var anillos = await ObtenerAnillosGalponAsync(pago.EventoId, pago.GalponId);
            var mapeados = MapearPagosDto(pagosGalpon, new Dictionary<int, List<string>>
            {
                [pago.GalponId] = anillos
            });
            return mapeados.FirstOrDefault(p => p.Id == pago.Id)
                ?? MapearPagoDto(pago, galpon, new List<string>());
        }

        private async Task<bool> CoincideSolicitudPagoAsync(
            PagoInscripcion pago,
            Galpon galpon,
            PeticionRegistrarPagoInscripcionDto peticion)
        {
            var metodo = ReglasInscripcion.NormalizarMetodoPagoInscripcion(peticion.MetodoPago);
            var comprobante = metodo == "Efectivo" || string.IsNullOrWhiteSpace(peticion.NumeroComprobante)
                ? null
                : peticion.NumeroComprobante.Trim();
            var observaciones = string.IsNullOrWhiteSpace(peticion.Observaciones)
                ? null
                : peticion.Observaciones.Trim();

            if (pago.EventoId != peticion.EventoId
                || pago.GalponId != peticion.GalponId
                || pago.CantidadGallos != peticion.CantidadGallos
                || !string.Equals(pago.MetodoPago, metodo, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(pago.NumeroComprobante, comprobante, StringComparison.Ordinal)
                || !string.Equals(pago.Observaciones, observaciones, StringComparison.Ordinal))
            {
                return false;
            }

            if (peticion.GalloPorRegistrar is null) return true;

            var solicitado = peticion.GalloPorRegistrar;
            var anillo = solicitado.NumeroAnillo?.Trim().ToUpperInvariant();
            var galloRegistrado = await _context.GallosCombate
                .AsNoTracking()
                .FirstOrDefaultAsync(g => g.EventoId == peticion.EventoId
                    && g.GalponId == galpon.Id
                    && g.NumeroAnillo.ToUpper() == anillo);

            return galloRegistrado is not null
                && galloRegistrado.PesoGramos == decimal.Round(solicitado.PesoGramos, 2)
                && string.Equals(galloRegistrado.ColorPluma, solicitado.ColorPluma?.Trim(), StringComparison.Ordinal)
                && string.Equals(galloRegistrado.TipoArma, solicitado.TipoArma?.Trim(), StringComparison.Ordinal)
                && galloRegistrado.EstadoSanitario == solicitado.EstadoSanitario
                && string.Equals(galloRegistrado.MotivoObservacion, solicitado.MotivoObservacion?.Trim(), StringComparison.Ordinal);
        }

        private static List<PagoInscripcionDto> MapearPagosDto(
            IReadOnlyCollection<PagoInscripcion> pagos,
            IReadOnlyDictionary<int, List<string>> anillosPorGalpon)
        {
            var pagosPorId = new Dictionary<int, PagoInscripcionDto>();
            foreach (var grupo in pagos.GroupBy(p => p.GalponId))
            {
                var anillos = anillosPorGalpon.TryGetValue(grupo.Key, out var lista)
                    ? lista
                    : new List<string>();
                var indiceAnillo = 0;
                foreach (var pago in grupo.OrderBy(p => p.Id))
                {
                    var anillosTicket = anillos
                        .Skip(indiceAnillo)
                        .Take(pago.CantidadGallos)
                        .ToList();
                    indiceAnillo += pago.CantidadGallos;
                    pagosPorId[pago.Id] = MapearPagoDto(pago, pago.Galpon, anillosTicket);
                }
            }

            return pagos
                .Select(p => pagosPorId[p.Id])
                .ToList();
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

        private static bool PuedeCobrarInscripcion(UsuarioSistema usuario)
        {
            return JerarquiaRoles.EsRolDirectivo(usuario.Rol)
                || usuario.Rol == RolUsuario.MesaInscripcionBalanza;
        }

        private static bool PuedeConsultarPagos(UsuarioSistema usuario)
        {
            return PuedeCobrarInscripcion(usuario)
                || usuario.Rol == RolUsuario.Tesorero;
        }
    }
}
