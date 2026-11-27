using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SilogisApi.Data;
using SilogisApi.Models;

namespace SilogisApi.Services
{
    public sealed class TesoreriaServicio : ITesoreriaServicio
    {
        private const int LongitudMaximaClaveIdempotencia = 64;
        private const decimal MontoMaximoPermitido = 9999999999999999.99m;

        private static readonly CultureInfo CulturaPeru = CultureInfo.GetCultureInfo("es-PE");
        private static readonly JsonSerializerOptions OpcionesJson = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        private static readonly HashSet<string> DenominacionesPermitidas = new(StringComparer.Ordinal)
        {
            "200", "100", "50", "20", "10", "5", "2", "1", "0.50", "0.20", "0.10"
        };

        private readonly ApplicationDbContext _context;

        public TesoreriaServicio(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<ResultadoOperacionTesoreria<EstadoCajaTesoreriaDto>> ObtenerEstadoCajaAsync(int eventoId)
        {
            var evento = await _context.EventosGallera
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == eventoId);

            if (evento is null)
            {
                return ResultadoOperacionTesoreria<EstadoCajaTesoreriaDto>.Error(
                    StatusCodes.Status404NotFound,
                    "El evento no fue encontrado.");
            }

            var aperturas = await _context.AperturasCajaTesoreria
                .AsNoTracking()
                .Where(a => a.EventoId == eventoId)
                .OrderByDescending(a => a.FechaApertura)
                .ThenByDescending(a => a.Id)
                .ToListAsync();

            var cortes = await _context.CortesCajaTesoreria
                .AsNoTracking()
                .Where(c => c.EventoId == eventoId)
                .OrderByDescending(c => c.FechaCorte)
                .ThenByDescending(c => c.Id)
                .ToListAsync();

            var movimientos = await _context.MovimientosTesoreria
                .AsNoTracking()
                .Where(m => m.EventoId == eventoId)
                .ToListAsync();

            var estadoCaja = MotorCalculoTesoreria.CalcularEstadoCaja(aperturas, cortes);
            var analisis = MotorCalculoTesoreria.AnalizarMovimientos(movimientos);
            var previa = MotorCalculoTesoreria.CalcularPreviaCorte(aperturas, cortes, movimientos);

            var estadoEfectivo = evento.Estado == EstadoEvento.Finalizado
                ? EstadoCajaTesoreria.Cerrada
                : estadoCaja.Estado;
            var efectivoCaja = previa.EfectivoEsperadoSoles;

            return ResultadoOperacionTesoreria<EstadoCajaTesoreriaDto>.Ok(new EstadoCajaTesoreriaDto
            {
                EventoId = eventoId,
                EstadoCaja = estadoEfectivo,
                AperturaActiva = estadoCaja.AperturaActiva is null ? null : MapearAperturaDto(estadoCaja.AperturaActiva),
                UltimaApertura = estadoCaja.UltimaApertura is null ? null : MapearAperturaDto(estadoCaja.UltimaApertura),
                UltimoCorte = estadoCaja.UltimoCorteArqueo is null ? null : MapearCorteDto(estadoCaja.UltimoCorteArqueo),
                FondoInicialEfectivoSoles = estadoCaja.FondoInicialEfectivoSoles,
                EfectivoEsperadoCajaSoles = efectivoCaja,
                SaldoDigitalSoles = analisis.SaldoDigitalSoles,
                SaldoTotalCajaSoles = decimal.Round(efectivoCaja + analisis.SaldoDigitalSoles, 2),
                Aperturas = aperturas.Select(MapearAperturaDto).ToList()
            });
        }

        public async Task<ResultadoOperacionTesoreria<AperturaCajaTesoreriaDto>> AbrirCajaAsync(
            int eventoId,
            PeticionAbrirCajaTesoreriaDto peticion,
            UsuarioSistema usuario)
        {
            var fondoInicial = peticion.FondoInicialEfectivoSoles;
            if (fondoInicial < 0m || fondoInicial > MontoMaximoPermitido || fondoInicial != decimal.Round(fondoInicial, 2))
            {
                return ResultadoOperacionTesoreria<AperturaCajaTesoreriaDto>.Error(
                    StatusCodes.Status400BadRequest,
                    "El fondo inicial en efectivo debe estar entre S/ 0.00 y S/ 1,000,000.00 con un máximo de dos decimales.");
            }

            var observaciones = string.IsNullOrWhiteSpace(peticion.Observaciones)
                ? null
                : peticion.Observaciones.Trim();
            if (observaciones is not null && observaciones.Length > 300)
            {
                return ResultadoOperacionTesoreria<AperturaCajaTesoreriaDto>.Error(
                    StatusCodes.Status400BadRequest,
                    "Las observaciones de apertura no pueden superar 300 caracteres.");
            }

            var claveIdempotencia = NormalizarClaveIdempotencia(peticion.ClaveIdempotencia, out var errorClave);
            if (errorClave is not null)
            {
                return ResultadoOperacionTesoreria<AperturaCajaTesoreriaDto>.Error(
                    StatusCodes.Status400BadRequest,
                    errorClave);
            }

            if (claveIdempotencia is not null)
            {
                var existente = await _context.AperturasCajaTesoreria
                    .AsNoTracking()
                    .FirstOrDefaultAsync(a => a.EventoId == eventoId && a.ClaveIdempotencia == claveIdempotencia);
                if (existente is not null)
                {
                    return ResultadoOperacionTesoreria<AperturaCajaTesoreriaDto>.Ok(MapearAperturaDto(existente));
                }
            }

            var evento = await _context.EventosGallera
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == eventoId);
            if (evento is null)
            {
                return ResultadoOperacionTesoreria<AperturaCajaTesoreriaDto>.Error(
                    StatusCodes.Status404NotFound,
                    "El evento no fue encontrado.");
            }

            if (evento.Estado == EstadoEvento.Finalizado)
            {
                return ResultadoOperacionTesoreria<AperturaCajaTesoreriaDto>.Error(
                    StatusCodes.Status400BadRequest,
                    "No se puede abrir caja en un evento finalizado.");
            }

            var ahora = DateTimeOffset.UtcNow;
            var rolEtiqueta = JerarquiaRoles.ObtenerEtiquetaRol(usuario.Rol);
            AperturaCajaTesoreria nuevaApertura;

            await using var transaccion = await _context.Database.BeginTransactionAsync();
            try
            {
                if (!await BloquearEventoParaSaldoAsync(eventoId))
                {
                    await transaccion.RollbackAsync();
                    return ResultadoOperacionTesoreria<AperturaCajaTesoreriaDto>.Error(
                        StatusCodes.Status404NotFound,
                        "El evento no fue encontrado.");
                }

                if (claveIdempotencia is not null)
                {
                    var existenteEnBloqueo = await _context.AperturasCajaTesoreria
                        .AsNoTracking()
                        .FirstOrDefaultAsync(a => a.EventoId == eventoId && a.ClaveIdempotencia == claveIdempotencia);
                    if (existenteEnBloqueo is not null)
                    {
                        await transaccion.RollbackAsync();
                        return ResultadoOperacionTesoreria<AperturaCajaTesoreriaDto>.Ok(MapearAperturaDto(existenteEnBloqueo));
                    }
                }

                var aperturas = await _context.AperturasCajaTesoreria
                    .AsNoTracking()
                    .Where(a => a.EventoId == eventoId)
                    .ToListAsync();
                var cortes = await _context.CortesCajaTesoreria
                    .AsNoTracking()
                    .Where(c => c.EventoId == eventoId)
                    .ToListAsync();

                var estadoCaja = MotorCalculoTesoreria.CalcularEstadoCaja(aperturas, cortes);
                if (estadoCaja.Estado == EstadoCajaTesoreria.Abierta)
                {
                    await transaccion.RollbackAsync();
                    return ResultadoOperacionTesoreria<AperturaCajaTesoreriaDto>.Error(
                        StatusCodes.Status409Conflict,
                        "Ya existe una caja abierta en este evento. Realice un corte de cierre antes de abrir una nueva caja.");
                }

                nuevaApertura = new AperturaCajaTesoreria
                {
                    EmpresaId = evento.EmpresaId,
                    EventoId = eventoId,
                    FondoInicialEfectivoSoles = decimal.Round(fondoInicial, 2),
                    Observaciones = observaciones,
                    UsuarioResponsableId = usuario.Id,
                    NombreUsuarioResponsable = TruncarTexto(usuario.NombreUsuario, 50),
                    NombreCompletoResponsable = TruncarTexto(usuario.NombreCompleto, 120),
                    RolResponsable = TruncarTexto(rolEtiqueta, 40),
                    FechaApertura = ahora,
                    ClaveIdempotencia = claveIdempotencia
                };

                _context.AperturasCajaTesoreria.Add(nuevaApertura);
                await _context.SaveChangesAsync();

                var detalle = $"Apertura de caja #{nuevaApertura.Id} con fondo inicial de {FormatearSoles(nuevaApertura.FondoInicialEfectivoSoles)}."
                    + (observaciones is null ? string.Empty : $" Obs.: {observaciones}");

                _context.BitacoraTesoreria.Add(CrearBitacora(
                    eventoId,
                    nuevaApertura.Id,
                    AccionesBitacoraTesoreria.AperturaCaja,
                    "AperturaCajaTesoreria",
                    nuevaApertura.Id,
                    null,
                    nuevaApertura.FondoInicialEfectivoSoles,
                    "Efectivo",
                    detalle,
                    usuario,
                    ahora));

                await _context.SaveChangesAsync();
                await transaccion.CommitAsync();
            }
            catch (DbUpdateException)
            {
                await transaccion.RollbackAsync();
                _context.ChangeTracker.Clear();
                if (claveIdempotencia is not null)
                {
                    var existente = await _context.AperturasCajaTesoreria
                        .AsNoTracking()
                        .FirstOrDefaultAsync(a => a.EventoId == eventoId && a.ClaveIdempotencia == claveIdempotencia);
                    if (existente is not null)
                    {
                        return ResultadoOperacionTesoreria<AperturaCajaTesoreriaDto>.Ok(MapearAperturaDto(existente));
                    }
                }

                return ResultadoOperacionTesoreria<AperturaCajaTesoreriaDto>.Error(
                    StatusCodes.Status409Conflict,
                    "Conflicto de concurrencia al abrir la caja. Actualice la vista e intente nuevamente.");
            }
            catch
            {
                await transaccion.RollbackAsync();
                throw;
            }

            return ResultadoOperacionTesoreria<AperturaCajaTesoreriaDto>.Ok(
                MapearAperturaDto(nuevaApertura),
                StatusCodes.Status201Created);
        }

        public async Task<ResultadoOperacionTesoreria<ResumenTesoreriaDto>> ObtenerResumenMovimientosAsync(int eventoId)
        {
            var evento = await _context.EventosGallera
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == eventoId);

            if (evento is null)
            {
                return ResultadoOperacionTesoreria<ResumenTesoreriaDto>.Error(
                    StatusCodes.Status404NotFound,
                    "El evento no fue encontrado.");
            }

