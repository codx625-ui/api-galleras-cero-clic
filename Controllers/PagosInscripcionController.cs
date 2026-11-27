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

            var pagosDto = pagos.Select(p => MapearPagoDto(
                p,
                p.Galpon,
                mapaAnillos.TryGetValue(p.GalponId, out var anillos) ? anillos : new List<string>()
            )).ToList();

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
                    var anillosExistente = await ObtenerAnillosGalponAsync(peticion.EventoId, galpon.Id);
                    return Ok(MapearPagoDto(pagoExistente, galpon, anillosExistente));
                }
            }

            var usarTransaccion = _context.Database.IsRelational();
            await using var transaccion = usarTransaccion
                ? await _context.Database.BeginTransactionAsync()
                : null;

            PagoInscripcion pago;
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

                if (claveIdempotencia is not null)
                {
                    var pagoExistenteEnBloqueo = await _context.PagosInscripcion
                        .AsNoTracking()
                        .FirstOrDefaultAsync(p => p.EventoId == peticion.EventoId && p.ClaveIdempotencia == claveIdempotencia);
                    if (pagoExistenteEnBloqueo is not null)
                    {
                        if (transaccion is not null)
                        {
                            await transaccion.RollbackAsync();
                        }
                        var anillosExistente = await ObtenerAnillosGalponAsync(peticion.EventoId, galpon.Id);
                        return Ok(MapearPagoDto(pagoExistenteEnBloqueo, galpon, anillosExistente));
                    }
                }

                var cantidadPagadaGalpon = await _context.PagosInscripcion
                    .Where(p => p.EventoId == peticion.EventoId && p.GalponId == galpon.Id)
                    .SumAsync(p => (int?)p.CantidadGallos) ?? 0;

                var documentoDuenio = galpon.DocumentoIdentidad?.Trim();
                var cantidadPagadaPersona = !string.IsNullOrWhiteSpace(documentoDuenio)
                    ? await _context.PagosInscripcion
                        .Where(p => p.EventoId == peticion.EventoId
                            && p.Galpon != null
                            && p.Galpon.DocumentoIdentidad == documentoDuenio)
                        .SumAsync(p => (int?)p.CantidadGallos) ?? 0
                    : cantidadPagadaGalpon;

                var errorPago = ReglasInscripcion.ValidarPagoInscripcion(
                    peticion.CantidadGallos,
                    cantidadPagadaGalpon,
                    cantidadPagadaPersona,
                    peticion.MetodoPago,
                    peticion.NumeroComprobante,
                    peticion.Observaciones,
                    cantidadMinimaRequerida: 1,
                    documentoIdentidad: documentoDuenio);
                if (errorPago is not null)
                {
                    if (transaccion is not null)
                    {
                        await transaccion.RollbackAsync();
                    }
                    return BadRequest(new { mensaje = errorPago });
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
                    var anillosConcurrente = await ObtenerAnillosGalponAsync(peticion.EventoId, galpon.Id);
                    return Ok(MapearPagoDto(existenteConcurrente, galpon, anillosConcurrente));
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
            _transmisionesTorneo.Publicar(peticion.EventoId, "TesoreriaActualizada");

            var anillos = await ObtenerAnillosGalponAsync(peticion.EventoId, galpon.Id);
            return Ok(MapearPagoDto(pago, galpon, anillos));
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