            var movimientos = await _context.MovimientosTesoreria
                .AsNoTracking()
                .Where(m => m.EventoId == eventoId)
                .OrderByDescending(m => m.FechaRegistro)
                .ThenByDescending(m => m.Id)
                .ToListAsync();

            var aperturas = await _context.AperturasCajaTesoreria
                .AsNoTracking()
                .Where(a => a.EventoId == eventoId)
                .ToListAsync();

            var cortes = await _context.CortesCajaTesoreria
                .AsNoTracking()
                .Where(c => c.EventoId == eventoId)
                .ToListAsync();

            var analisis = MotorCalculoTesoreria.AnalizarMovimientos(movimientos);
            var estadoCaja = MotorCalculoTesoreria.CalcularEstadoCaja(aperturas, cortes);
            var previa = MotorCalculoTesoreria.CalcularPreviaCorte(aperturas, cortes, movimientos);
            var estadoEfectivo = evento.Estado == EstadoEvento.Finalizado
                ? EstadoCajaTesoreria.Cerrada
                : estadoCaja.Estado;
            var efectivoCaja = previa.EfectivoEsperadoSoles;

            var ventasTaquilla = await _context.VentasTaquilla
                .AsNoTracking()
                .Where(v => v.EventoId == eventoId)
                .ToListAsync();

            var recaudacionTaquilla = ventasTaquilla.Count > 0
                ? ventasTaquilla.Sum(v => v.TotalSoles)
                : evento.CantidadEntradasVendidas * evento.PrecioEntradaTaquillaSoles;

            var comisionPendiente = await CalcularComisionPendienteAsync(eventoId, analisis);

            return ResultadoOperacionTesoreria<ResumenTesoreriaDto>.Ok(new ResumenTesoreriaDto
            {
                EventoId = eventoId,
                EstadoCaja = estadoEfectivo,
                AperturaActiva = estadoCaja.AperturaActiva is null ? null : MapearAperturaDto(estadoCaja.AperturaActiva),
                FondoInicialEfectivoSoles = estadoCaja.FondoInicialEfectivoSoles,
                TotalIngresosSoles = analisis.TotalIngresosVigentesSoles,
                TotalIngresosPropiosCajaSoles = analisis.TotalIngresosPropiosCajaSoles,
                TotalEgresosSoles = analisis.TotalEgresosVigentesSoles,
                SaldoDisponibleSoles = analisis.SaldoDisponibleSoles,
                EfectivoEsperadoCajaSoles = efectivoCaja,
                IngresosEfectivoVigentesSoles = analisis.IngresosEfectivoVigentesSoles,
                EgresosEfectivoVigentesSoles = analisis.EgresosEfectivoVigentesSoles,
                SaldoDigitalSoles = analisis.SaldoDigitalSoles,
                TotalAnuladoSoles = analisis.TotalAnuladoSoles,
                TotalReemplazadoSoles = analisis.TotalReemplazadoSoles,
                CantidadVigentes = analisis.CantidadVigentes,
                CantidadAnulados = analisis.CantidadAnulados,
                CantidadCorregidos = analisis.CantidadCorregidos,
                TotalRecaudadoTaquillaSoles = decimal.Round(recaudacionTaquilla, 2),
                TotalComisionApuestasConciliadaSoles = analisis.TotalComisionApuestasConciliadaSoles,
                TotalComisionApuestasPendienteSoles = comisionPendiente,
                DesglosePorMetodo = analisis.DesglosePorMetodo.Select(MapearDesgloseMetodoDto).ToList(),
                DesglosePorCategoria = analisis.DesglosePorCategoria.Select(MapearDesgloseCategoriaDto).ToList(),
                Movimientos = analisis.Movimientos.Select(MapearMovimientoDto).ToList()
            });
        }

        public async Task<ResultadoOperacionTesoreria<MovimientoTesoreriaDto>> RegistrarMovimientoAsync(
            int eventoId,
            PeticionRegistrarMovimientoTesoreriaDto peticion,
            UsuarioSistema usuario)
        {
            var errorValidacion = ValidarDatosMovimiento(
                peticion.Tipo,
                peticion.Categoria,
                peticion.Concepto,
                peticion.MontoSoles,
                peticion.MetodoPago,
                out var categoriaNormalizada,
                out var metodoNormalizado);

            if (errorValidacion is not null)
            {
                return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Error(
                    StatusCodes.Status400BadRequest,
                    errorValidacion);
            }

            var claveIdempotencia = NormalizarClaveIdempotencia(peticion.ClaveIdempotencia, out var errorClave);
            if (errorClave is not null)
            {
                return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Error(
                    StatusCodes.Status400BadRequest,
                    errorClave);
            }

            if (claveIdempotencia is not null)
            {
                var existente = await _context.MovimientosTesoreria
                    .AsNoTracking()
                    .FirstOrDefaultAsync(m => m.EventoId == eventoId && m.ClaveIdempotencia == claveIdempotencia);
                if (existente is not null)
                {
                    return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Ok(
                        await MapearMovimientoIndividualAsync(eventoId, existente.Id));
                }
            }

            var evento = await _context.EventosGallera
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == eventoId);
            if (evento is null)
            {
                return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Error(
                    StatusCodes.Status404NotFound,
                    "El evento no fue encontrado.");
            }

            if (evento.Estado == EstadoEvento.Finalizado)
            {
                return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Error(
                    StatusCodes.Status400BadRequest,
                    "No se pueden registrar movimientos en un evento finalizado.");
            }

            var ahora = DateTimeOffset.UtcNow;
            var monto = decimal.Round(peticion.MontoSoles, 2);
            var concepto = peticion.Concepto.Trim();
            var comprobante = string.IsNullOrWhiteSpace(peticion.NumeroComprobante)
                ? null
                : peticion.NumeroComprobante.Trim();
            var rolEtiqueta = JerarquiaRoles.ObtenerEtiquetaRol(usuario.Rol);

            MovimientoTesoreria movimiento;
            await using var transaccion = await _context.Database.BeginTransactionAsync();
            try
            {
                if (!await BloquearEventoParaSaldoAsync(eventoId))
                {
                    await transaccion.RollbackAsync();
                    return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Error(
                        StatusCodes.Status404NotFound,
                        "El evento no fue encontrado.");
                }

                var aperturasMovimiento = await _context.AperturasCajaTesoreria
                    .AsNoTracking()
                    .Where(a => a.EventoId == eventoId)
                    .ToListAsync();
                var cortesMovimiento = await _context.CortesCajaTesoreria
                    .AsNoTracking()
                    .Where(c => c.EventoId == eventoId)
                    .ToListAsync();
                var estadoCajaMovimiento = MotorCalculoTesoreria.CalcularEstadoCaja(aperturasMovimiento, cortesMovimiento);
                if (estadoCajaMovimiento.Estado != EstadoCajaTesoreria.Abierta || estadoCajaMovimiento.AperturaActiva is null)
                {
                    await transaccion.RollbackAsync();
                    return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Error(
                        StatusCodes.Status400BadRequest,
                        "Debe abrir la caja del evento antes de registrar movimientos en tesorería.");
                }

                if (peticion.Tipo == TipoMovimientoTesoreria.Egreso)
                {
                    var movimientosSaldo = await _context.MovimientosTesoreria
                        .AsNoTracking()
                        .Where(m => m.EventoId == eventoId)
                        .ToListAsync();
                    var analisisSaldo = MotorCalculoTesoreria.AnalizarMovimientos(movimientosSaldo);
                    var disponiblePropios = decimal.Round(
                        MotorCalculoTesoreria.CalcularSaldoDisponibleParaEgresos(analisisSaldo)
                        + estadoCajaMovimiento.AperturaActiva.FondoInicialEfectivoSoles,
                        2);

                    if (!MotorCalculoTesoreria.TieneSaldoSuficienteParaEgreso(disponiblePropios, monto))
                    {
                        await transaccion.RollbackAsync();
                        return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Error(
                            StatusCodes.Status400BadRequest,
                            $"Saldo insuficiente en caja propia para registrar este egreso (disponible: {FormatearSoles(disponiblePropios)}).");
                    }
                }

                movimiento = new MovimientoTesoreria
                {
                    EventoId = eventoId,
                    Tipo = peticion.Tipo,
                    Naturaleza = NaturalezaMovimientoTesoreria.RegistroOriginal,
                    MovimientoOrigenId = null,
                    AperturaCajaId = estadoCajaMovimiento.AperturaActiva.Id,
                    Categoria = categoriaNormalizada,
                    Concepto = concepto,
                    MontoSoles = monto,
                    MetodoPago = metodoNormalizado,
                    NumeroComprobante = comprobante,
                    UsuarioResponsableId = usuario.Id,
                    NombreUsuarioResponsable = TruncarTexto(usuario.NombreCompleto, 100),
                    RolResponsable = rolEtiqueta,
                    FechaRegistro = ahora,
                    ClaveIdempotencia = claveIdempotencia
                };

                _context.MovimientosTesoreria.Add(movimiento);
                await _context.SaveChangesAsync();

                var tipoTexto = peticion.Tipo == TipoMovimientoTesoreria.Ingreso ? "Ingreso" : "Egreso";
                var comprobanteTexto = comprobante is null ? string.Empty : $" | Comprobante: {comprobante}";
                var detalle = $"{tipoTexto} #{movimiento.Id} ({categoriaNormalizada}): {concepto} por {FormatearSoles(monto)} vía {metodoNormalizado}{comprobanteTexto}.";

                _context.BitacoraTesoreria.Add(CrearBitacora(
                    eventoId,
                    estadoCajaMovimiento.AperturaActiva.Id,
                    peticion.Tipo == TipoMovimientoTesoreria.Ingreso
                        ? AccionesBitacoraTesoreria.Ingreso
                        : AccionesBitacoraTesoreria.Egreso,
                    "MovimientoTesoreria",
                    movimiento.Id,
                    null,
                    monto,
                    metodoNormalizado,
                    detalle,
                    usuario,
                    ahora));

                await _context.SaveChangesAsync();
                await transaccion.CommitAsync();
            }
            catch (DbUpdateException) when (claveIdempotencia is not null)
            {
                await transaccion.RollbackAsync();
                _context.ChangeTracker.Clear();
                var existente = await _context.MovimientosTesoreria
                    .AsNoTracking()
                    .FirstOrDefaultAsync(m => m.EventoId == eventoId && m.ClaveIdempotencia == claveIdempotencia);
                if (existente is not null)
                {
                    return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Ok(
                        await MapearMovimientoIndividualAsync(eventoId, existente.Id));
                }
                throw;
            }
            catch
            {
                await transaccion.RollbackAsync();
                throw;
            }

            return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Ok(
                await MapearMovimientoIndividualAsync(eventoId, movimiento.Id),
                StatusCodes.Status201Created);
        }

        public async Task<ResultadoOperacionTesoreria<MovimientoTesoreriaDto>> AnularMovimientoAsync(
            int eventoId,
            int movimientoId,
            PeticionAnularMovimientoTesoreriaDto peticion,
            UsuarioSistema usuario)
        {
            var motivo = peticion.Motivo?.Trim() ?? string.Empty;
            if (motivo.Length < 10 || motivo.Length > 300)
            {
                return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Error(
                    StatusCodes.Status400BadRequest,
                    "El motivo de anulación debe tener entre 10 y 300 caracteres.");
            }

            var claveIdempotencia = NormalizarClaveIdempotencia(peticion.ClaveIdempotencia, out var errorClave);
            if (errorClave is not null)
            {
                return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Error(
                    StatusCodes.Status400BadRequest,
                    errorClave);
            }

            if (claveIdempotencia is not null)
            {
                var existente = await _context.MovimientosTesoreria
                    .AsNoTracking()
                    .FirstOrDefaultAsync(m => m.EventoId == eventoId && m.ClaveIdempotencia == claveIdempotencia);
                if (existente is not null)
                {
                    return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Ok(
                        await MapearMovimientoIndividualAsync(eventoId, existente.Id));
                }
            }

            var evento = await _context.EventosGallera
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == eventoId);
            if (evento is null)
            {
                return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Error(
                    StatusCodes.Status404NotFound,
                    "El evento no fue encontrado.");
            }

            if (evento.Estado == EstadoEvento.Finalizado)
            {
                return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Error(
                    StatusCodes.Status400BadRequest,
                    "No se pueden anular movimientos de un evento finalizado.");
            }

            var ahora = DateTimeOffset.UtcNow;
            var rolEtiqueta = JerarquiaRoles.ObtenerEtiquetaRol(usuario.Rol);

            MovimientoTesoreria asientoAnulacion;
            await using var transaccion = await _context.Database.BeginTransactionAsync();
            try
            {
                if (!await BloquearEventoParaSaldoAsync(eventoId))
                {
                    await transaccion.RollbackAsync();
                    return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Error(
                        StatusCodes.Status404NotFound,
                        "El evento no fue encontrado.");
                }

                var aperturasMovimiento = await _context.AperturasCajaTesoreria
                    .AsNoTracking()
                    .Where(a => a.EventoId == eventoId)
                    .ToListAsync();
                var cortesMovimiento = await _context.CortesCajaTesoreria
                    .AsNoTracking()
                    .Where(c => c.EventoId == eventoId)
                    .ToListAsync();
                var estadoCajaMovimiento = MotorCalculoTesoreria.CalcularEstadoCaja(aperturasMovimiento, cortesMovimiento);
                if (estadoCajaMovimiento.Estado != EstadoCajaTesoreria.Abierta || estadoCajaMovimiento.AperturaActiva is null)
                {
                    await transaccion.RollbackAsync();
                    return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Error(
                        StatusCodes.Status400BadRequest,
                        "Debe abrir la caja del evento antes de registrar movimientos en tesorería.");
                }

                var movimientosEvento = await _context.MovimientosTesoreria
                    .AsNoTracking()
                    .Where(m => m.EventoId == eventoId)
                    .ToListAsync();

                var analisis = MotorCalculoTesoreria.AnalizarMovimientos(movimientosEvento);
                if (!analisis.PorId.TryGetValue(movimientoId, out var objetivo))
                {
                    await transaccion.RollbackAsync();
                    return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Error(
                        StatusCodes.Status404NotFound,
                        "El movimiento no fue encontrado.");
                }

                var errorAjuste = MotorCalculoTesoreria.ValidarPuedeAjustarMovimiento(objetivo);
                if (errorAjuste is not null)
                {
                    await transaccion.RollbackAsync();
                    return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Error(
                        StatusCodes.Status400BadRequest,
                        errorAjuste);
                }

                var original = objetivo.Movimiento;

                if (original.Tipo == TipoMovimientoTesoreria.Ingreso)
                {
                    var disponiblePropios = decimal.Round(
                        MotorCalculoTesoreria.CalcularSaldoDisponibleParaEgresos(analisis)
                        + estadoCajaMovimiento.AperturaActiva.FondoInicialEfectivoSoles,
                        2);
                    if (!MotorCalculoTesoreria.TieneSaldoSuficienteParaEgreso(disponiblePropios, original.MontoSoles))
                    {
                        await transaccion.RollbackAsync();
                        return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Error(
                            StatusCodes.Status400BadRequest,
                            $"No es posible anular este ingreso porque parte de ese saldo ya fue utilizado en egresos vigentes (disponible actual: {FormatearSoles(disponiblePropios)}).");
                    }
                }

                // Se agrega un nuevo asiento de anulación enlazado al original; el original jamás se sobrescribe.
                asientoAnulacion = new MovimientoTesoreria
                {
                    EventoId = eventoId,
                    Tipo = original.Tipo,
                    Naturaleza = NaturalezaMovimientoTesoreria.Anulacion,
                    MovimientoOrigenId = original.Id,
                    AperturaCajaId = original.AperturaCajaId,
                    Categoria = original.Categoria,
                    Concepto = $"Anulación de movimiento #{original.Id}: {original.Concepto}"[..Math.Min(200, $"Anulación de movimiento #{original.Id}: {original.Concepto}".Length)],
                    MontoSoles = original.MontoSoles,
                    MetodoPago = original.MetodoPago,
                    NumeroComprobante = original.NumeroComprobante,
                    UsuarioResponsableId = usuario.Id,
                    NombreUsuarioResponsable = TruncarTexto(usuario.NombreCompleto, 100),
                    RolResponsable = rolEtiqueta,
                    FechaRegistro = ahora,
                    ClaveIdempotencia = claveIdempotencia,
                    MotivoAjuste = motivo
                };

                _context.MovimientosTesoreria.Add(asientoAnulacion);
                await _context.SaveChangesAsync();

                var detalle = $"Anulación #{asientoAnulacion.Id} del movimiento original #{original.Id} ({original.Tipo}, {FormatearSoles(original.MontoSoles)}, {original.MetodoPago}). Motivo: {motivo}";

                _context.BitacoraTesoreria.Add(CrearBitacora(
                    eventoId,
                    original.AperturaCajaId,
                    AccionesBitacoraTesoreria.AnulacionMovimiento,
                    "MovimientoTesoreria",
                    asientoAnulacion.Id,
                    original.Id,
                    original.MontoSoles,
                    original.MetodoPago,
                    detalle,
                    usuario,
                    ahora));

                await _context.SaveChangesAsync();
                await transaccion.CommitAsync();
            }
            catch (DbUpdateException)
            {
                await transaccion.RollbackAsync();
                _context.ChangeTracker.Clear();
                if (claveIdempotencia is not null)
                {
                    var existente = await _context.MovimientosTesoreria
                        .AsNoTracking()
                        .FirstOrDefaultAsync(m => m.EventoId == eventoId && m.ClaveIdempotencia == claveIdempotencia);
                    if (existente is not null)
                    {
                        return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Ok(
                            await MapearMovimientoIndividualAsync(eventoId, existente.Id));
                    }
                }

                return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Error(
                    StatusCodes.Status409Conflict,
                    "Este movimiento ya recibió una anulación o corrección simultánea. Actualice la vista.");
            }
            catch
            {
                await transaccion.RollbackAsync();
                throw;
            }

            return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Ok(
                await MapearMovimientoIndividualAsync(eventoId, asientoAnulacion.Id),
                StatusCodes.Status201Created);
        }

        public async Task<ResultadoOperacionTesoreria<MovimientoTesoreriaDto>> CorregirMovimientoAsync(
            int eventoId,
            int movimientoId,
            PeticionCorregirMovimientoTesoreriaDto peticion,
            UsuarioSistema usuario)
        {
            var motivo = peticion.Motivo?.Trim() ?? string.Empty;
            if (motivo.Length < 10 || motivo.Length > 300)
            {
                return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Error(
                    StatusCodes.Status400BadRequest,
                    "El motivo de la corrección debe tener entre 10 y 300 caracteres.");
            }

            var errorValidacion = ValidarDatosMovimiento(
                peticion.Tipo,
                peticion.Categoria,
                peticion.Concepto,
                peticion.MontoSoles,
                peticion.MetodoPago,
                out var categoriaNormalizada,
                out var metodoNormalizado);

            if (errorValidacion is not null)
            {
                return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Error(
                    StatusCodes.Status400BadRequest,
                    errorValidacion);
            }

            var claveIdempotencia = NormalizarClaveIdempotencia(peticion.ClaveIdempotencia, out var errorClave);
            if (errorClave is not null)
            {
                return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Error(
                    StatusCodes.Status400BadRequest,
                    errorClave);
            }

            if (claveIdempotencia is not null)
            {
                var existente = await _context.MovimientosTesoreria
                    .AsNoTracking()
                    .FirstOrDefaultAsync(m => m.EventoId == eventoId && m.ClaveIdempotencia == claveIdempotencia);
                if (existente is not null)
                {
                    return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Ok(
                        await MapearMovimientoIndividualAsync(eventoId, existente.Id));
                }
            }

            var evento = await _context.EventosGallera
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == eventoId);
            if (evento is null)
            {
                return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Error(
                    StatusCodes.Status404NotFound,
                    "El evento no fue encontrado.");
            }

            if (evento.Estado == EstadoEvento.Finalizado)
            {
                return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Error(
                    StatusCodes.Status400BadRequest,
                    "No se pueden corregir movimientos de un evento finalizado.");
            }

            var montoNuevo = decimal.Round(peticion.MontoSoles, 2);
            var conceptoNuevo = peticion.Concepto.Trim();
            var comprobanteNuevo = string.IsNullOrWhiteSpace(peticion.NumeroComprobante)
                ? null
                : peticion.NumeroComprobante.Trim();
            var ahora = DateTimeOffset.UtcNow;
            var rolEtiqueta = JerarquiaRoles.ObtenerEtiquetaRol(usuario.Rol);

            MovimientoTesoreria asientoCorreccion;
            await using var transaccion = await _context.Database.BeginTransactionAsync();
            try
            {
                if (!await BloquearEventoParaSaldoAsync(eventoId))
                {
                    await transaccion.RollbackAsync();
                    return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Error(
                        StatusCodes.Status404NotFound,
                        "El evento no fue encontrado.");
                }

                var aperturasMovimiento = await _context.AperturasCajaTesoreria
                    .AsNoTracking()
                    .Where(a => a.EventoId == eventoId)
                    .ToListAsync();
                var cortesMovimiento = await _context.CortesCajaTesoreria
                    .AsNoTracking()
                    .Where(c => c.EventoId == eventoId)
                    .ToListAsync();
                var estadoCajaMovimiento = MotorCalculoTesoreria.CalcularEstadoCaja(aperturasMovimiento, cortesMovimiento);
                if (estadoCajaMovimiento.Estado != EstadoCajaTesoreria.Abierta || estadoCajaMovimiento.AperturaActiva is null)
                {
                    await transaccion.RollbackAsync();
                    return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Error(
                        StatusCodes.Status400BadRequest,
                        "Debe abrir la caja del evento antes de registrar movimientos en tesorería.");
                }

                var movimientosEvento = await _context.MovimientosTesoreria
                    .AsNoTracking()
                    .Where(m => m.EventoId == eventoId)
                    .ToListAsync();

                var analisis = MotorCalculoTesoreria.AnalizarMovimientos(movimientosEvento);
                if (!analisis.PorId.TryGetValue(movimientoId, out var objetivo))
                {
                    await transaccion.RollbackAsync();
                    return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Error(
                        StatusCodes.Status404NotFound,
                        "El movimiento no fue encontrado.");
                }

                var errorAjuste = MotorCalculoTesoreria.ValidarPuedeAjustarMovimiento(objetivo);
                if (errorAjuste is not null)
                {
                    await transaccion.RollbackAsync();
                    return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Error(
                        StatusCodes.Status400BadRequest,
                        errorAjuste);
                }

                var original = objetivo.Movimiento;
                var sinCambios = original.Tipo == peticion.Tipo
                    && string.Equals(original.Categoria, categoriaNormalizada, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(original.Concepto, conceptoNuevo, StringComparison.Ordinal)
                    && original.MontoSoles == montoNuevo
                    && string.Equals(original.MetodoPago, metodoNormalizado, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(original.NumeroComprobante ?? string.Empty, comprobanteNuevo ?? string.Empty, StringComparison.Ordinal);

                if (sinCambios)
                {
                    await transaccion.RollbackAsync();
                    return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Error(
                        StatusCodes.Status400BadRequest,
                        "Modifique al menos un dato respecto al movimiento original para registrar una corrección.");
                }

                var disponiblePropios = decimal.Round(
                    MotorCalculoTesoreria.CalcularSaldoDisponibleParaEgresos(analisis)
                    + estadoCajaMovimiento.AperturaActiva.FondoInicialEfectivoSoles,
                    2);
                var impactoOriginal = original.Tipo == TipoMovimientoTesoreria.Ingreso
                    ? original.MontoSoles
                    : -original.MontoSoles;
                var impactoNuevo = peticion.Tipo == TipoMovimientoTesoreria.Ingreso
                    ? montoNuevo
                    : -montoNuevo;
                var saldoResultante = decimal.Round(disponiblePropios - impactoOriginal + impactoNuevo, 2);
                if (saldoResultante < 0m)
                {
                    await transaccion.RollbackAsync();
                    return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Error(
                        StatusCodes.Status400BadRequest,
                        $"La corrección dejaría el saldo disponible de caja propia en negativo ({FormatearSoles(saldoResultante)}).");
                }

                asientoCorreccion = new MovimientoTesoreria
                {
                    EventoId = eventoId,
                    Tipo = peticion.Tipo,
                    Naturaleza = NaturalezaMovimientoTesoreria.Correccion,
                    MovimientoOrigenId = original.Id,
                    AperturaCajaId = original.AperturaCajaId ?? estadoCajaMovimiento.AperturaActiva.Id,
                    Categoria = categoriaNormalizada,
                    Concepto = conceptoNuevo,
                    MontoSoles = montoNuevo,
                    MetodoPago = metodoNormalizado,
                    NumeroComprobante = comprobanteNuevo,
                    UsuarioResponsableId = usuario.Id,
                    NombreUsuarioResponsable = TruncarTexto(usuario.NombreCompleto, 100),
                    RolResponsable = rolEtiqueta,
                    FechaRegistro = ahora,
                    ClaveIdempotencia = claveIdempotencia,
                    MotivoAjuste = motivo
                };

                _context.MovimientosTesoreria.Add(asientoCorreccion);
                await _context.SaveChangesAsync();

                var detalle = $"Corrección #{asientoCorreccion.Id} sobre #{original.Id}: antes [{original.Tipo}, {FormatearSoles(original.MontoSoles)}, {original.MetodoPago}, {original.Categoria}] -> nuevo [{peticion.Tipo}, {FormatearSoles(montoNuevo)}, {metodoNormalizado}, {categoriaNormalizada}]. Motivo: {motivo}";

                _context.BitacoraTesoreria.Add(CrearBitacora(
                    eventoId,
                    original.AperturaCajaId,
                    AccionesBitacoraTesoreria.CorreccionMovimiento,
                    "MovimientoTesoreria",
                    asientoCorreccion.Id,
                    original.Id,
                    montoNuevo,
                    metodoNormalizado,
                    detalle,
                    usuario,
                    ahora));

                await _context.SaveChangesAsync();
                await transaccion.CommitAsync();
            }
            catch (DbUpdateException)
            {
                await transaccion.RollbackAsync();
                _context.ChangeTracker.Clear();
                if (claveIdempotencia is not null)
                {
                    var existente = await _context.MovimientosTesoreria
                        .AsNoTracking()
                        .FirstOrDefaultAsync(m => m.EventoId == eventoId && m.ClaveIdempotencia == claveIdempotencia);
                    if (existente is not null)
                    {
                        return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Ok(
                            await MapearMovimientoIndividualAsync(eventoId, existente.Id));
                    }
                }

                return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Error(
                    StatusCodes.Status409Conflict,
                    "Este movimiento ya recibió una corrección o anulación simultánea. Actualice la vista.");
            }
            catch
            {
                await transaccion.RollbackAsync();
                throw;
            }

            return ResultadoOperacionTesoreria<MovimientoTesoreriaDto>.Ok(
                await MapearMovimientoIndividualAsync(eventoId, asientoCorreccion.Id),
                StatusCodes.Status201Created);
        }

        public async Task<ResultadoOperacionTesoreria<List<CorteCajaTesoreriaDto>>> ObtenerCortesAsync(int eventoId)
        {
            var eventoExiste = await _context.EventosGallera
                .AsNoTracking()
                .AnyAsync(e => e.Id == eventoId);

            if (!eventoExiste)
            {
                return ResultadoOperacionTesoreria<List<CorteCajaTesoreriaDto>>.Error(
                    StatusCodes.Status404NotFound,
                    "El evento no fue encontrado.");
            }

            var cortes = await _context.CortesCajaTesoreria
                .AsNoTracking()
                .Where(c => c.EventoId == eventoId)
                .OrderByDescending(c => c.FechaCorte)
                .ThenByDescending(c => c.Id)
                .ToListAsync();

            return ResultadoOperacionTesoreria<List<CorteCajaTesoreriaDto>>.Ok(
                cortes.Select(MapearCorteDto).ToList());
        }

        public async Task<ResultadoOperacionTesoreria<PreviaCorteCajaDto>> ObtenerPreviaCorteAsync(int eventoId)
        {
            var evento = await _context.EventosGallera
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == eventoId);

            if (evento is null)
            {
                return ResultadoOperacionTesoreria<PreviaCorteCajaDto>.Error(
                    StatusCodes.Status404NotFound,
                    "El evento no fue encontrado.");
            }

            var aperturas = await _context.AperturasCajaTesoreria
                .AsNoTracking()
                .Where(a => a.EventoId == eventoId)
                .ToListAsync();

            var cortes = await _context.CortesCajaTesoreria
                .AsNoTracking()
                .Where(c => c.EventoId == eventoId)
                .ToListAsync();

            var movimientos = await _context.MovimientosTesoreria
                .AsNoTracking()
                .Where(m => m.EventoId == eventoId)
                .ToListAsync();

            var estadoCaja = MotorCalculoTesoreria.CalcularEstadoCaja(aperturas, cortes);
            var previa = MotorCalculoTesoreria.CalcularPreviaCorte(aperturas, cortes, movimientos);
            var estadoEfectivo = evento.Estado == EstadoEvento.Finalizado
                ? EstadoCajaTesoreria.Cerrada
                : estadoCaja.Estado;

            return ResultadoOperacionTesoreria<PreviaCorteCajaDto>.Ok(new PreviaCorteCajaDto
            {
                EventoId = eventoId,
                EstadoCaja = estadoEfectivo,
                AperturaCajaId = previa.AperturaCajaId,
                FechaInicioPeriodo = previa.FechaInicioPeriodo,
                SaldoInicialEfectivoSoles = previa.SaldoInicialEfectivoSoles,
                IngresosEfectivoPeriodoSoles = previa.IngresosEfectivoPeriodoSoles,
                EgresosEfectivoPeriodoSoles = previa.EgresosEfectivoPeriodoSoles,
                EfectivoEsperadoSoles = previa.EfectivoEsperadoSoles,
                TotalDigitalPeriodoSoles = previa.TotalDigitalPeriodoSoles,
                CantidadMovimientosPeriodo = previa.CantidadMovimientosPeriodo,
                DesglosePorMetodoPeriodo = previa.DesglosePorMetodoPeriodo.Select(MapearDesgloseMetodoDto).ToList()
            });
        }

        public async Task<ResultadoOperacionTesoreria<CorteCajaTesoreriaDto>> RegistrarCorteAsync(
            int eventoId,
            PeticionRegistrarCorteCajaDto peticion,
            UsuarioSistema usuario)
        {
            if (peticion.TipoCorte != TipoCorteCajaTesoreria.Parcial
                && peticion.TipoCorte != TipoCorteCajaTesoreria.Cierre)
            {
                return ResultadoOperacionTesoreria<CorteCajaTesoreriaDto>.Error(
                    StatusCodes.Status400BadRequest,
                    "El tipo de corte debe ser Parcial o Cierre.");
            }

            if (peticion.EfectivoContadoSoles < 0m || peticion.EfectivoContadoSoles > MontoMaximoPermitido)
            {
                return ResultadoOperacionTesoreria<CorteCajaTesoreriaDto>.Error(
                    StatusCodes.Status400BadRequest,
                    "El efectivo contado debe estar dentro del rango admitido.");
            }

            if (peticion.EfectivoContadoSoles != decimal.Round(peticion.EfectivoContadoSoles, 2))
            {
                return ResultadoOperacionTesoreria<CorteCajaTesoreriaDto>.Error(
                    StatusCodes.Status400BadRequest,
                    "El efectivo contado debe expresarse con un máximo de dos decimales.");
            }

            var claveIdempotencia = NormalizarClaveIdempotencia(peticion.ClaveIdempotencia, out var errorClave);
            if (errorClave is not null)
            {
                return ResultadoOperacionTesoreria<CorteCajaTesoreriaDto>.Error(
                    StatusCodes.Status400BadRequest,
                    errorClave);
            }

            if (claveIdempotencia is not null)
            {
                var existente = await _context.CortesCajaTesoreria
                    .AsNoTracking()
                    .FirstOrDefaultAsync(c => c.EventoId == eventoId && c.ClaveIdempotencia == claveIdempotencia);
                if (existente is not null)
                {
                    return ResultadoOperacionTesoreria<CorteCajaTesoreriaDto>.Ok(MapearCorteDto(existente));
                }
            }

            var errorDenominaciones = ValidarYSerializarDenominaciones(
                peticion.DesgloseDenominaciones,
                out var denominacionesJson);
            if (errorDenominaciones is not null)
            {
                return ResultadoOperacionTesoreria<CorteCajaTesoreriaDto>.Error(
                    StatusCodes.Status400BadRequest,
                    errorDenominaciones);
            }

            var evento = await _context.EventosGallera
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == eventoId);
            if (evento is null)
            {
                return ResultadoOperacionTesoreria<CorteCajaTesoreriaDto>.Error(
                    StatusCodes.Status404NotFound,
                    "El evento no fue encontrado.");
            }

            if (evento.Estado == EstadoEvento.Finalizado)
            {
                return ResultadoOperacionTesoreria<CorteCajaTesoreriaDto>.Error(
                    StatusCodes.Status400BadRequest,
                    "No se pueden registrar cortes de caja en un evento finalizado.");
            }

            var efectivoContado = decimal.Round(peticion.EfectivoContadoSoles, 2);
            var observaciones = string.IsNullOrWhiteSpace(peticion.Observaciones)
                ? null
                : peticion.Observaciones.Trim();
            var ahora = DateTimeOffset.UtcNow;
            var rolEtiqueta = JerarquiaRoles.ObtenerEtiquetaRol(usuario.Rol);

            CorteCajaTesoreria corte;
            await using var transaccion = await _context.Database.BeginTransactionAsync();
            try
            {
                if (!await BloquearEventoParaSaldoAsync(eventoId))
                {
                    await transaccion.RollbackAsync();
                    return ResultadoOperacionTesoreria<CorteCajaTesoreriaDto>.Error(
                        StatusCodes.Status404NotFound,
                        "El evento no fue encontrado.");
                }

                var aperturas = await _context.AperturasCajaTesoreria
                    .AsNoTracking()
                    .Where(a => a.EventoId == eventoId)
                    .ToListAsync();

                var cortes = await _context.CortesCajaTesoreria
                    .AsNoTracking()
                    .Where(c => c.EventoId == eventoId)
                    .ToListAsync();

                var movimientos = await _context.MovimientosTesoreria
                    .AsNoTracking()
                    .Where(m => m.EventoId == eventoId)
                    .ToListAsync();

                var estadoCaja = MotorCalculoTesoreria.CalcularEstadoCaja(aperturas, cortes);
                if (estadoCaja.Estado != EstadoCajaTesoreria.Abierta || estadoCaja.AperturaActiva is null)
                {
                    await transaccion.RollbackAsync();
                    return ResultadoOperacionTesoreria<CorteCajaTesoreriaDto>.Error(
                        StatusCodes.Status400BadRequest,
                        "Debe existir una caja abierta antes de registrar un corte.");
                }

                var previa = MotorCalculoTesoreria.CalcularPreviaCorte(aperturas, cortes, movimientos);
                var diferencia = decimal.Round(efectivoContado - previa.EfectivoEsperadoSoles, 2);

                if (diferencia != 0m && (observaciones is null || observaciones.Length < 5))
                {
                    await transaccion.RollbackAsync();
                    return ResultadoOperacionTesoreria<CorteCajaTesoreriaDto>.Error(
                        StatusCodes.Status400BadRequest,
                        "Cuando existe sobrante o faltante en el arqueo debe registrar una observación explicativa (mínimo 5 caracteres).");
                }

                var desgloseMetodosDto = previa.DesglosePorMetodoPeriodo.Select(MapearDesgloseMetodoDto).ToList();

                corte = new CorteCajaTesoreria
                {
                    EventoId = eventoId,
                    TipoCorte = peticion.TipoCorte,
                    AperturaCajaId = estadoCaja.AperturaActiva?.Id,
                    CorteOrigenId = null,
                    SaldoInicialSoles = previa.SaldoInicialEfectivoSoles,
                    IngresosEfectivoPeriodoSoles = previa.IngresosEfectivoPeriodoSoles,
                    EgresosEfectivoPeriodoSoles = previa.EgresosEfectivoPeriodoSoles,
                    SaldoSistemaSoles = previa.EfectivoEsperadoSoles,
                    EfectivoContadoSoles = efectivoContado,
                    DiferenciaSoles = diferencia,
                    TotalDigitalPeriodoSoles = previa.TotalDigitalPeriodoSoles,
                    CantidadMovimientosPeriodo = previa.CantidadMovimientosPeriodo,
                    DesgloseMetodosJson = JsonSerializer.Serialize(desgloseMetodosDto, OpcionesJson),
                    DesgloseDenominacionesJson = denominacionesJson,
                    Observaciones = observaciones,
                    UsuarioResponsableId = usuario.Id,
                    NombreUsuarioResponsable = TruncarTexto(usuario.NombreCompleto, 100),
                    RolResponsable = rolEtiqueta,
                    FechaCorte = ahora,
                    ClaveIdempotencia = claveIdempotencia
                };

                _context.CortesCajaTesoreria.Add(corte);
                await _context.SaveChangesAsync();

                var etiquetaTipo = peticion.TipoCorte == TipoCorteCajaTesoreria.Cierre
                    ? "Corte de cierre"
                    : "Corte parcial";
                var estadoDiferencia = diferencia == 0m
                    ? "Cuadra"
                    : diferencia > 0m
                        ? $"Sobrante de {FormatearSoles(diferencia)}"
                        : $"Faltante de {FormatearSoles(Math.Abs(diferencia))}";
                var notaTexto = observaciones is null ? string.Empty : $" | Observación: {observaciones}";
                var detalle = $"{etiquetaTipo} #{corte.Id}: esperado efectivo {FormatearSoles(previa.EfectivoEsperadoSoles)}, contado {FormatearSoles(efectivoContado)} ({estadoDiferencia}). Digital del periodo: {FormatearSoles(previa.TotalDigitalPeriodoSoles)}{notaTexto}.";

                _context.BitacoraTesoreria.Add(CrearBitacora(
                    eventoId,
                    estadoCaja.AperturaActiva?.Id,
                    peticion.TipoCorte == TipoCorteCajaTesoreria.Cierre
                        ? AccionesBitacoraTesoreria.CorteCierre
                        : AccionesBitacoraTesoreria.CorteParcial,
                    "CorteCajaTesoreria",
                    corte.Id,
                    null,
                    efectivoContado,
                    CatalogosTesoreria.MetodoEfectivo,
                    detalle,
                    usuario,
                    ahora));

                await _context.SaveChangesAsync();
                await transaccion.CommitAsync();
            }
            catch (DbUpdateException) when (claveIdempotencia is not null)
            {
                await transaccion.RollbackAsync();
                _context.ChangeTracker.Clear();
                var existente = await _context.CortesCajaTesoreria
                    .AsNoTracking()
                    .FirstOrDefaultAsync(c => c.EventoId == eventoId && c.ClaveIdempotencia == claveIdempotencia);
                if (existente is not null)
                {
                    return ResultadoOperacionTesoreria<CorteCajaTesoreriaDto>.Ok(MapearCorteDto(existente));
                }
                throw;
            }
            catch
            {
                await transaccion.RollbackAsync();
                throw;
            }

            return ResultadoOperacionTesoreria<CorteCajaTesoreriaDto>.Ok(
                MapearCorteDto(corte),
                StatusCodes.Status201Created);
        }

        public async Task<ResultadoOperacionTesoreria<CorteCajaTesoreriaDto>> RegistrarAclaracionCorteAsync(
            int eventoId,
            int corteId,
            PeticionAclararCorteCajaDto peticion,
            UsuarioSistema usuario)
        {
            var observaciones = peticion.Observaciones?.Trim() ?? string.Empty;
            if (observaciones.Length < 10 || observaciones.Length > 300)
            {
                return ResultadoOperacionTesoreria<CorteCajaTesoreriaDto>.Error(
                    StatusCodes.Status400BadRequest,
                    "La aclaración del corte debe tener entre 10 y 300 caracteres.");
            }

            if (peticion.EfectivoRecontadoSoles.HasValue)
            {
                var recontado = peticion.EfectivoRecontadoSoles.Value;
                if (recontado < 0m || recontado > MontoMaximoPermitido || recontado != decimal.Round(recontado, 2))
                {
                    return ResultadoOperacionTesoreria<CorteCajaTesoreriaDto>.Error(
                        StatusCodes.Status400BadRequest,
                        "El monto recontado debe ser mayor o igual a S/ 0.00 con un máximo de dos decimales.");
                }
            }

            var claveIdempotencia = NormalizarClaveIdempotencia(peticion.ClaveIdempotencia, out var errorClave);
            if (errorClave is not null)
            {
                return ResultadoOperacionTesoreria<CorteCajaTesoreriaDto>.Error(
                    StatusCodes.Status400BadRequest,
                    errorClave);
            }

            if (claveIdempotencia is not null)
            {
                var existente = await _context.CortesCajaTesoreria
                    .AsNoTracking()
                    .FirstOrDefaultAsync(c => c.EventoId == eventoId && c.ClaveIdempotencia == claveIdempotencia);
                if (existente is not null)
                {
                    return ResultadoOperacionTesoreria<CorteCajaTesoreriaDto>.Ok(MapearCorteDto(existente));
                }
            }

            var evento = await _context.EventosGallera
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == eventoId);
            if (evento is null)
            {
                return ResultadoOperacionTesoreria<CorteCajaTesoreriaDto>.Error(
                    StatusCodes.Status404NotFound,
                    "El evento no fue encontrado.");
            }

            if (evento.Estado == EstadoEvento.Finalizado)
            {
                return ResultadoOperacionTesoreria<CorteCajaTesoreriaDto>.Error(
                    StatusCodes.Status400BadRequest,
                    "No se pueden registrar aclaraciones en un evento finalizado.");
            }

            var corteOrigen = await _context.CortesCajaTesoreria
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == corteId && c.EventoId == eventoId);
            if (corteOrigen is null)
            {
                return ResultadoOperacionTesoreria<CorteCajaTesoreriaDto>.Error(
                    StatusCodes.Status404NotFound,
                    "El corte de caja indicado no fue encontrado.");
            }

            if (corteOrigen.TipoCorte == TipoCorteCajaTesoreria.Aclaracion)
            {
                return ResultadoOperacionTesoreria<CorteCajaTesoreriaDto>.Error(
                    StatusCodes.Status400BadRequest,
                    "La aclaración debe vincularse directamente al corte de caja original.");
            }

            var efectivoReferencia = peticion.EfectivoRecontadoSoles.HasValue
                ? decimal.Round(peticion.EfectivoRecontadoSoles.Value, 2)
                : corteOrigen.EfectivoContadoSoles;
            var diferenciaReferencia = decimal.Round(efectivoReferencia - corteOrigen.SaldoSistemaSoles, 2);
            var ahora = DateTimeOffset.UtcNow;
            var rolEtiqueta = JerarquiaRoles.ObtenerEtiquetaRol(usuario.Rol);

            var aclaracion = new CorteCajaTesoreria
            {
                EventoId = eventoId,
                TipoCorte = TipoCorteCajaTesoreria.Aclaracion,
                AperturaCajaId = corteOrigen.AperturaCajaId,
                CorteOrigenId = corteOrigen.Id,
                SaldoInicialSoles = corteOrigen.SaldoInicialSoles,
                IngresosEfectivoPeriodoSoles = corteOrigen.IngresosEfectivoPeriodoSoles,
                EgresosEfectivoPeriodoSoles = corteOrigen.EgresosEfectivoPeriodoSoles,
                SaldoSistemaSoles = corteOrigen.SaldoSistemaSoles,
                EfectivoContadoSoles = efectivoReferencia,
                DiferenciaSoles = diferenciaReferencia,
                TotalDigitalPeriodoSoles = corteOrigen.TotalDigitalPeriodoSoles,
                CantidadMovimientosPeriodo = corteOrigen.CantidadMovimientosPeriodo,
                Observaciones = observaciones,
                UsuarioResponsableId = usuario.Id,
                NombreUsuarioResponsable = usuario.NombreCompleto,
                RolResponsable = rolEtiqueta,
                FechaCorte = ahora,
                ClaveIdempotencia = claveIdempotencia
            };

            await using var transaccion = await _context.Database.BeginTransactionAsync();
            try
            {
                _context.CortesCajaTesoreria.Add(aclaracion);
                await _context.SaveChangesAsync();

                var reconteoTexto = peticion.EfectivoRecontadoSoles.HasValue
                    ? $" | Reconteo informado: {FormatearSoles(efectivoReferencia)}"
                    : string.Empty;
                var detalle = $"Aclaración #{aclaracion.Id} sobre corte #{corteOrigen.Id}{reconteoTexto}. Detalle: {observaciones}";

                _context.BitacoraTesoreria.Add(CrearBitacora(
                    eventoId,
                    corteOrigen.AperturaCajaId,
                    AccionesBitacoraTesoreria.AclaracionCorte,
                    "CorteCajaTesoreria",
                    aclaracion.Id,
                    corteOrigen.Id,
                    efectivoReferencia,
                    CatalogosTesoreria.MetodoEfectivo,
                    detalle,
                    usuario,
                    ahora));

                await _context.SaveChangesAsync();
                await transaccion.CommitAsync();
            }
            catch (DbUpdateException) when (claveIdempotencia is not null)
            {
                await transaccion.RollbackAsync();
                var existente = await _context.CortesCajaTesoreria
                    .AsNoTracking()
                    .FirstOrDefaultAsync(c => c.EventoId == eventoId && c.ClaveIdempotencia == claveIdempotencia);
                if (existente is not null)
                {
                    return ResultadoOperacionTesoreria<CorteCajaTesoreriaDto>.Ok(MapearCorteDto(existente));
                }
                throw;
            }
            catch
            {
                await transaccion.RollbackAsync();
                throw;
            }

            return ResultadoOperacionTesoreria<CorteCajaTesoreriaDto>.Ok(
                MapearCorteDto(aclaracion),
                StatusCodes.Status201Created);
        }

        public async Task<ResultadoOperacionTesoreria<TotalesSistemaLecturaDto>> ObtenerTotalesSistemaLecturaAsync(int eventoId)
        {
            var evento = await _context.EventosGallera
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == eventoId);

            if (evento is null)
            {
                return ResultadoOperacionTesoreria<TotalesSistemaLecturaDto>.Error(
                    StatusCodes.Status404NotFound,
                    "El evento no fue encontrado.");
            }

            // 1. Taquilla (solo lectura)
            var ventasTaquilla = await _context.VentasTaquilla
                .AsNoTracking()
                .Where(v => v.EventoId == eventoId)
                .ToListAsync();

            var totalBoletosAdulto = ventasTaquilla.Count > 0
                ? ventasTaquilla.Sum(v => v.CantidadBoletos)
                : evento.CantidadEntradasVendidas;
            var totalNinos = ventasTaquilla.Sum(v => v.CantidadNinos);
            var totalBoletos = totalBoletosAdulto + totalNinos;
            var recaudacionAdultos = ventasTaquilla.Count > 0
                ? ventasTaquilla.Sum(v => v.CantidadBoletos * v.PrecioUnitarioSoles)
                : evento.CantidadEntradasVendidas * evento.PrecioEntradaTaquillaSoles;
            var recaudacionNinos = ventasTaquilla.Sum(v => v.CantidadNinos * v.PrecioUnitarioNinoSoles);
            var recaudacionTaquilla = ventasTaquilla.Count > 0
                ? ventasTaquilla.Sum(v => v.TotalSoles)
                : evento.CantidadEntradasVendidas * evento.PrecioEntradaTaquillaSoles;

            var taquillaPorZona = ventasTaquilla
                .GroupBy(v => string.IsNullOrWhiteSpace(v.TipoEntrada) ? "General" : v.TipoEntrada.Trim())
                .Select(g => new DesgloseTaquillaZonaLecturaDto
                {
                    TipoEntrada = g.Key,
                    CantidadBoletos = g.Sum(x => x.CantidadBoletos + x.CantidadNinos),
                    TotalSoles = decimal.Round(g.Sum(x => x.TotalSoles), 2)
                })
                .OrderByDescending(x => x.TotalSoles)
                .ToList();

            var taquillaPorMetodo = ventasTaquilla
                .GroupBy(v => string.IsNullOrWhiteSpace(v.MetodoPago) ? "Efectivo" : v.MetodoPago.Trim())
                .Select(g => new DesgloseTaquillaMetodoLecturaDto
                {
                    MetodoPago = g.Key,
                    CantidadVentas = g.Count(),
                    TotalSoles = decimal.Round(g.Sum(x => x.TotalSoles), 2)
                })
                .OrderByDescending(x => x.TotalSoles)
                .ToList();

            // 2. Inscripciones (solo lectura)
            var galpones = await _context.Galpones
                .AsNoTracking()
                .Where(t => t.EventoId == eventoId)
                .Select(t => new { t.Id, t.Suspendida })
                .ToListAsync();

            var gallos = await _context.GallosCombate
                .AsNoTracking()
                .Where(g => g.EventoId == eventoId)
                .Select(g => new { g.Id, g.EstadoSanitario })
                .ToListAsync();

            var pagosInscripcion = await _context.PagosInscripcion
                .AsNoTracking()
                .Where(p => p.EventoId == eventoId)
                .Select(p => p.TotalSoles)
                .ToListAsync();
            var recaudacionInscripciones = pagosInscripcion.Count > 0
                ? decimal.Round(pagosInscripcion.Sum(), 2)
                : decimal.Round(gallos.Count * evento.TarifaInscripcionSoles, 2);
            var porcentajePozo = evento.PorcentajePozoPremios is > 0m and <= 100m
                ? evento.PorcentajePozoPremios
                : 50m;
            var pozoPremios = decimal.Round(recaudacionInscripciones * porcentajePozo / 100m, 2);

            // 3. Apuestas (solo lectura)
            var peleas = await _context.PeleasCombate
                .AsNoTracking()
                .Include(p => p.GalloRojo)!.ThenInclude(g => g!.Galpon)
                .Include(p => p.GalloAzul)!.ThenInclude(g => g!.Galpon)
                .Where(p => p.EventoId == eventoId)
                .OrderBy(p => p.NumeroPelea)
                .ToListAsync();

            var aportesVigentes = await _context.AportesApuestas
                .AsNoTracking()
                .Where(a => a.EventoId == eventoId && a.Estado != EstadoAporteApuesta.Cancelado)
                .ToListAsync();

            var emparejamientosVigentes = await _context.EmparejamientosApuestas
                .AsNoTracking()
                .Where(e => e.EventoId == eventoId && e.Estado != EstadoEmparejamientoApuesta.Anulado)
                .ToListAsync();

            var movimientosEvento = await _context.MovimientosTesoreria
                .AsNoTracking()
                .Where(m => m.EventoId == eventoId)
                .ToListAsync();

            var analisis = MotorCalculoTesoreria.AnalizarMovimientos(movimientosEvento);
            var conceptosConciliados = analisis.Movimientos
                .Where(item =>
                    item.EstadoVigencia == EstadoVigenciaMovimientoTesoreria.Vigente
                    && item.Origen == OrigenMovimientoTesoreria.SistemaApuestas)
                .Select(item => item.Movimiento.Concepto)
                .ToHashSet(StringComparer.Ordinal);

            var aportesPorPelea = aportesVigentes.ToLookup(a => a.PeleaId);
            var emparejamientosPorPelea = emparejamientosVigentes.ToLookup(e => e.PeleaId);

            var detallePeleas = new List<ComisionPeleaLecturaDto>();
            decimal comisionPendiente = 0m;

            foreach (var pelea in peleas)
            {
                var aportesPelea = aportesPorPelea[pelea.Id].ToList();
                var empPelea = emparejamientosPorPelea[pelea.Id].ToList();
                var totalAportadoPelea = aportesPelea.Sum(a => a.MontoAportadoSoles);
                var comisionPelea = aportesPelea.Count > 0
                    ? aportesPelea.Sum(a => a.MontoComisionCobradaSoles)
                    : empPelea.Sum(e => e.MontoComisionSoles);

                if (totalAportadoPelea <= 0m && comisionPelea <= 0m)
                {
                    continue;
                }

                var conceptoEsperado = $"Comisión de apuestas oficiales - Pelea #{pelea.NumeroPelea}";
                var conciliada = comisionPelea > 0m && conceptosConciliados.Contains(conceptoEsperado);
                if (comisionPelea > 0m && !conciliada)
                {
                    comisionPendiente += comisionPelea;
                }

                detallePeleas.Add(new ComisionPeleaLecturaDto
                {
                    PeleaId = pelea.Id,
                    NumeroPelea = pelea.NumeroPelea,
                    NombreGalponRoja = pelea.GalloRojo?.Galpon?.NombreGalpon ?? "Esquina Roja",
                    NombreGalponAzul = pelea.GalloAzul?.Galpon?.NombreGalpon ?? "Esquina Azul",
                    TotalAportadoSoles = decimal.Round(totalAportadoPelea, 2),
                    ComisionRetenidaSoles = decimal.Round(comisionPelea, 2),
                    ConciliadaConTesoreria = conciliada
                });
            }

            var pozoCasadoTotal = decimal.Round(emparejamientosVigentes.Sum(MotorCalculoApuestas.ObtenerPozoCalce), 2);
            var totalComisionRetenida = decimal.Round(aportesVigentes.Sum(a => a.MontoComisionCobradaSoles), 2);
            var totalBrutoSistema = decimal.Round(recaudacionTaquilla + recaudacionInscripciones, 2);
            var balanceReferencial = decimal.Round(totalBrutoSistema - pozoPremios + analisis.TotalComisionApuestasConciliadaSoles, 2);

            return ResultadoOperacionTesoreria<TotalesSistemaLecturaDto>.Ok(new TotalesSistemaLecturaDto
            {
                EventoId = eventoId,
                NombreEvento = evento.Nombre,
                EstadoEvento = evento.Estado,
                FechaConsulta = DateTimeOffset.UtcNow,
                Taquilla = new TotalesTaquillaLecturaDto
                {
                    CantidadVentas = ventasTaquilla.Count,
                    TotalBoletosVendidos = totalBoletos,
                    TotalBoletosAdulto = totalBoletosAdulto,
                    TotalNinos = totalNinos,
                    TotalRecaudadoAdultosSoles = decimal.Round(recaudacionAdultos, 2),
                    TotalRecaudadoNinosSoles = decimal.Round(recaudacionNinos, 2),
                    TotalRecaudadoSoles = decimal.Round(recaudacionTaquilla, 2),
                    PorZona = taquillaPorZona,
                    PorMetodo = taquillaPorMetodo
                },
                Inscripciones = new TotalesInscripcionesLecturaDto
                {
                    TotalGalponesRegistradas = galpones.Count,
                    TotalGalponesActivas = galpones.Count(t => !t.Suspendida),
                    TotalGalponesSuspendidas = galpones.Count(t => t.Suspendida),
                    TotalGallosRegistrados = gallos.Count,
                    TotalGallosAprobados = gallos.Count(g => g.EstadoSanitario == EstadoSanitarioGallo.Aprobado),
                    TarifaInscripcionSoles = evento.TarifaInscripcionSoles,
                    TotalRecaudadoInscripcionesSoles = recaudacionInscripciones,
                    PorcentajePozoPremios = porcentajePozo,
                    PozoPremiosEstimadoSoles = pozoPremios
                },
                Apuestas = new TotalesApuestasLecturaDto
                {
                    TotalAportesVigentes = aportesVigentes.Count,
                    TotalAportadoSoles = decimal.Round(aportesVigentes.Sum(a => a.MontoAportadoSoles), 2),
                    PozoCasadoTotalSoles = pozoCasadoTotal,
                    TotalPremiosPagadosSoles = decimal.Round(aportesVigentes.Sum(a => a.MontoPremioPagadoSoles), 2),
                    TotalDevolucionesSoles = decimal.Round(aportesVigentes.Sum(a => a.MontoReembolsadoSoles), 2),
                    TotalPendienteEntregaSoles = decimal.Round(aportesVigentes.Sum(MotorCalculoApuestas.CalcularPendienteEntrega), 2),
                    TotalComisionRetenidaSoles = totalComisionRetenida,
                    TotalComisionConciliadaSoles = analisis.TotalComisionApuestasConciliadaSoles,
                    TotalComisionPendienteSoles = decimal.Round(comisionPendiente, 2),
                    DetallePeleas = detallePeleas
                },
                TotalBrutoSistemaSoles = totalBrutoSistema,
                BalanceNetoReferencialSoles = balanceReferencial
            });
        }

        public async Task<ResultadoOperacionTesoreria<HistorialTesoreriaPaginadoDto>> ObtenerHistorialAsync(
            int eventoId,
            string? tipoAccion,
            string? responsable,
            string? busqueda,
            int pagina,
            int tamanoPagina)
        {
            var eventoExiste = await _context.EventosGallera
                .AsNoTracking()
                .AnyAsync(e => e.Id == eventoId);

            if (!eventoExiste)
            {
                return ResultadoOperacionTesoreria<HistorialTesoreriaPaginadoDto>.Error(
                    StatusCodes.Status404NotFound,
                    "El evento no fue encontrado.");
            }

            var tamanoEfectivo = Math.Clamp(tamanoPagina, 10, 100);
            var paginaSolicitada = Math.Max(1, pagina);

            var consulta = _context.BitacoraTesoreria
                .AsNoTracking()
                .Where(b => b.EventoId == eventoId);

            if (!string.IsNullOrWhiteSpace(tipoAccion))
            {
                var accionLimpia = tipoAccion.Trim();
                consulta = consulta.Where(b => b.TipoAccion == accionLimpia);
            }

            if (!string.IsNullOrWhiteSpace(responsable))
            {
                var respLimpio = responsable.Trim().ToLower();
                consulta = consulta.Where(b =>
                    b.NombreCompletoResponsable.ToLower().Contains(respLimpio)
                    || b.NombreUsuarioResponsable.ToLower().Contains(respLimpio));
            }

            if (!string.IsNullOrWhiteSpace(busqueda))
            {
                var textoLimpio = busqueda.Trim().ToLower();
                consulta = consulta.Where(b =>
                    b.Detalle.ToLower().Contains(textoLimpio)
                    || b.NombreCompletoResponsable.ToLower().Contains(textoLimpio)
                    || b.TipoAccion.ToLower().Contains(textoLimpio)
                    || (b.MetodoPago != null && b.MetodoPago.ToLower().Contains(textoLimpio)));
            }

            var totalRegistros = await consulta.CountAsync();
            var totalPaginas = Math.Max(1, (int)Math.Ceiling(totalRegistros / (double)tamanoEfectivo));
            var paginaEfectiva = Math.Min(paginaSolicitada, totalPaginas);

            var registros = await consulta
                .OrderByDescending(b => b.FechaRegistro)
                .ThenByDescending(b => b.Id)
                .Skip((paginaEfectiva - 1) * tamanoEfectivo)
                .Take(tamanoEfectivo)
                .Select(b => new BitacoraTesoreriaDto
                {
                    Id = b.Id,
                    EventoId = b.EventoId,
                    AperturaCajaId = b.AperturaCajaId,
                    TipoAccion = b.TipoAccion,
                    EntidadAfectada = b.EntidadAfectada,
                    EntidadId = b.EntidadId,
                    EntidadOrigenId = b.EntidadOrigenId,
                    MontoSoles = b.MontoSoles,
                    MetodoPago = b.MetodoPago,
                    Detalle = b.Detalle,
                    UsuarioResponsableId = b.UsuarioResponsableId,
                    NombreUsuarioResponsable = b.NombreUsuarioResponsable,
                    NombreCompletoResponsable = b.NombreCompletoResponsable,
                    RolResponsable = b.RolResponsable,
                    FechaRegistro = b.FechaRegistro
                })
                .ToListAsync();

            return ResultadoOperacionTesoreria<HistorialTesoreriaPaginadoDto>.Ok(new HistorialTesoreriaPaginadoDto
            {
                EventoId = eventoId,
                Pagina = paginaEfectiva,
                TamanoPagina = tamanoEfectivo,
                TotalRegistros = totalRegistros,
                TotalPaginas = totalPaginas,
                Registros = registros
            });
        }

        public async Task<ResultadoOperacionTesoreria<ReporteConsolidadoTesoreriaDto>> ObtenerReporteConsolidadoAsync(
            int eventoId,
            UsuarioSistema usuario)
        {
            var evento = await _context.EventosGallera
                .AsNoTracking()
                .Include(e => e.Empresa)
                .FirstOrDefaultAsync(e => e.Id == eventoId);

            if (evento is null)
            {
                return ResultadoOperacionTesoreria<ReporteConsolidadoTesoreriaDto>.Error(
                    StatusCodes.Status404NotFound,
                    "El evento no fue encontrado.");
            }

            var resEstado = await ObtenerEstadoCajaAsync(eventoId);
            var resResumen = await ObtenerResumenMovimientosAsync(eventoId);
            var resTotales = await ObtenerTotalesSistemaLecturaAsync(eventoId);
            var resCortes = await ObtenerCortesAsync(eventoId);

            if (!resEstado.Exito || !resResumen.Exito || !resTotales.Exito || !resCortes.Exito)
            {
                return ResultadoOperacionTesoreria<ReporteConsolidadoTesoreriaDto>.Error(
                    StatusCodes.Status404NotFound,
                    "No se pudo consolidar el reporte del evento.");
            }

            var totalAcciones = await _context.BitacoraTesoreria
                .AsNoTracking()
                .CountAsync(b => b.EventoId == eventoId);

            var cortes = resCortes.Datos!;
            var diferenciaAcumulada = decimal.Round(
                cortes
                    .Where(c => c.TipoCorte != TipoCorteCajaTesoreria.Aclaracion)
                    .Sum(c => c.DiferenciaSoles),
                2);

            return ResultadoOperacionTesoreria<ReporteConsolidadoTesoreriaDto>.Ok(new ReporteConsolidadoTesoreriaDto
            {
                EventoId = evento.Id,
                NumeroEvento = evento.NumeroEvento,
                NombreEvento = evento.Nombre,
                FechaEvento = evento.Fecha,
                EstadoEvento = evento.Estado,
                NombreEmpresa = evento.Empresa?.NombreComercial ?? "Coliseo",
                FechaGeneracion = DateTimeOffset.UtcNow,
                GeneradoPor = usuario.NombreCompleto,
                EstadoCaja = resEstado.Datos!,
                ResumenCaja = resResumen.Datos!,
                TotalesSistema = resTotales.Datos!,
                Cortes = cortes,
                DiferenciaAcumuladaCortesSoles = diferenciaAcumulada,
                TotalAccionesHistorial = totalAcciones
            });
        }

        private async Task<MovimientoTesoreriaDto> MapearMovimientoIndividualAsync(int eventoId, int movimientoId)
        {
            var movimientos = await _context.MovimientosTesoreria
                .AsNoTracking()
                .Where(m => m.EventoId == eventoId)
                .ToListAsync();

            var analisis = MotorCalculoTesoreria.AnalizarMovimientos(movimientos);
            return MapearMovimientoDto(analisis.PorId[movimientoId]);
        }

        private async Task<decimal> CalcularComisionPendienteAsync(int eventoId, AnalisisMovimientosTesoreria analisis)
        {
            var peleas = await _context.PeleasCombate
                .AsNoTracking()
                .Where(p => p.EventoId == eventoId)
                .Select(p => new { p.Id, p.NumeroPelea })
                .ToListAsync();

            var aportes = await _context.AportesApuestas
                .AsNoTracking()
                .Where(a => a.EventoId == eventoId)
                .ToListAsync();

            var emparejamientos = await _context.EmparejamientosApuestas
                .AsNoTracking()
                .Where(e => e.EventoId == eventoId)
                .ToListAsync();

            var comisionesVigentes = analisis.Movimientos
                .Where(item =>
                    item.EstadoVigencia == EstadoVigenciaMovimientoTesoreria.Vigente
                    && item.Origen == OrigenMovimientoTesoreria.SistemaApuestas)
                .Select(item => item.Movimiento)
                .ToList();

            var peleasConciliadasPorId = comisionesVigentes
                .Where(m => m.PeleaId.HasValue)
                .Select(m => m.PeleaId!.Value)
                .ToHashSet();

            var conceptosConciliados = comisionesVigentes
                .Select(m => m.Concepto)
                .ToHashSet(StringComparer.Ordinal);

            decimal pendiente = 0m;
            foreach (var pelea in peleas)
            {
                var aportesLiquidados = aportes
                    .Where(a => a.PeleaId == pelea.Id
                        && (a.Estado == EstadoAporteApuesta.Liquidado || a.Estado == EstadoAporteApuesta.Reembolsado))
                    .ToList();

                var emparejamientosLiquidados = emparejamientos
                    .Where(e => e.PeleaId == pelea.Id && e.Estado == EstadoEmparejamientoApuesta.Liquidado)
                    .ToList();

                if (aportesLiquidados.Count == 0 && emparejamientosLiquidados.Count == 0)
                {
                    continue;
                }

                var comision = aportesLiquidados.Count > 0
                    ? aportesLiquidados.Sum(a => a.MontoComisionCobradaSoles)
                    : emparejamientosLiquidados.Sum(e => e.MontoComisionSoles);

                if (comision <= 0m)
                {
                    continue;
                }

                var concepto = $"Comisión de apuestas oficiales - Pelea #{pelea.NumeroPelea}";
                if (!peleasConciliadasPorId.Contains(pelea.Id) && !conceptosConciliados.Contains(concepto))
                {
                    pendiente += comision;
                }
            }

            return decimal.Round(pendiente, 2);
        }

        private static string? ValidarDatosMovimiento(
            TipoMovimientoTesoreria tipo,
            string? categoria,
            string? concepto,
            decimal montoSoles,
            string? metodoPago,
            out string categoriaNormalizada,
            out string metodoNormalizado)
        {
            categoriaNormalizada = string.Empty;
            metodoNormalizado = string.Empty;

            if (!Enum.IsDefined(tipo))
            {
                return "El tipo de movimiento no es válido.";
            }

            if (montoSoles <= 0m || montoSoles > MontoMaximoPermitido)
            {
                return "El monto debe ser mayor que cero y estar dentro del rango admitido.";
            }

            if (montoSoles != decimal.Round(montoSoles, 2))
            {
                return "El monto debe expresarse con un máximo de dos decimales.";
            }

            if (string.IsNullOrWhiteSpace(categoria)
                || string.IsNullOrWhiteSpace(concepto)
                || string.IsNullOrWhiteSpace(metodoPago))
            {
                return "La categoría, el concepto y el medio de pago son obligatorios.";
            }

            var cat = CatalogosTesoreria.NormalizarCategoria(tipo, categoria);
            if (cat is null)
            {
                return "La categoría indicada no pertenece al catálogo del tipo de movimiento.";
            }

            if (tipo == TipoMovimientoTesoreria.Egreso
                && CatalogosTesoreria.EsCategoriaEgresoDeFondosRestringidos(cat))
            {
                return "Los premios y las devoluciones de apuestas se gestionan desde su módulo de origen y no pueden registrarse como egresos de caja propia.";
            }

            if (tipo == TipoMovimientoTesoreria.Ingreso
                && CatalogosTesoreria.EsCategoriaIngresoGeneradaPorModulo(cat))
            {
                return "Los ingresos de Taquilla e Inscripciones se generan desde sus módulos y no deben volver a registrarse manualmente.";
            }

            var met = CatalogosTesoreria.NormalizarMetodoPago(metodoPago);
            if (met is null)
            {
                return "El medio de pago indicado no pertenece al catálogo permitido.";
            }

            categoriaNormalizada = cat;
            metodoNormalizado = met;
            return null;
        }

        private async Task<bool> BloquearEventoParaSaldoAsync(int eventoId)
        {
            if (!_context.Database.IsRelational())
            {
                return await _context.EventosGallera
                    .AsNoTracking()
                    .AnyAsync(e => e.Id == eventoId);
            }

            var eventos = await _context.EventosGallera
                .FromSqlInterpolated($"SELECT * FROM \"EventosGallera\" WHERE \"Id\" = {eventoId} FOR UPDATE")
                .AsNoTracking()
                .ToListAsync();

            return eventos.Count > 0;
        }

        private static string TruncarTexto(string? texto, int longitudMaxima)
        {
            if (string.IsNullOrWhiteSpace(texto))
            {
                return string.Empty;
            }

            var limpio = texto.Trim();
            return limpio.Length <= longitudMaxima ? limpio : limpio[..longitudMaxima];
        }

        private static string? NormalizarClaveIdempotencia(string? clave, out string? error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(clave))
            {
                return null;
            }

            var limpia = clave.Trim();
            if (limpia.Length > LongitudMaximaClaveIdempotencia)
            {
                error = "La clave de idempotencia excede el largo permitido.";
                return null;
            }

            return limpia;
        }

        private static string? ValidarYSerializarDenominaciones(
            Dictionary<string, int>? denominaciones,
            out string? json)
        {
            json = null;
            if (denominaciones is null || denominaciones.Count == 0)
            {
                return null;
            }

            var limpio = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var (clave, cantidad) in denominaciones)
            {
                var claveLimpia = clave.Trim();
                if (!DenominacionesPermitidas.Contains(claveLimpia))
                {
                    return $"La denominación '{claveLimpia}' no es válida para moneda peruana.";
                }

                if (cantidad < 0 || cantidad > 1_000_000)
                {
                    return $"La cantidad indicada para la denominación S/ {claveLimpia} no es válida.";
                }

                if (cantidad > 0)
                {
                    limpio[claveLimpia] = cantidad;
                }
            }

            json = limpio.Count > 0 ? JsonSerializer.Serialize(limpio, OpcionesJson) : null;
            return null;
        }

        private static BitacoraTesoreria CrearBitacora(
            int eventoId,
            int? aperturaCajaId,
            string tipoAccion,
            string entidadAfectada,
            int entidadId,
            int? entidadOrigenId,
            decimal montoSoles,
            string? metodoPago,
            string detalle,
            UsuarioSistema usuario,
            DateTimeOffset fechaRegistro)
        {
            var detalleAjustado = detalle.Length <= 600 ? detalle : detalle[..600];
            return new BitacoraTesoreria
            {
                EventoId = eventoId,
                AperturaCajaId = aperturaCajaId,
                TipoAccion = tipoAccion,
                EntidadAfectada = entidadAfectada,
                EntidadId = entidadId,
                EntidadOrigenId = entidadOrigenId,
                MontoSoles = decimal.Round(montoSoles, 2),
                MetodoPago = metodoPago,
                Detalle = detalleAjustado,
                UsuarioResponsableId = usuario.Id,
                NombreUsuarioResponsable = TruncarTexto(usuario.NombreUsuario, 50),
                NombreCompletoResponsable = TruncarTexto(usuario.NombreCompleto, 120),
                RolResponsable = TruncarTexto(JerarquiaRoles.ObtenerEtiquetaRol(usuario.Rol), 40),
                FechaRegistro = fechaRegistro
            };
        }

        private static string FormatearSoles(decimal monto) =>
            $"S/ {monto.ToString("N2", CulturaPeru)}";

        private static AperturaCajaTesoreriaDto MapearAperturaDto(AperturaCajaTesoreria apertura) => new()
        {
            Id = apertura.Id,
            EventoId = apertura.EventoId,
            FondoInicialEfectivoSoles = apertura.FondoInicialEfectivoSoles,
            Observaciones = apertura.Observaciones,
            UsuarioResponsableId = apertura.UsuarioResponsableId,
            NombreUsuarioResponsable = apertura.NombreUsuarioResponsable,
            NombreCompletoResponsable = apertura.NombreCompletoResponsable,
            RolResponsable = apertura.RolResponsable,
            FechaApertura = apertura.FechaApertura
        };

        private static MovimientoTesoreriaDto MapearMovimientoDto(MovimientoAnalizadoTesoreria item)
        {
            var m = item.Movimiento;
            return new MovimientoTesoreriaDto
            {
                Id = m.Id,
                EventoId = m.EventoId,
                Tipo = m.Tipo,
                Naturaleza = m.Naturaleza,
                EstadoVigencia = item.EstadoVigencia,
                Origen = item.Origen,
                MovimientoOrigenId = m.MovimientoOrigenId,
                AperturaCajaId = m.AperturaCajaId,
                RaizCadenaId = item.RaizCadenaId,
                MovimientoReemplazoId = item.MovimientoReemplazoId,
                MovimientoAnulacionId = item.MovimientoAnulacionId,
                PuedeAnularOCorregir = item.PuedeAnularOCorregir,
                Categoria = m.Categoria,
                Concepto = m.Concepto,
                MontoSoles = m.MontoSoles,
                MetodoPago = m.MetodoPago,
                NumeroComprobante = m.NumeroComprobante,
                UsuarioResponsableId = m.UsuarioResponsableId,
                NombreUsuarioResponsable = m.NombreUsuarioResponsable,
                RolResponsable = m.RolResponsable,
                FechaRegistro = m.FechaRegistro,
                ClaveIdempotencia = m.ClaveIdempotencia,
                MotivoAjuste = m.MotivoAjuste,
                Anulado = item.AnuladoEfectivo,
                FechaAnulacion = item.FechaAnulacionEfectiva,
                UsuarioAnulacion = item.UsuarioAnulacionEfectivo,
                MotivoAnulacion = item.MotivoAnulacionEfectivo
            };
        }

        private static DesgloseMetodoTesoreriaDto MapearDesgloseMetodoDto(DesgloseMetodoTesoreria item) => new()
        {
            MetodoPago = item.MetodoPago,
            EsEfectivo = item.EsEfectivo,
            IngresosSoles = item.IngresosSoles,
            EgresosSoles = item.EgresosSoles,
            NetoSoles = item.NetoSoles,
            CantidadMovimientos = item.CantidadMovimientos
        };

        private static DesgloseCategoriaTesoreriaDto MapearDesgloseCategoriaDto(DesgloseCategoriaTesoreria item) => new()
        {
            Tipo = item.Tipo,
            Categoria = item.Categoria,
            TotalSoles = item.TotalSoles,
            CantidadMovimientos = item.CantidadMovimientos
        };

        private static CorteCajaTesoreriaDto MapearCorteDto(CorteCajaTesoreria corte)
        {
            List<DesgloseMetodoTesoreriaDto> metodos = new();
            if (!string.IsNullOrWhiteSpace(corte.DesgloseMetodosJson))
            {
                try
                {
                    metodos = JsonSerializer.Deserialize<List<DesgloseMetodoTesoreriaDto>>(
                        corte.DesgloseMetodosJson,
                        OpcionesJson) ?? new();
                }
                catch
                {
                    metodos = new();
                }
            }

            Dictionary<string, int>? denominaciones = null;
            if (!string.IsNullOrWhiteSpace(corte.DesgloseDenominacionesJson))
            {
                try
                {
                    denominaciones = JsonSerializer.Deserialize<Dictionary<string, int>>(
                        corte.DesgloseDenominacionesJson,
                        OpcionesJson);
                }
                catch
                {
                    denominaciones = null;
                }
            }

            return new CorteCajaTesoreriaDto
            {
                Id = corte.Id,
                EventoId = corte.EventoId,
                TipoCorte = corte.TipoCorte,
                AperturaCajaId = corte.AperturaCajaId,
                CorteOrigenId = corte.CorteOrigenId,
                SaldoInicialSoles = corte.SaldoInicialSoles,
                IngresosEfectivoPeriodoSoles = corte.IngresosEfectivoPeriodoSoles,
                EgresosEfectivoPeriodoSoles = corte.EgresosEfectivoPeriodoSoles,
                SaldoSistemaSoles = corte.SaldoSistemaSoles,
                EfectivoContadoSoles = corte.EfectivoContadoSoles,
                DiferenciaSoles = corte.DiferenciaSoles,
                TotalDigitalPeriodoSoles = corte.TotalDigitalPeriodoSoles,
                CantidadMovimientosPeriodo = corte.CantidadMovimientosPeriodo,
                DesgloseMetodos = metodos,
                DesgloseDenominaciones = denominaciones,
                Observaciones = corte.Observaciones,
                UsuarioResponsableId = corte.UsuarioResponsableId,
                NombreUsuarioResponsable = corte.NombreUsuarioResponsable,
                RolResponsable = corte.RolResponsable,
                FechaCorte = corte.FechaCorte
            };
        }
    }
}
