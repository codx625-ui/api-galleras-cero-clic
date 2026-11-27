using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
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
    [Route("api/apuestas/eventos/{eventoId:int}")]
    public class ApuestasController : ControllerBase
    {
        private const int LongitudMaximaClaveIdempotencia = 64;
        private static readonly JsonSerializerOptions OpcionesJsonTransmision = CrearOpcionesJsonTransmision();

        private readonly ApplicationDbContext _context;
        private readonly AdministradorTransmisionesApuestas _transmisionesApuestas;
        private readonly AdministradorTransmisionesTv _transmisionesTv;
        private readonly AdministradorTransmisionesTorneo _transmisionesTorneo;
        private readonly ICotejoServicio _cotejoServicio;

        public ApuestasController(
            ApplicationDbContext context,
            AdministradorTransmisionesApuestas transmisionesApuestas,
            AdministradorTransmisionesTv transmisionesTv,
            AdministradorTransmisionesTorneo transmisionesTorneo,
            ICotejoServicio cotejoServicio)
        {
            _context = context;
            _transmisionesApuestas = transmisionesApuestas;
            _transmisionesTv = transmisionesTv;
            _transmisionesTorneo = transmisionesTorneo;
            _cotejoServicio = cotejoServicio;
        }

        // =========================================================================
        // 1. Obtener resumen completo del evento (compatibilidad con Tesorería)
        // =========================================================================
        [RolesPermitidos(RolUsuario.OperadorApuestas, RolUsuario.Administrador, RolUsuario.Tesorero)]
        [HttpGet]
        public async Task<ActionResult<ResumenApuestasEventoDto>> ObtenerResumenEvento(int eventoId)
        {
            var evento = await _context.EventosGallera
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == eventoId);

            if (evento is null)
            {
                return NotFound("El evento no fue encontrado.");
            }

            var peleas = await _context.PeleasCombate
                .AsNoTracking()
                .Include(p => p.GalloRojo)!.ThenInclude(g => g!.Galpon)
                .Include(p => p.GalloAzul)!.ThenInclude(g => g!.Galpon)
                .Where(p => p.EventoId == eventoId)
                .OrderBy(p => p.NumeroPelea)
                .ToListAsync();

            var aportes = await _context.AportesApuestas
                .AsNoTracking()
                .Where(a => a.EventoId == eventoId)
                .OrderBy(a => a.FechaRegistro)
                .ThenBy(a => a.Id)
                .ToListAsync();

            var emparejamientos = await _context.EmparejamientosApuestas
                .AsNoTracking()
                .Where(e => e.EventoId == eventoId)
                .OrderBy(e => e.FechaEmparejamiento)
                .ThenBy(e => e.Id)
                .ToListAsync();

            var pactos = await _context.PactosApuesta
                .AsNoTracking()
                .Include(p => p.GalponRoja)
                .Include(p => p.GalponAzul)
                .Include(p => p.GalloRojo)
                .Include(p => p.GalloAzul)
                .Where(p => p.EventoId == eventoId)
                .OrderByDescending(p => p.FechaRegistro)
                .ThenByDescending(p => p.Id)
                .ToListAsync();

            var ventanas = await _context.VentanasApuestasPelea
                .AsNoTracking()
                .Where(v => v.EventoId == eventoId)
                .OrderByDescending(v => v.FechaInicioUtc)
                .ToListAsync();

            var conciliaciones = await _context.MovimientosTesoreria
                .AsNoTracking()
                .Where(m => m.EventoId == eventoId
                    && m.Categoria == CatalogosTesoreria.CategoriaComisionApuestas
                    && !m.Anulado)
                .Select(m => new { m.PeleaId, m.Concepto })
                .ToListAsync();

            var peleasConciliadasPorId = conciliaciones
                .Where(c => c.PeleaId.HasValue)
                .Select(c => c.PeleaId!.Value)
                .ToHashSet();
            var conceptosConciliados = conciliaciones
                .Select(c => c.Concepto)
                .ToHashSet(StringComparer.Ordinal);

            var ahora = DateTimeOffset.UtcNow;
            var peleasPorId = peleas.ToDictionary(p => p.Id);
            var ventanaActivaEvento = ConstruirVentanaActivaEventoDto(eventoId, ventanas, peleasPorId, ahora);
            var pagosBloqueados = ventanaActivaEvento?.PagosBloqueados ?? false;
            var motivoBloqueoPagos = ConstruirMotivoBloqueoPagos(ventanaActivaEvento);

            var aportesPorPelea = aportes.ToLookup(a => a.PeleaId);
            var emparejamientosPorPelea = emparejamientos.ToLookup(e => e.PeleaId);
            var pactosPorPelea = pactos.ToLookup(p => p.PeleaId);
            var ventanaPorPelea = ventanas
                .GroupBy(v => v.PeleaId)
                .ToDictionary(g => g.Key, g => g.First());

            var listaPeleasDto = new List<ResumenApuestasPeleaDto>(peleas.Count);
            foreach (var pelea in peleas)
            {
                var aportesPelea = aportesPorPelea[pelea.Id].ToList();
                var emparejamientosPelea = emparejamientosPorPelea[pelea.Id].ToList();
                var pactosPelea = pactosPorPelea[pelea.Id].ToList();
                var conciliada = peleasConciliadasPorId.Contains(pelea.Id)
                    || conceptosConciliados.Contains(ConceptoConciliacion(pelea.NumeroPelea));
                ventanaPorPelea.TryGetValue(pelea.Id, out var ventanaPelea);
                var ventanaPeleaDto = ConstruirVentanaPeleaDto(eventoId, pelea, ventanaPelea, ahora);

                listaPeleasDto.Add(ArmarResumenPeleaDto(
                    pelea,
                    evento,
                    aportesPelea,
                    emparejamientosPelea,
                    pactosPelea,
                    conciliada,
                    ventanaPeleaDto,
                    pagosBloqueados,
                    motivoBloqueoPagos));
            }

            var aportesVigentes = aportes.Where(a => a.Estado != EstadoAporteApuesta.Cancelado).ToList();
            var emparejamientosVigentes = emparejamientos.Where(e => e.Estado != EstadoEmparejamientoApuesta.Anulado).ToList();
            var pozoCasadoEvento = emparejamientosVigentes.Sum(MotorCalculoApuestas.ObtenerPozoCalce);

            var respuesta = new ResumenApuestasEventoDto
            {
                EventoId = eventoId,
                NombreEvento = evento.Nombre,
                PorcentajeComisionApuesta = evento.PorcentajeComisionApuesta,
                PorcentajeComisionEmpate = evento.PorcentajeComisionEmpate,
                TotalAportesCount = aportesVigentes.Count,
                TotalAportadoSoles = aportesVigentes.Sum(a => a.MontoAportadoSoles),
                TotalEmparejadoSoles = decimal.Round(pozoCasadoEvento / 2m, 2),
                PozoCasadoTotalSoles = pozoCasadoEvento,
                TotalComisionRetenidaSoles = aportesVigentes.Sum(a => a.MontoComisionCobradaSoles),
                TotalComisionPendienteConciliarSoles = listaPeleasDto
                    .Where(p => !p.ConciliadaConTesoreria)
                    .Sum(p => p.ComisionRetenidaSoles),
                TotalPremiosPagadosSoles = aportesVigentes.Sum(a => a.MontoPremioPagadoSoles),
                TotalDevolucionesSoles = aportesVigentes.Sum(a => a.MontoReembolsadoSoles),
                TotalPendientesEntregaCount = aportesVigentes.Count(a => MotorCalculoApuestas.CalcularPendienteEntrega(a) > 0m),
                TotalPendienteEntregaSoles = aportesVigentes.Sum(MotorCalculoApuestas.CalcularPendienteEntrega),
                Peleas = listaPeleasDto
            };

            return Ok(respuesta);
        }

        // =========================================================================
        // 1.1 Obtener resumen ligero del evento (para navegación rápida en terminal)
        // =========================================================================
        [RolesPermitidos(RolUsuario.OperadorApuestas, RolUsuario.Administrador, RolUsuario.Tesorero)]
        [HttpGet("resumen-ligero")]
        public async Task<ActionResult<ResumenApuestasEventoLigeroDto>> ObtenerResumenLigero(int eventoId)
        {
            var evento = await _context.EventosGallera
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == eventoId);

            if (evento is null)
            {
                return NotFound("El evento no fue encontrado.");
            }

            var peleas = await _context.PeleasCombate
                .AsNoTracking()
                .Include(p => p.GalloRojo)!.ThenInclude(g => g!.Galpon)
                .Include(p => p.GalloAzul)!.ThenInclude(g => g!.Galpon)
                .Where(p => p.EventoId == eventoId)
                .OrderBy(p => p.NumeroPelea)
                .ToListAsync();

            var aportes = await _context.AportesApuestas
                .AsNoTracking()
                .Where(a => a.EventoId == eventoId)
                .ToListAsync();

            var emparejamientos = await _context.EmparejamientosApuestas
                .AsNoTracking()
                .Where(e => e.EventoId == eventoId)
                .ToListAsync();

            var conciliaciones = await _context.MovimientosTesoreria
                .AsNoTracking()
                .Where(m => m.EventoId == eventoId
                    && m.Categoria == CatalogosTesoreria.CategoriaComisionApuestas
                    && !m.Anulado)
                .Select(m => new { m.PeleaId, m.Concepto })
                .ToListAsync();

            var peleasConciliadasPorId = conciliaciones
                .Where(c => c.PeleaId.HasValue)
                .Select(c => c.PeleaId!.Value)
                .ToHashSet();
            var conceptosConciliados = conciliaciones
                .Select(c => c.Concepto)
                .ToHashSet(StringComparer.Ordinal);

            var ventanas = await _context.VentanasApuestasPelea
                .AsNoTracking()
                .Where(v => v.EventoId == eventoId)
                .OrderByDescending(v => v.FechaInicioUtc)
                .ToListAsync();

            var pactosPendientesCustodia = await _context.PactosApuesta
                .AsNoTracking()
                .Include(p => p.GalponRoja)
                .Include(p => p.GalponAzul)
                .Include(p => p.GalloRojo)
                .Include(p => p.GalloAzul)
                .Where(p => p.EventoId == eventoId && p.Estado == EstadoPactoApuesta.PendienteCustodia)
                .OrderBy(p => p.FechaRegistro)
                .ToListAsync();

            var ahora = DateTimeOffset.UtcNow;
            var peleasPorId = peleas.ToDictionary(p => p.Id);
            var hayPeleaEnCombate = peleas.Any(p => p.Estado == EstadoPelea.EnRuedo || p.Estado == EstadoPelea.Pausada);
            var ventanaActivaEvento = ConstruirVentanaActivaEventoDto(eventoId, ventanas, peleasPorId, ahora);
            var pagosBloqueados = ventanaActivaEvento?.PagosBloqueados ?? false;
            var motivoBloqueoPagos = ConstruirMotivoBloqueoPagos(ventanaActivaEvento);

            var ventanaPorPelea = ventanas
                .GroupBy(v => v.PeleaId)
                .ToDictionary(g => g.Key, g => g.First());

            var aportesPorPelea = aportes.ToLookup(a => a.PeleaId);
            var emparejamientosPorPelea = emparejamientos.ToLookup(e => e.PeleaId);

            var listaPeleas = new List<ResumenPeleaApuestasLigeroDto>(peleas.Count);
            foreach (var pelea in peleas)
            {
                var aportesPelea = aportesPorPelea[pelea.Id].ToList();
                var emparejamientosPelea = emparejamientosPorPelea[pelea.Id].ToList();
                var conciliada = peleasConciliadasPorId.Contains(pelea.Id)
                    || conceptosConciliados.Contains(ConceptoConciliacion(pelea.NumeroPelea));
                var totales = MotorCalculoApuestas.CalcularTotalesPelea(pelea, evento, aportesPelea, emparejamientosPelea);
                ventanaPorPelea.TryGetValue(pelea.Id, out var ventanaPelea);
                var evalVentana = ReglasElegibilidadGallo.EvaluarVentana(ventanaPelea, ahora);
                var ventanaCerrada = evalVentana.EstadoEfectivo == EstadoVentanaApuestas.CerradaPorTiempo
                    || evalVentana.EstadoEfectivo == EstadoVentanaApuestas.CerradaManual
                    || evalVentana.EstadoEfectivo == EstadoVentanaApuestas.CerradaPorInicioPelea;
                var abiertaPorEstado = pelea.Estado == EstadoPelea.Programada && !hayPeleaEnCombate && !ventanaCerrada;

                listaPeleas.Add(new ResumenPeleaApuestasLigeroDto
                {
                    PeleaId = pelea.Id,
                    NumeroPelea = pelea.NumeroPelea,
                    GalloRojoId = pelea.GalloRojoId,
                    NombreGalloRojo = $"Gallo {pelea.GalloRojo?.NumeroAnillo ?? "Rojo"}",
                    NombreGalponRoja = pelea.GalloRojo?.Galpon?.NombreGalpon ?? "Galpon Roja",
                    GalloAzulId = pelea.GalloAzulId,
                    NombreGalloAzul = $"Gallo {pelea.GalloAzul?.NumeroAnillo ?? "Azul"}",
                    NombreGalponAzul = pelea.GalloAzul?.Galpon?.NombreGalpon ?? "Galpon Azul",
                    EstadoPelea = pelea.Estado,
                    ResultadoOficial = pelea.Resultado,
                    EstaFinalizada = totales.EstaFinalizada,
                    EstaLiquidada = totales.EstaLiquidada,
                    EsPeleaSinSuelta = totales.EsPeleaSinSuelta,
                    TotalAportadoRojoSoles = totales.TotalAportadoRojoSoles,
                    TotalAportadoAzulSoles = totales.TotalAportadoAzulSoles,
                    TotalEmparejadoSoles = totales.TotalEmparejadoSoles,
                    PozoCasadoTotalSoles = totales.PozoCasadoTotalSoles,
                    PendienteRojoSoles = totales.PendienteRojoSoles,
                    PendienteAzulSoles = totales.PendienteAzulSoles,
                    PorcentajeComisionApuesta = evento.PorcentajeComisionApuesta,
                    PorcentajeComisionEmpate = evento.PorcentajeComisionEmpate,
                    ComisionEstimadaSoles = totales.ComisionEstimadaSoles,
                    ComisionRetenidaSoles = totales.ComisionRetenidaSoles,
                    TotalPremiosPagadosSoles = totales.TotalPremiosPagadosSoles,
                    TotalDevolucionesSoles = totales.TotalDevolucionesSoles,
                    CantidadAportesVigentes = totales.CantidadAportesVigentes,
                    CantidadAportesAnulados = totales.CantidadAportesAnulados,
                    CantidadPendientesEntrega = totales.CantidadPendientesEntrega,
                    ConciliadaConTesoreria = conciliada,
                    EstadoVentanaApuestas = evalVentana.EstadoEfectivo == EstadoVentanaApuestas.CuentaRegresivaCierre
                        ? EstadoVentanaApuestas.CuentaRegresivaCierre
                        : abiertaPorEstado
                            ? EstadoVentanaApuestas.Abierta
                            : evalVentana.EstadoEfectivo,
                    VentanaApuestasFinUtc = evalVentana.EnCuentaRegresiva ? ventanaPelea?.FechaFinProgramadaUtc : null
                });
            }

            var aportesVigentes = aportes.Where(a => a.Estado != EstadoAporteApuesta.Cancelado).ToList();
            var emparejamientosVigentes = emparejamientos.Where(e => e.Estado != EstadoEmparejamientoApuesta.Anulado).ToList();
            var pozoCasadoEvento = emparejamientosVigentes.Sum(MotorCalculoApuestas.ObtenerPozoCalce);

            var pendientesCustodiaDto = pactosPendientesCustodia
                .Select(p => ArmarPactoDto(
                    p,
                    peleasPorId.TryGetValue(p.PeleaId, out var pel) ? pel.NumeroPelea : 0,
                    new List<AporteApuesta>(),
                    new List<EmparejamientoApuesta>()))
                .ToList();

            return Ok(new ResumenApuestasEventoLigeroDto
            {
                EventoId = eventoId,
                NombreEvento = evento.Nombre,
                PorcentajeComisionApuesta = evento.PorcentajeComisionApuesta,
                PorcentajeComisionEmpate = evento.PorcentajeComisionEmpate,
                TotalAportesCount = aportesVigentes.Count,
                TotalAportadoSoles = aportesVigentes.Sum(a => a.MontoAportadoSoles),
                TotalEmparejadoSoles = decimal.Round(pozoCasadoEvento / 2m, 2),
                PozoCasadoTotalSoles = pozoCasadoEvento,
                TotalComisionRetenidaSoles = aportesVigentes.Sum(a => a.MontoComisionCobradaSoles),
                TotalComisionPendienteConciliarSoles = listaPeleas
                    .Where(p => !p.ConciliadaConTesoreria)
                    .Sum(p => p.ComisionRetenidaSoles),
                TotalPremiosPagadosSoles = aportesVigentes.Sum(a => a.MontoPremioPagadoSoles),
                TotalDevolucionesSoles = aportesVigentes.Sum(a => a.MontoReembolsadoSoles),
                TotalPendientesEntregaCount = aportesVigentes.Count(a => MotorCalculoApuestas.CalcularPendienteEntrega(a) > 0m),
                TotalPendienteEntregaSoles = aportesVigentes.Sum(MotorCalculoApuestas.CalcularPendienteEntrega),
                DuracionVentanaApuestasSegundos = evento.DuracionVentanaApuestasSegundos,
                AbrirVentanaApuestasAlIniciar = evento.AbrirVentanaApuestasAlIniciar,
                VentanaActivaEvento = ventanaActivaEvento,
                PagosBloqueados = pagosBloqueados,
                MotivoBloqueoPagos = motivoBloqueoPagos,
                PactosPendientesCustodia = pendientesCustodiaDto,
                Peleas = listaPeleas
            });
        }

        // =========================================================================
        // 1.2 Transmisión SSE en tiempo real para la consola de apuestas
        // =========================================================================
        [RolesPermitidos(RolUsuario.OperadorApuestas, RolUsuario.Administrador, RolUsuario.Tesorero)]
        [HttpGet("transmision")]
        public async Task TransmitirActualizaciones(int eventoId, CancellationToken cancelar)
        {
            var eventoExiste = await _context.EventosGallera
                .AsNoTracking()
                .AnyAsync(e => e.Id == eventoId, cancelar);

            if (!eventoExiste)
            {
                Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            HttpContext.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpResponseBodyFeature>()?.DisableBuffering();
            Response.StatusCode = StatusCodes.Status200OK;
            Response.ContentType = "text/event-stream; charset=utf-8";
            Response.Headers.CacheControl = "no-cache, no-transform";
            Response.Headers["X-Accel-Buffering"] = "no";

            try
            {
                await Response.WriteAsync("retry: 3000\n", cancelar);
                var inicial = JsonSerializer.Serialize(
                    new EventoActualizacionApuestasDto
                    {
                        EventoId = eventoId,
                        TipoEvento = "Conectado",
                        FechaUtc = DateTimeOffset.UtcNow
                    },
                    OpcionesJsonTransmision);
                await Response.WriteAsync($"data: {inicial}\n\n", cancelar);
                await Response.Body.FlushAsync(cancelar);

                await foreach (var mensaje in _transmisionesApuestas.SuscribirseAsync(eventoId, cancelar))
                {
                    var contenido = JsonSerializer.Serialize(mensaje, OpcionesJsonTransmision);
                    await Response.WriteAsync($"data: {contenido}\n\n", cancelar);
                    await Response.Body.FlushAsync(cancelar);
                }
            }
            catch (OperationCanceledException) when (cancelar.IsCancellationRequested)
            {
                // El cliente cerró la conexión SSE.
            }
        }

        // =========================================================================
        // 1.3 Buscador de apostadores frecuentes y cobros transversales
        // =========================================================================
        [RolesPermitidos(RolUsuario.OperadorApuestas, RolUsuario.Administrador, RolUsuario.Tesorero)]
        [HttpGet("apostadores")]
        public async Task<ActionResult<ResumenBusquedaApostadoresDto>> BuscarApostadoresYCobros(
            int eventoId,
            [FromQuery] string? termino = null)
        {
            var eventoExiste = await _context.EventosGallera
                .AsNoTracking()
                .AnyAsync(e => e.Id == eventoId);

            if (!eventoExiste)
            {
                return NotFound("El evento no fue encontrado.");
            }

            var aportes = await _context.AportesApuestas
                .AsNoTracking()
                .Where(a => a.EventoId == eventoId && a.Estado != EstadoAporteApuesta.Cancelado)
                .OrderByDescending(a => a.FechaRegistro)
                .ToListAsync();

            var galponesEvento = await _context.Galpones
                .AsNoTracking()
                .Where(t => t.EventoId == eventoId)
                .OrderByDescending(t => t.FechaRegistro)
                .ToListAsync();

            var ventasTaquillaEvento = await _context.VentasTaquilla
                .AsNoTracking()
                .Where(v => v.EventoId == eventoId)
                .OrderByDescending(v => v.FechaVenta)
                .ToListAsync();

            var galponesHistoricasEmpresa = await _context.Galpones
                .AsNoTracking()
                .Where(t => t.EventoId != eventoId)
                .OrderByDescending(t => t.FechaRegistro)
                .Take(150)
                .ToListAsync();

            var terminoNormalizado = NormalizarTextoBusqueda(termino);
            var palabras = string.IsNullOrEmpty(terminoNormalizado)
                ? Array.Empty<string>()
                : terminoNormalizado.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            var limiteApostadores = palabras.Length == 0 ? 300 : 40;
            var apostadores = MotorCalculoApuestas
                .ConsolidarPadronApostadores(
                    aportes,
                    galponesEvento,
                    ventasTaquillaEvento,
                    galponesHistoricasEmpresa)
                .Where(item =>
                {
                    if (palabras.Length == 0)
                    {
                        return true;
                    }

                    var origenesTexto = item.Origenes.Count > 0
                        ? string.Join(' ', item.Origenes)
                        : item.Origen;
                    var texto = NormalizarTextoBusqueda(
                        $"{item.NombreApostador} {item.DocumentoIdentidad} {item.Telefono} {origenesTexto} {item.DetalleOrigen}");
                    return palabras.All(p => texto.Contains(p, StringComparison.Ordinal));
                })
                .Take(limiteApostadores)
                .ToList();

            var aportesCoincidentes = new List<CobroApostadorAporteDto>();
            if (palabras.Length > 0)
            {
                var peleas = await _context.PeleasCombate
                    .AsNoTracking()
                    .Include(p => p.GalloRojo)!.ThenInclude(g => g!.Galpon)
                    .Include(p => p.GalloAzul)!.ThenInclude(g => g!.Galpon)
                    .Where(p => p.EventoId == eventoId)
                    .ToDictionaryAsync(p => p.Id);

                aportesCoincidentes = aportes
                    .Where(a =>
                    {
                        var numeroPeleaTexto = peleas.TryGetValue(a.PeleaId, out var p)
                            ? $"p{p.NumeroPelea} pelea {p.NumeroPelea}"
                            : string.Empty;
                        var texto = NormalizarTextoBusqueda(
                            $"{a.Id} #{a.Id} {a.NombreApostador} {a.DocumentoIdentidad} {a.Telefono} {numeroPeleaTexto}");
                        return palabras.All(palabra => texto.Contains(palabra, StringComparison.Ordinal));
                    })
                    .Select(a =>
                    {
                        peleas.TryGetValue(a.PeleaId, out var pelea);
                        return new CobroApostadorAporteDto
                        {
                            AporteId = a.Id,
                            PeleaId = a.PeleaId,
                            NumeroPelea = pelea?.NumeroPelea ?? 0,
                            NombreGalponRoja = pelea?.GalloRojo?.Galpon?.NombreGalpon ?? "Galpon Roja",
                            NombreGalponAzul = pelea?.GalloAzul?.Galpon?.NombreGalpon ?? "Galpon Azul",
                            EstadoPelea = pelea?.Estado ?? EstadoPelea.Programada,
                            ResultadoOficial = pelea?.Resultado ?? ResultadoPelea.Pendiente,
                            Lado = a.Lado,
                            NombreApostador = a.NombreApostador,
                            DocumentoIdentidad = a.DocumentoIdentidad,
                            Telefono = a.Telefono,
                            MontoAportadoSoles = a.MontoAportadoSoles,
                            MontoEmparejadoSoles = a.MontoEmparejadoSoles,
                            MontoPremioPagadoSoles = a.MontoPremioPagadoSoles,
                            MontoReembolsadoSoles = a.MontoReembolsadoSoles,
                            MontoReembolsoAnticipadoEntregadoSoles = a.MontoReembolsoAnticipadoEntregadoSoles,
                            MontoPendienteEntregaSoles = MotorCalculoApuestas.CalcularPendienteEntrega(a),
                            MontoRemanenteSinCalceSoles = MotorCalculoApuestas.CalcularRemanenteSinCalce(a),
                            Estado = a.Estado,
                            Entregado = a.Entregado,
                            FechaRegistro = a.FechaRegistro,
                            FechaEntrega = a.FechaEntrega
                        };
                    })
                    .OrderByDescending(x => x.MontoPendienteEntregaSoles > 0m)
                    .ThenByDescending(x => x.MontoRemanenteSinCalceSoles > 0m)
                    .ThenByDescending(x => x.FechaRegistro)
                    .Take(50)
                    .ToList();
            }

            return Ok(new ResumenBusquedaApostadoresDto
            {
                Apostadores = apostadores,
                AportesCoincidentes = aportesCoincidentes
            });
        }

        // =========================================================================
        // 1.4 Arqueo de caja del operador de apuestas
        // =========================================================================
        [RolesPermitidos(RolUsuario.OperadorApuestas, RolUsuario.Administrador, RolUsuario.Tesorero)]
        [HttpGet("caja")]
        public async Task<ActionResult<ResumenCajaApuestasDto>> ObtenerCajaApuestas(int eventoId)
        {
            var eventoExiste = await _context.EventosGallera
                .AsNoTracking()
                .AnyAsync(e => e.Id == eventoId);

            if (!eventoExiste)
            {
                return NotFound("El evento no fue encontrado.");
            }

            var aportesVigentes = await _context.AportesApuestas
                .AsNoTracking()
                .Where(a => a.EventoId == eventoId && a.Estado != EstadoAporteApuesta.Cancelado)
                .ToListAsync();

            var comisionesConciliadas = await _context.MovimientosTesoreria
                .AsNoTracking()
                .Where(m => m.EventoId == eventoId
                    && m.Categoria == CatalogosTesoreria.CategoriaComisionApuestas
                    && !m.Anulado)
                .SumAsync(m => (decimal?)m.MontoSoles) ?? 0m;

            var totalRecaudado = aportesVigentes.Sum(a => a.MontoAportadoSoles);
            var totalReembolsosAnticipados = aportesVigentes.Sum(a => a.MontoReembolsoAnticipadoEntregadoSoles);
            var totalEntregasFinales = aportesVigentes
                .Where(a => a.Entregado)
                .Sum(a => Math.Max(
                    0m,
                    (a.MontoPremioPagadoSoles + a.MontoReembolsadoSoles) - a.MontoReembolsoAnticipadoEntregadoSoles));
            var totalSalidasEntregadas = totalReembolsosAnticipados + totalEntregasFinales;
            var totalComisionesRetenidas = aportesVigentes.Sum(a => a.MontoComisionCobradaSoles);
            var totalComisionesPendientes = Math.Max(0m, totalComisionesRetenidas - comisionesConciliadas);

            var saldoCustodiaEnJuego = aportesVigentes
                .Where(a => a.Estado == EstadoAporteApuesta.Pendiente
                    || a.Estado == EstadoAporteApuesta.EmparejadoParcial
                    || a.Estado == EstadoAporteApuesta.EmparejadoTotal)
                .Sum(a => Math.Max(0m, a.MontoAportadoSoles - a.MontoReembolsoAnticipadoEntregadoSoles));

            var totalPendienteEntrega = aportesVigentes.Sum(MotorCalculoApuestas.CalcularPendienteEntrega);
            var saldoNetoEnCaja = totalRecaudado - totalSalidasEntregadas - comisionesConciliadas;

            var ingresosPorMetodo = aportesVigentes
                .GroupBy(a => a.MetodoPago)
                .Select(g => new CajaApuestasMetodoDto
                {
                    MetodoPago = g.Key,
                    CantidadAportes = g.Count(),
                    TotalRecaudadoSoles = g.Sum(x => x.MontoAportadoSoles)
                })
                .OrderByDescending(x => x.TotalRecaudadoSoles)
                .ToList();

            return Ok(new ResumenCajaApuestasDto
            {
                EventoId = eventoId,
                TotalRecaudadoSoles = totalRecaudado,
                TotalReembolsosAnticipadosSoles = totalReembolsosAnticipados,
                TotalEntregasFinalesPagadasSoles = totalEntregasFinales,
                TotalSalidasEntregadasSoles = totalSalidasEntregadas,
                TotalComisionesRetenidasSoles = totalComisionesRetenidas,
                TotalComisionesConciliadasSoles = comisionesConciliadas,
                TotalComisionesPendientesConciliarSoles = totalComisionesPendientes,
                SaldoCustodiaEnJuegoSoles = saldoCustodiaEnJuego,
                TotalPendienteEntregaGanadoresSoles = totalPendienteEntrega,
                SaldoNetoEnCajaApuestasSoles = saldoNetoEnCaja,
                IngresosPorMetodo = ingresosPorMetodo
            });
        }

        // =========================================================================
        // 2. Obtener libro de apuestas y emparejamientos de una pelea
        // =========================================================================
        [RolesPermitidos(RolUsuario.OperadorApuestas, RolUsuario.Administrador, RolUsuario.Tesorero)]
        [HttpGet("peleas/{peleaId:int}")]
        public async Task<ActionResult<ResumenApuestasPeleaDto>> ObtenerApuestasPelea(int eventoId, int peleaId)
        {
            var evento = await _context.EventosGallera
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == eventoId);
            if (evento is null)
            {
                return NotFound("El evento no fue encontrado.");
            }

            var pelea = await _context.PeleasCombate
                .AsNoTracking()
                .Include(p => p.GalloRojo)!.ThenInclude(g => g!.Galpon)
                .Include(p => p.GalloAzul)!.ThenInclude(g => g!.Galpon)
                .FirstOrDefaultAsync(p => p.Id == peleaId && p.EventoId == eventoId);

            if (pelea is null)
            {
                return NotFound("La pelea especificada no existe en este evento.");
            }

            var aportes = await _context.AportesApuestas
                .AsNoTracking()
                .Where(a => a.PeleaId == peleaId)
                .OrderBy(a => a.FechaRegistro)
                .ThenBy(a => a.Id)
                .ToListAsync();

            var emparejamientos = await _context.EmparejamientosApuestas
                .AsNoTracking()
                .Where(e => e.PeleaId == peleaId)
                .OrderBy(e => e.FechaEmparejamiento)
                .ThenBy(e => e.Id)
                .ToListAsync();

            var pactos = await _context.PactosApuesta
                .AsNoTracking()
                .Include(p => p.GalponRoja)
                .Include(p => p.GalponAzul)
                .Include(p => p.GalloRojo)
                .Include(p => p.GalloAzul)
                .Where(p => p.PeleaId == peleaId)
                .OrderByDescending(p => p.FechaRegistro)
                .ThenByDescending(p => p.Id)
                .ToListAsync();

            var conciliada = await _context.MovimientosTesoreria
                .AsNoTracking()
                .AnyAsync(m => m.EventoId == eventoId
                    && m.Categoria == CatalogosTesoreria.CategoriaComisionApuestas
                    && (m.PeleaId == peleaId || m.Concepto == ConceptoConciliacion(pelea.NumeroPelea))
                    && !m.Anulado);

            var ahora = DateTimeOffset.UtcNow;
            var ventanasEvento = await _context.VentanasApuestasPelea
                .AsNoTracking()
                .Where(v => v.EventoId == eventoId)
                .OrderByDescending(v => v.FechaInicioUtc)
                .ToListAsync();

            var ventanaPelea = ventanasEvento.FirstOrDefault(v => v.PeleaId == peleaId);
            var ventanaPeleaDto = ConstruirVentanaPeleaDto(eventoId, pelea, ventanaPelea, ahora);

            var peleasMinimas = await _context.PeleasCombate
                .AsNoTracking()
                .Include(p => p.GalloRojo)!.ThenInclude(g => g!.Galpon)
                .Include(p => p.GalloAzul)!.ThenInclude(g => g!.Galpon)
                .Where(p => p.EventoId == eventoId)
                .ToDictionaryAsync(p => p.Id);

            var hayPeleaEnCombate = peleasMinimas.Values.Any(
                p => p.Estado == EstadoPelea.EnRuedo || p.Estado == EstadoPelea.Pausada);
            var ventanaActivaEvento = ConstruirVentanaActivaEventoDto(eventoId, ventanasEvento, peleasMinimas, ahora);
            var pagosBloqueados = ventanaActivaEvento?.PagosBloqueados ?? false;
            var motivoBloqueoPagos = ConstruirMotivoBloqueoPagos(ventanaActivaEvento);

            return Ok(ArmarResumenPeleaDto(
                pelea,
                evento,
                aportes,
                emparejamientos,
                pactos,
                conciliada,
                ventanaPeleaDto,
                pagosBloqueados,
                motivoBloqueoPagos,
                !hayPeleaEnCombate));
        }

        // =========================================================================
        // 2.1 Abrir ventana cronometrada de apuestas (5 a 10 min) para una pelea
        // =========================================================================
        [RolesPermitidos(RolUsuario.OperadorApuestas, RolUsuario.Administrador)]
        [HttpPost("peleas/{peleaId:int}/ventana/abrir")]
        public async Task<ActionResult<VentanaApuestasEstadoDto>> AbrirVentanaApuestas(
            int eventoId,
            int peleaId,
            [FromBody] PeticionAbrirVentanaApuestasDto? peticion = null)
        {
            var usuario = ObtenerUsuarioAutenticado();
            if (usuario is null)
            {
                return Unauthorized(new { mensaje = "La sesión no es válida o ha vencido." });
            }

            var evento = await _context.EventosGallera
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == eventoId);
            if (evento is null)
            {
                return NotFound("El evento no fue encontrado.");
            }

            if (evento.Estado == EstadoEvento.Finalizado)
            {
                return BadRequest("No se pueden abrir ventanas de apuestas en un evento finalizado.");
            }

            // Al abrir la ventana permanece sin l�mite de tiempo hasta que el juez dispare la cuenta regresiva de cierre.
            _ = peticion;

            using var transaccion = await _context.Database.BeginTransactionAsync();
            try
            {
                var ahora = DateTimeOffset.UtcNow;
                await CerrarVentanasVencidasEnTransaccionAsync(eventoId, ahora);

                var pelea = await ObtenerPeleaParaActualizacionAsync(eventoId, peleaId, usuario.EmpresaId);
                if (pelea is null)
                {
                    await transaccion.RollbackAsync();
                    return NotFound("La pelea especificada no existe en este evento.");
                }

                if (pelea.Estado != EstadoPelea.Programada)
                {
                    await transaccion.RollbackAsync();
                    return Conflict(new
                    {
                        mensaje = $"Solo se pueden abrir apuestas para peleas en estado Programada (la Pelea #{pelea.NumeroPelea} está en estado {MotorCalculoApuestas.ObtenerEtiquetaEstadoPelea(pelea.Estado)})."
                    });
                }

                var peleaActivaEnRuedo = await _context.PeleasCombate
                    .AsNoTracking()
                    .Where(p => p.EventoId == eventoId
                        && (p.Estado == EstadoPelea.EnRuedo || p.Estado == EstadoPelea.Pausada))
                    .Select(p => new { p.NumeroPelea, p.Estado })
                    .FirstOrDefaultAsync();

                if (peleaActivaEnRuedo is not null)
                {
                    await transaccion.RollbackAsync();
                    return Conflict(new
                    {
                        mensaje = $"La Pelea #{peleaActivaEnRuedo.NumeroPelea} se encuentra activa en ruedo ({MotorCalculoApuestas.ObtenerEtiquetaEstadoPelea(peleaActivaEnRuedo.Estado)}). Mientras una pelea está en curso las ventanas públicas permanecen pausadas y solo están habilitados los pagos y devoluciones."
                    });
                }

                var otraAbierta = await _context.VentanasApuestasPelea
                    .FirstOrDefaultAsync(v => v.EventoId == eventoId
                        && (v.Estado == EstadoVentanaApuestas.Abierta
                            || v.Estado == EstadoVentanaApuestas.CuentaRegresivaCierre));

                if (otraAbierta is not null)
                {
                    var numeroOtra = await _context.PeleasCombate
                        .AsNoTracking()
                        .Where(p => p.Id == otraAbierta.PeleaId)
                        .Select(p => p.NumeroPelea)
                        .FirstOrDefaultAsync();
                    await transaccion.RollbackAsync();
                    return Conflict(new
                    {
                        mensaje = $"Ya existe una ventana de apuestas abierta para la Pelea #{numeroOtra}. Ci�rrela primero antes de abrir otra."
                    });
                }

                var nuevaVentana = new VentanaApuestasPelea
                {
                    EventoId = eventoId,
                    PeleaId = peleaId,
                    Estado = EstadoVentanaApuestas.Abierta,
                    DuracionSegundos = 0,
                    FechaInicioUtc = ahora,
                    FechaFinProgramadaUtc = null,
                    UsuarioAperturaId = usuario.Id,
                    NombreUsuarioApertura = usuario.NombreCompleto
                };

                _context.VentanasApuestasPelea.Add(nuevaVentana);
                await _context.SaveChangesAsync();
                await transaccion.CommitAsync();

                var peleaCompleta = await _context.PeleasCombate
                    .AsNoTracking()
                    .Include(p => p.GalloRojo)!.ThenInclude(g => g!.Galpon)
                    .Include(p => p.GalloAzul)!.ThenInclude(g => g!.Galpon)
                    .FirstAsync(p => p.Id == peleaId);

                _transmisionesApuestas.Publicar(eventoId, "VentanaApuestasAbierta", peleaId);
                _transmisionesTorneo.Publicar(eventoId, "VentanaApuestasAbierta", peleaId);
                await PublicarTvSiActivaAsync(eventoId);

                return Ok(ConstruirVentanaPeleaDto(eventoId, peleaCompleta, nuevaVentana, ahora));
            }
            catch (DbUpdateException)
            {
                await transaccion.RollbackAsync();
                return Conflict(new { mensaje = "Ya existe una ventana de apuestas abierta simultáneamente en este evento." });
            }
            catch
            {
                await transaccion.RollbackAsync();
                throw;
            }
        }

        // =========================================================================
        // 2.2 Cerrar manualmente la ventana de apuestas de una pelea (habilita pagos)
        // =========================================================================
        [RolesPermitidos(RolUsuario.OperadorApuestas, RolUsuario.Administrador)]
        [HttpPost("peleas/{peleaId:int}/ventana/cerrar")]
        public async Task<ActionResult<VentanaApuestasEstadoDto>> CerrarVentanaApuestas(
            int eventoId,
            int peleaId,
            [FromBody] PeticionCerrarVentanaApuestasDto? peticion = null)
        {
            var usuario = ObtenerUsuarioAutenticado();
            if (usuario is null)
            {
                return Unauthorized(new { mensaje = "La sesión no es válida o ha vencido." });
            }

            var eventoCerrar = await _context.EventosGallera
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == eventoId);
            if (eventoCerrar is null)
            {
                return NotFound("El evento no fue encontrado.");
            }
            if (eventoCerrar.Estado == EstadoEvento.Finalizado)
            {
                return BadRequest("No se pueden cerrar ventanas de apuestas en un evento finalizado.");
            }

            using var transaccion = await _context.Database.BeginTransactionAsync();
            try
            {
                var ahora = DateTimeOffset.UtcNow;
                var ventana = await _context.VentanasApuestasPelea
                    .Where(v => v.EventoId == eventoId
                        && v.PeleaId == peleaId
                        && (v.Estado == EstadoVentanaApuestas.Abierta
                            || v.Estado == EstadoVentanaApuestas.CuentaRegresivaCierre))
                    .OrderByDescending(v => v.FechaInicioUtc)
                    .FirstOrDefaultAsync();

                if (ventana is null)
                {
                    await transaccion.RollbackAsync();
                    return NotFound("No existe una ventana de apuestas abierta para esta pelea.");
                }

                var eval = ReglasElegibilidadGallo.EvaluarVentana(ventana, ahora);
                ventana.Estado = eval.ExpiroPorTiempo
                    ? EstadoVentanaApuestas.CerradaPorTiempo
                    : EstadoVentanaApuestas.CerradaManual;
                ventana.FechaCierreRealUtc = eval.ExpiroPorTiempo ? ventana.FechaFinProgramadaUtc : ahora;
                ventana.UsuarioCierreId = usuario.Id;
                ventana.NombreUsuarioCierre = usuario.NombreCompleto;
                ventana.MotivoCierre = string.IsNullOrWhiteSpace(peticion?.Motivo)
                    ? "Ventana cerrada manualmente desde ventanilla de apuestas."
                    : peticion.Motivo.Trim();

                await _context.SaveChangesAsync();
                await transaccion.CommitAsync();

                var peleaCompleta = await _context.PeleasCombate
                    .AsNoTracking()
                    .Include(p => p.GalloRojo)!.ThenInclude(g => g!.Galpon)
                    .Include(p => p.GalloAzul)!.ThenInclude(g => g!.Galpon)
                    .FirstOrDefaultAsync(p => p.Id == peleaId);

                _transmisionesApuestas.Publicar(eventoId, "VentanaApuestasCerrada", peleaId);
                _transmisionesTorneo.Publicar(eventoId, "VentanaApuestasCerrada", peleaId);
                await PublicarTvSiActivaAsync(eventoId);

                return Ok(ConstruirVentanaPeleaDto(eventoId, peleaCompleta, ventana, ahora));
            }
            catch
            {
                await transaccion.RollbackAsync();
                throw;
            }
        }

        // =========================================================================
        // 2.3 Registrar Pacto entre Dueños (disponible en todo momento con gallos elegibles)
        // =========================================================================
        [RolesPermitidos(RolUsuario.OperadorApuestas, RolUsuario.Administrador)]
        [HttpPost("pactos-duenios")]
        public async Task<ActionResult<PactoApuestaDto>> RegistrarPactoDuenios(
            int eventoId,
            [FromBody] PeticionRegistrarPactoDueniosDto peticion)
        {
            var usuario = ObtenerUsuarioAutenticado();
            if (usuario is null)
            {
                return Unauthorized(new { mensaje = "La sesión no es válida o ha vencido." });
            }

            if (peticion.GalloRojoId <= 0 || peticion.GalloAzulId <= 0 || peticion.GalloRojoId == peticion.GalloAzulId)
            {
                return BadRequest("Debe seleccionar dos gallos distintos (esquina Roja y esquina Azul).");
            }

            var montoRojo = decimal.Round(peticion.MontoRojoSoles, 2);
            var montoAzul = decimal.Round(peticion.MontoAzulSoles, 2);
            if (montoRojo < 1m || montoRojo > 1000000m || montoAzul < 1m || montoAzul > 1000000m)
            {
                return BadRequest("Los montos pactados deben estar entre S/ 1.00 y S/ 1,000,000.00.");
            }

            if (!peticion.EsGabela && montoRojo != montoAzul)
            {
                return BadRequest("En un pacto parejo sin gabela, ambos montos deben ser iguales.");
            }

            var metodoRojo = string.IsNullOrWhiteSpace(peticion.MetodoPagoRojo) ? "Efectivo" : peticion.MetodoPagoRojo.Trim();
            var metodoAzul = string.IsNullOrWhiteSpace(peticion.MetodoPagoAzul) ? "Efectivo" : peticion.MetodoPagoAzul.Trim();
            if (!CatalogosTesoreria.EsMetodoPagoValido(metodoRojo) || !CatalogosTesoreria.EsMetodoPagoValido(metodoAzul))
            {
                return BadRequest("Uno de los métodos de pago indicados no pertenece al catálogo permitido.");
            }

            var claveIdempotencia = string.IsNullOrWhiteSpace(peticion.ClaveIdempotencia)
                ? null
                : peticion.ClaveIdempotencia.Trim();
            if (claveIdempotencia is not null && claveIdempotencia.Length > LongitudMaximaClaveIdempotencia)
            {
                return BadRequest("La clave de idempotencia excede la longitud permitida.");
            }

            if (claveIdempotencia is not null)
            {
                var pactoExistente = await BuscarPactoPorIdempotenciaDtoAsync(eventoId, claveIdempotencia);
                if (pactoExistente is not null)
                {
                    return Ok(pactoExistente);
                }
            }

            var evento = await _context.EventosGallera
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == eventoId);
            if (evento is null)
            {
                return NotFound("El evento no fue encontrado.");
            }

            if (evento.Estado == EstadoEvento.Finalizado)
            {
                return BadRequest("El evento ya fue finalizado; no se admiten nuevos pactos entre dueños.");
            }

            using var transaccion = await _context.Database.BeginTransactionAsync();
            try
            {
                if (claveIdempotencia is not null)
                {
                    var pactoExistenteEnBloqueo = await BuscarPactoPorIdempotenciaDtoAsync(eventoId, claveIdempotencia);
                    if (pactoExistenteEnBloqueo is not null)
                    {
                        await transaccion.RollbackAsync();
                        return Ok(pactoExistenteEnBloqueo);
                    }
                }

                var galloRojo = await _context.GallosCombate
                    .Include(g => g.Galpon)
                    .FirstOrDefaultAsync(g => g.Id == peticion.GalloRojoId && g.EventoId == eventoId);
                var galloAzul = await _context.GallosCombate
                    .Include(g => g.Galpon)
                    .FirstOrDefaultAsync(g => g.Id == peticion.GalloAzulId && g.EventoId == eventoId);

                if (galloRojo is null || galloAzul is null)
                {
                    await transaccion.RollbackAsync();
                    return NotFound("Uno o ambos gallos indicados no pertenecen a este evento.");
                }

                if (galloRojo.GalponId == galloAzul.GalponId)
                {
                    await transaccion.RollbackAsync();
                    return BadRequest("No se puede pactar un combate entre gallos del mismo galpón.");
                }

                if (galloRojo.Galpon is null || galloAzul.Galpon is null
                    || galloRojo.Galpon.Suspendida || galloAzul.Galpon.Suspendida)
                {
                    await transaccion.RollbackAsync();
                    return BadRequest("Uno o ambos galpones se encuentran suspendidos.");
                }

                if (galloRojo.EstadoSanitario == EstadoSanitarioGallo.Rechazado
                    || galloAzul.EstadoSanitario == EstadoSanitarioGallo.Rechazado)
                {
                    await transaccion.RollbackAsync();
                    return BadRequest("No se pueden pactar peleas con gallos en estado sanitario Rechazado.");
                }

                PeleaCombate? pelea;
                if (peticion.PeleaId.HasValue && peticion.PeleaId.Value > 0)
                {
                    pelea = await ObtenerPeleaParaActualizacionAsync(eventoId, peticion.PeleaId.Value, usuario.EmpresaId);
                    if (pelea is null)
                    {
                        await transaccion.RollbackAsync();
                        return NotFound("La pelea especificada no existe en este evento.");
                    }

                    if (pelea.Estado != EstadoPelea.Programada)
                    {
                        await transaccion.RollbackAsync();
                        return BadRequest("Solo se puede asociar un pacto entre dueños a una pelea programada.");
                    }

                    if (pelea.GalloRojoId != galloRojo.Id || pelea.GalloAzulId != galloAzul.Id)
                    {
                        await transaccion.RollbackAsync();
                        return BadRequest("Los gallos seleccionados no coinciden con las esquinas Roja y Azul de la pelea indicada.");
                    }
                }
                else
                {
                    var peleaExistente = await _context.PeleasCombate
                        .FirstOrDefaultAsync(p => p.EventoId == eventoId
                            && p.Estado == EstadoPelea.Programada
                            && ((p.GalloRojoId == galloRojo.Id && p.GalloAzulId == galloAzul.Id)
                                || (p.GalloRojoId == galloAzul.Id && p.GalloAzulId == galloRojo.Id)));

                    if (peleaExistente is not null)
                    {
                        if (peleaExistente.GalloRojoId != galloRojo.Id)
                        {
                            await transaccion.RollbackAsync();
                            return BadRequest("Ya existe una pelea programada entre estos gallos con las esquinas invertidas. Seleccione esa pelea respetando Rojo/Azul.");
                        }
                        pelea = await ObtenerPeleaParaActualizacionAsync(eventoId, peleaExistente.Id, usuario.EmpresaId);
                    }
                    else
                    {
                        var galloOcupado = await _context.PeleasCombate
                            .AsNoTracking()
                            .AnyAsync(p => p.EventoId == eventoId
                                && (p.Estado == EstadoPelea.Programada || p.Estado == EstadoPelea.EnRuedo || p.Estado == EstadoPelea.Pausada)
                                && (p.GalloRojoId == galloRojo.Id || p.GalloAzulId == galloRojo.Id
                                    || p.GalloRojoId == galloAzul.Id || p.GalloAzulId == galloAzul.Id));
                        if (galloOcupado)
                        {
                            await transaccion.RollbackAsync();
                            return BadRequest("Uno de los gallos ya tiene un combate programado o activo.");
                        }

                        var ultimoNumero = await _context.PeleasCombate
                            .Where(p => p.EventoId == eventoId)
                            .Select(p => (int?)p.NumeroPelea)
                            .MaxAsync() ?? 0;

                        var nuevaPelea = new PeleaCombate
                        {
                            EmpresaId = evento.EmpresaId,
                            EventoId = eventoId,
                            NumeroPelea = ultimoNumero + 1,
                            GalloRojoId = galloRojo.Id,
                            GalloAzulId = galloAzul.Id,
                            DiferenciaPesoGramos = Math.Abs(galloRojo.PesoGramos - galloAzul.PesoGramos),
                            EsPactoManual = true,
                            Estado = EstadoPelea.Programada,
                            TipoPelea = TipoPelea.PactadaLibre,
                            MontoApuestaPactadaSoles = montoRojo + montoAzul,
                            MotivoPactoLibre = TruncarTextoOpcional(peticion.MotivoPacto, 250)
                        };
                        _context.PeleasCombate.Add(nuevaPelea);
                        await _context.SaveChangesAsync();
                        pelea = nuevaPelea;
                    }
                }

                if (pelea is null)
                {
                    await transaccion.RollbackAsync();
                    return NotFound("No se pudo resolver la pelea del pacto.");
                }

                var ahora = DateTimeOffset.UtcNow;
                var operadorNombre = TruncarTextoOpcional(usuario.NombreCompleto, 100) ?? "Operador";
                var pacto = new PactoApuesta
                {
                    EmpresaId = evento.EmpresaId,
                    EventoId = eventoId,
                    PeleaId = pelea.Id,
                    CodigoPacto = "PAC-PENDIENTE",
                    Modalidad = ModalidadApuesta.PactoDirecto,
                    CategoriaApuesta = CategoriaApuesta.PactoDuenios,
                    GalponRojaId = galloRojo.GalponId,
                    GalponAzulId = galloAzul.GalponId,
                    GalloRojoId = galloRojo.Id,
                    GalloAzulId = galloAzul.Id,
                    EsGabela = peticion.EsGabela || montoRojo != montoAzul,
                    MontoTotalRojoSoles = montoRojo,
                    MontoTotalAzulSoles = montoAzul,
                    Estado = EstadoPactoApuesta.PendienteCustodia,
                    ClaveIdempotencia = claveIdempotencia,
                    UsuarioOperadorId = usuario.Id,
                    NombreUsuarioOperador = operadorNombre,
                    FechaRegistro = ahora,
                    Notas = TruncarTextoOpcional(peticion.Notas, 500)
                };

                _context.PactosApuesta.Add(pacto);
                await _context.SaveChangesAsync();
                pacto.CodigoPacto = $"PAC-{pacto.Id:D6}";

                var participanteRojo = new PeticionParticipantePactoDto
                {
                    NombreApostador = galloRojo.Galpon!.NombreDuenio,
                    DocumentoIdentidad = galloRojo.Galpon.DocumentoIdentidad,
                    Telefono = galloRojo.Galpon.Telefono,
                    MontoSoles = montoRojo,
                    MetodoPago = metodoRojo,
                    NumeroComprobante = TruncarTextoOpcional(peticion.NumeroComprobanteRojo, 80),
                    GalponId = galloRojo.GalponId
                };
                var participanteAzul = new PeticionParticipantePactoDto
                {
                    NombreApostador = galloAzul.Galpon!.NombreDuenio,
                    DocumentoIdentidad = galloAzul.Galpon.DocumentoIdentidad,
                    Telefono = galloAzul.Galpon.Telefono,
                    MontoSoles = montoAzul,
                    MetodoPago = metodoAzul,
                    NumeroComprobante = TruncarTextoOpcional(peticion.NumeroComprobanteAzul, 80),
                    GalponId = galloAzul.GalponId
                };

                var aporteRojo = CrearEntidadAporteDesdeParticipante(
                    eventoId,
                    pelea.Id,
                    pacto.Id,
                    ModalidadApuesta.PactoDirecto,
                    LadoApuesta.Rojo,
                    participanteRojo,
                    usuario.Id,
                    operadorNombre,
                    ahora,
                    galloRojo.GalponId,
                    null,
                    null);
                aporteRojo.CategoriaApuesta = CategoriaApuesta.PactoDuenios;

                var aporteAzul = CrearEntidadAporteDesdeParticipante(
                    eventoId,
                    pelea.Id,
                    pacto.Id,
                    ModalidadApuesta.PactoDirecto,
                    LadoApuesta.Azul,
                    participanteAzul,
                    usuario.Id,
                    operadorNombre,
                    ahora,
                    galloAzul.GalponId,
                    null,
                    null);
                aporteAzul.CategoriaApuesta = CategoriaApuesta.PactoDuenios;

                _context.AportesApuestas.Add(aporteRojo);
                _context.AportesApuestas.Add(aporteAzul);
                await _context.SaveChangesAsync();

                var emparejamiento = MotorCalculoApuestas.EjecutarCalcePactoDirecto(
                    aporteRojo,
                    aporteAzul,
                    pacto.Id,
                    ahora);
                _context.EmparejamientosApuestas.Add(emparejamiento);

                if (pelea.MontoApuestaPactadaSoles is null || pelea.MontoApuestaPactadaSoles <= 0m)
                {
                    pelea.MontoApuestaPactadaSoles = montoRojo + montoAzul;
                }

                await _context.SaveChangesAsync();
                await transaccion.CommitAsync();

                pacto.GalponRoja = galloRojo.Galpon;
                pacto.GalponAzul = galloAzul.Galpon;
                pacto.GalloRojo = galloRojo;
                pacto.GalloAzul = galloAzul;

                _transmisionesApuestas.Publicar(eventoId, "PactoDueniosRegistrado", pelea.Id);
                _transmisionesTorneo.Publicar(eventoId, "PactoDueniosRegistrado", pelea.Id);

                var dto = ArmarPactoDto(
                    pacto,
                    pelea.NumeroPelea,
                    new List<AporteApuesta> { aporteRojo, aporteAzul },
                    new List<EmparejamientoApuesta> { emparejamiento });

                return CreatedAtAction(nameof(ObtenerApuestasPelea), new { eventoId, peleaId = pelea.Id }, dto);
            }
            catch (InvalidOperationException ex)
            {
                await transaccion.RollbackAsync();
                return BadRequest(ex.Message);
            }
            catch (DbUpdateException) when (claveIdempotencia is not null)
            {
                await transaccion.RollbackAsync();
                _context.ChangeTracker.Clear();
                var pactoExistente = await BuscarPactoPorIdempotenciaDtoAsync(eventoId, claveIdempotencia);
                if (pactoExistente is not null)
                {
                    return Ok(pactoExistente);
                }
                throw;
            }
            catch
            {
                await transaccion.RollbackAsync();
                throw;
            }
        }

        [RolesPermitidos(RolUsuario.OperadorApuestas, RolUsuario.Administrador)]
        [HttpPost("pactos/{pactoId:int}/confirmar-custodia")]
        public async Task<ActionResult<PactoApuestaDto>> ConfirmarCustodiaPacto(
            int eventoId,
            int pactoId,
            [FromBody] PeticionConfirmarCustodiaPactoDto peticion)
        {
            var usuario = ObtenerUsuarioAutenticado();
            if (usuario is null)
            {
                return Unauthorized(new { mensaje = "La sesión no es válida o ha vencido." });
            }

            var metodoRojo = string.IsNullOrWhiteSpace(peticion.MetodoPagoRojo) ? "Efectivo" : peticion.MetodoPagoRojo.Trim();
            var metodoAzul = string.IsNullOrWhiteSpace(peticion.MetodoPagoAzul) ? "Efectivo" : peticion.MetodoPagoAzul.Trim();
            if (!CatalogosTesoreria.EsMetodoPagoValido(metodoRojo) || !CatalogosTesoreria.EsMetodoPagoValido(metodoAzul))
            {
                return BadRequest("Uno de los métodos de pago indicados no pertenece al catálogo permitido.");
            }

            var evento = await _context.EventosGallera
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == eventoId);
            if (evento is null)
            {
                return NotFound("El evento no fue encontrado.");
            }

            if (evento.Estado == EstadoEvento.Finalizado)
            {
                return BadRequest("No se puede confirmar custodia en un evento finalizado.");
            }

            using var transaccion = await _context.Database.BeginTransactionAsync();
            try
            {
                var pacto = await _context.PactosApuesta
                    .FromSqlInterpolated($@"
                        SELECT *
                        FROM ""PactosApuesta""
                        WHERE ""Id"" = {pactoId}
                          AND ""EventoId"" = {eventoId}
                          AND ""EmpresaId"" = {usuario.EmpresaId}
                        FOR UPDATE")
                    .Include(p => p.GalponRoja)
                    .Include(p => p.GalponAzul)
                    .Include(p => p.GalloRojo)
                    .Include(p => p.GalloAzul)
                    .FirstOrDefaultAsync();

                if (pacto is null)
                {
                    await transaccion.RollbackAsync();
                    return NotFound("El pacto indicado no existe en este evento.");
                }

                var numeroPelea = await _context.PeleasCombate
                    .AsNoTracking()
                    .Where(p => p.Id == pacto.PeleaId)
                    .Select(p => p.NumeroPelea)
                    .FirstOrDefaultAsync();

                if (pacto.Estado == EstadoPactoApuesta.Vigente)
                {
                    await transaccion.RollbackAsync();
                    var aportesV = await _context.AportesApuestas.AsNoTracking().Where(a => a.PactoApuestaId == pacto.Id).ToListAsync();
                    var empsV = await _context.EmparejamientosApuestas.AsNoTracking().Where(e => e.PactoApuestaId == pacto.Id).ToListAsync();
                    return Ok(ArmarPactoDto(pacto, numeroPelea, aportesV, empsV));
                }

                if (pacto.Estado != EstadoPactoApuesta.PendienteCustodia)
                {
                    await transaccion.RollbackAsync();
                    return BadRequest($"El pacto {pacto.CodigoPacto} no está pendiente de custodia.");
                }

                var aportes = await _context.AportesApuestas
                    .Where(a => a.PactoApuestaId == pacto.Id)
                    .ToListAsync();

                foreach (var ap in aportes)
                {
                    if (ap.Lado == LadoApuesta.Rojo)
                    {
                        ap.MetodoPago = metodoRojo;
                        ap.NumeroComprobante = TruncarTextoOpcional(peticion.NumeroComprobanteRojo, 80) ?? ap.NumeroComprobante;
                    }
                    else
                    {
                        ap.MetodoPago = metodoAzul;
                        ap.NumeroComprobante = TruncarTextoOpcional(peticion.NumeroComprobanteAzul, 80) ?? ap.NumeroComprobante;
                    }
                }

                pacto.Estado = EstadoPactoApuesta.Vigente;
                if (!string.IsNullOrWhiteSpace(peticion.Notas))
                {
                    pacto.Notas = TruncarTextoOpcional(
                        ConcatenarNotaSegura(pacto.Notas, $"[CUSTODIA CONFIRMADA: {usuario.NombreCompleto}] {peticion.Notas.Trim()}"),
                        500);
                }

                await _context.SaveChangesAsync();
                await transaccion.CommitAsync();

                var emps = await _context.EmparejamientosApuestas.AsNoTracking().Where(e => e.PactoApuestaId == pacto.Id).ToListAsync();
                _transmisionesApuestas.Publicar(eventoId, "CustodiaPactoConfirmada", pacto.PeleaId);
                return Ok(ArmarPactoDto(pacto, numeroPelea, aportes, emps));
            }
            catch
            {
                await transaccion.RollbackAsync();
                throw;
            }
        }
        // =========================================================================
        // 3. Registrar aporte de participante con idempotencia y calce FIFO
        // =========================================================================
        [RolesPermitidos(RolUsuario.OperadorApuestas, RolUsuario.Administrador)]
        [HttpPost("peleas/{peleaId:int}/aportes")]
        public async Task<ActionResult<AporteApuestaDto>> RegistrarAporte(
            int eventoId,
            int peleaId,
            [FromBody] PeticionRegistrarAporteDto peticion)
        {
            var usuario = ObtenerUsuarioAutenticado();
            if (usuario is null)
            {
                return Unauthorized(new { mensaje = "La sesión no es válida o ha vencido." });
            }

            if (peticion.MontoSoles <= 0m || peticion.MontoSoles > 1000000m)
            {
                return BadRequest("El monto del aporte debe ser mayor a cero y no exceder S/ 1,000,000.00.");
            }

            if (peticion.MontoSoles != decimal.Round(peticion.MontoSoles, 2))
            {
                return BadRequest("El monto debe expresarse con un máximo de dos decimales.");
            }

            if (string.IsNullOrWhiteSpace(peticion.NombreApostador))
            {
                return BadRequest("El nombre del apostador es obligatorio.");
            }

            if (peticion.NombreApostador.Trim().Length > 120)
            {
                return BadRequest("El nombre del apostador no debe exceder los 120 caracteres.");
            }

            var documentoLimpio = string.IsNullOrWhiteSpace(peticion.DocumentoIdentidad)
                ? null
                : peticion.DocumentoIdentidad.Trim();
            var telefonoLimpio = string.IsNullOrWhiteSpace(peticion.Telefono)
                ? null
                : peticion.Telefono.Trim();
            var errorContacto = MotorCalculoApuestas.ValidarContactoPeruano(documentoLimpio, telefonoLimpio);
            if (errorContacto is not null)
            {
                return BadRequest(errorContacto);
            }

            if (!Enum.IsDefined(peticion.Lado))
            {
                return BadRequest("Debe especificar si el aporte es a favor de la esquina Roja o Azul.");
            }

            var metodoPago = string.IsNullOrWhiteSpace(peticion.MetodoPago)
                ? "Efectivo"
                : peticion.MetodoPago.Trim();

            if (!CatalogosTesoreria.EsMetodoPagoValido(metodoPago))
            {
                return BadRequest("El medio de pago indicado no pertenece al catálogo permitido.");
            }

            var claveIdempotencia = string.IsNullOrWhiteSpace(peticion.ClaveIdempotencia)
                ? null
                : peticion.ClaveIdempotencia.Trim();

            if (claveIdempotencia is not null && claveIdempotencia.Length > LongitudMaximaClaveIdempotencia)
            {
                return BadRequest("La clave de idempotencia excede la longitud permitida.");
            }

            if (claveIdempotencia is not null)
            {
                var existente = await _context.AportesApuestas
                    .AsNoTracking()
                    .FirstOrDefaultAsync(a => a.EventoId == eventoId && a.ClaveIdempotencia == claveIdempotencia);

                if (existente is not null)
                {
                    var numeroPeleaExistente = await _context.PeleasCombate
                        .AsNoTracking()
                        .Where(p => p.Id == existente.PeleaId)
                        .Select(p => p.NumeroPelea)
                        .FirstOrDefaultAsync();
                    return Ok(MapearAporteDto(existente, numeroPeleaExistente));
                }
            }

            var evento = await _context.EventosGallera
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == eventoId);

            if (evento is null)
            {
                return NotFound("El evento no fue encontrado.");
            }

            if (evento.Estado == EstadoEvento.Finalizado)
            {
                return BadRequest("El evento ya fue finalizado; no se admiten nuevos aportes.");
            }

            using var transaccion = await _context.Database.BeginTransactionAsync();
            try
            {
                // Serializar toda operación sobre el libro de la pelea en PostgreSQL
                var pelea = await ObtenerPeleaParaActualizacionAsync(eventoId, peleaId, usuario.EmpresaId);

                if (pelea is null)
                {
                    await transaccion.RollbackAsync();
                    return NotFound("La pelea especificada no existe en este evento.");
                }

                if (claveIdempotencia is not null)
                {
                    var existenteEnBloqueo = await _context.AportesApuestas
                        .AsNoTracking()
                        .FirstOrDefaultAsync(a => a.EventoId == eventoId && a.ClaveIdempotencia == claveIdempotencia);

                    if (existenteEnBloqueo is not null)
                    {
                        await transaccion.RollbackAsync();
                        return Ok(MapearAporteDto(existenteEnBloqueo, pelea.NumeroPelea));
                    }
                }

                if (pelea.Estado != EstadoPelea.Programada)
                {
                    await transaccion.RollbackAsync();
                    return BadRequest("La pelea ya inició o concluyó; no es posible recibir más apuestas.");
                }

                var ahora = DateTimeOffset.UtcNow;
                var errorVentana = await ValidarVentanaPublicaAbiertaAsync(eventoId, pelea, ahora);
                if (errorVentana is not null)
                {
                    await transaccion.CommitAsync();
                    return Conflict(new { mensaje = errorVentana });
                }

                var (galponIdValidado, ventaTaquillaIdValidada) = await ResolverReferenciasPersonaAsync(
                    eventoId,
                    peticion.GalponId,
                    peticion.VentaTaquillaId);
                var ventanaAbiertaId = await ObtenerVentanaAbiertaIdAsync(eventoId, peleaId);

                var nuevoAporte = new AporteApuesta
                {
                    EventoId = eventoId,
                    PeleaId = peleaId,
                    VentanaApuestasId = ventanaAbiertaId,
                    CategoriaApuesta = CategoriaApuesta.VentanaPublica,
                    GalponId = galponIdValidado,
                    VentaTaquillaId = ventaTaquillaIdValidada,
                    Lado = peticion.Lado,
                    NombreApostador = peticion.NombreApostador.Trim(),
                    DocumentoIdentidad = documentoLimpio,
                    Telefono = telefonoLimpio,
                    MontoAportadoSoles = decimal.Round(peticion.MontoSoles, 2),
                    MontoEmparejadoSoles = 0m,
                    MontoReembolsadoSoles = 0m,
                    MontoReembolsoAnticipadoEntregadoSoles = 0m,
                    MontoPremioPagadoSoles = 0m,
                    MontoComisionCobradaSoles = 0m,
                    Estado = EstadoAporteApuesta.Pendiente,
                    MetodoPago = metodoPago,
                    NumeroComprobante = string.IsNullOrWhiteSpace(peticion.NumeroComprobante)
                        ? null
                        : peticion.NumeroComprobante.Trim(),
                    ClaveIdempotencia = claveIdempotencia,
                    UsuarioOperadorId = usuario.Id,
                    NombreUsuarioOperador = usuario.NombreCompleto,
                    FechaRegistro = ahora,
                    Notas = string.IsNullOrWhiteSpace(peticion.Notas) ? null : peticion.Notas.Trim()
                };

                _context.AportesApuestas.Add(nuevoAporte);
                await _context.SaveChangesAsync();

                var ladoOpuesto = peticion.Lado == LadoApuesta.Rojo ? LadoApuesta.Azul : LadoApuesta.Rojo;
                var estadoPendiente = (int)EstadoAporteApuesta.Pendiente;
                var estadoParcial = (int)EstadoAporteApuesta.EmparejadoParcial;
                var ladoOpuestoInt = (int)ladoOpuesto;

                var aportesContrarios = await _context.AportesApuestas
                    .FromSqlInterpolated($@"
                        SELECT * FROM ""AportesApuestas""
                        WHERE ""EmpresaId"" = {usuario.EmpresaId}
                          AND ""PeleaId"" = {peleaId}
                          AND ""Lado"" = {ladoOpuestoInt}
                          AND (""Estado"" = {estadoPendiente} OR ""Estado"" = {estadoParcial})
                          AND ""MontoEmparejadoSoles"" < ""MontoAportadoSoles""
                        ORDER BY ""FechaRegistro"" ASC, ""Id"" ASC
                        FOR UPDATE")
                    .IgnoreQueryFilters()
                    .ToListAsync();

                if (peticion.AporteContraparteId.HasValue)
                {
                    var objetivo = aportesContrarios.FirstOrDefault(a => a.Id == peticion.AporteContraparteId.Value);
                    if (objetivo is null)
                    {
                        await transaccion.RollbackAsync();
                        return BadRequest("La oferta seleccionada ya fue cubierta o no tiene saldo disponible en la esquina contraria.");
                    }

                    if (MotorCalculoApuestas.EsMismaPersona(
                        nuevoAporte.NombreApostador,
                        nuevoAporte.DocumentoIdentidad,
                        objetivo.NombreApostador,
                        objetivo.DocumentoIdentidad))
                    {
                        await transaccion.RollbackAsync();
                        return BadRequest("Un mismo apostador no puede casar contra su propia oferta en la esquina contraria.");
                    }
                }

                var nuevosEmparejamientos = MotorCalculoApuestas.EjecutarCalceFifo(
                    nuevoAporte,
                    aportesContrarios,
                    ahora,
                    peticion.AporteContraparteId,
                    peticion.SoloContraAporteElegido);

                if (nuevosEmparejamientos.Count > 0)
                {
                    _context.EmparejamientosApuestas.AddRange(nuevosEmparejamientos);
                }

                await _context.SaveChangesAsync();
                await transaccion.CommitAsync();

                _transmisionesApuestas.Publicar(eventoId, "AporteRegistrado", peleaId);

                var nombresContrapartes = nuevosEmparejamientos
                    .Select(e =>
                    {
                        var idOtro = nuevoAporte.Lado == LadoApuesta.Rojo ? e.AporteAzulId : e.AporteRojoId;
                        return aportesContrarios.FirstOrDefault(a => a.Id == idOtro)?.NombreApostador;
                    })
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .Cast<string>()
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                var dto = MapearAporteDto(nuevoAporte, pelea.NumeroPelea, null, nombresContrapartes);
                return CreatedAtAction(nameof(ObtenerApuestasPelea), new { eventoId, peleaId }, dto);
            }
            catch (DbUpdateException) when (claveIdempotencia is not null)
            {
                await transaccion.RollbackAsync();
                _context.ChangeTracker.Clear();
                var existente = await _context.AportesApuestas
                    .AsNoTracking()
                    .FirstOrDefaultAsync(a => a.EventoId == eventoId && a.ClaveIdempotencia == claveIdempotencia);
                if (existente is null)
                {
                    throw;
                }

                var numeroPeleaExistente = await _context.PeleasCombate
                    .AsNoTracking()
                    .Where(p => p.Id == existente.PeleaId)
                    .Select(p => p.NumeroPelea)
                    .FirstOrDefaultAsync();
                return Ok(MapearAporteDto(existente, numeroPeleaExistente));
            }
            catch
            {
                await transaccion.RollbackAsync();
                throw;
            }
        }

        // =========================================================================
        // 3.0.1 Registrar pacto directo 1 vs 1 (dos personas frente a frente)
        // =========================================================================
        [RolesPermitidos(RolUsuario.OperadorApuestas, RolUsuario.Administrador)]
        [HttpPost("peleas/{peleaId:int}/pactos-directos")]
        public async Task<ActionResult<PactoApuestaDto>> RegistrarPactoDirecto(
            int eventoId,
            int peleaId,
            [FromBody] PeticionRegistrarPactoDirectoDto peticion)
        {
            var usuario = ObtenerUsuarioAutenticado();
            if (usuario is null)
            {
                return Unauthorized(new { mensaje = "La sesión no es válida o ha vencido." });
            }

            var errorRojo = ValidarParticipantePacto(peticion.Rojo, "Roja");
            if (errorRojo is not null)
            {
                return BadRequest(errorRojo);
            }

            var errorAzul = ValidarParticipantePacto(peticion.Azul, "Azul");
            if (errorAzul is not null)
            {
                return BadRequest(errorAzul);
            }

            var montoRojo = decimal.Round(peticion.Rojo.MontoSoles, 2);
            var montoAzul = decimal.Round(peticion.Azul.MontoSoles, 2);

            if (!peticion.EsGabela && montoRojo != montoAzul)
            {
                return BadRequest("En un pacto a la par, ambos apostadores deben aportar el mismo monto. Active la opción Gabela si desean apostar montos distintos.");
            }

            if (MotorCalculoApuestas.EsMismaPersona(
                peticion.Rojo.NombreApostador,
                peticion.Rojo.DocumentoIdentidad,
                peticion.Azul.NombreApostador,
                peticion.Azul.DocumentoIdentidad))
            {
                return BadRequest("No se puede registrar un pacto donde la misma persona apuesta en la esquina Roja y Azul.");
            }

            var claveIdempotencia = string.IsNullOrWhiteSpace(peticion.ClaveIdempotencia)
                ? null
                : peticion.ClaveIdempotencia.Trim();

            if (claveIdempotencia is not null && claveIdempotencia.Length > LongitudMaximaClaveIdempotencia)
            {
                return BadRequest("La clave de idempotencia excede la longitud permitida.");
            }

            if (claveIdempotencia is not null)
            {
                var pactoExistente = await BuscarPactoPorIdempotenciaDtoAsync(eventoId, claveIdempotencia);
                if (pactoExistente is not null)
                {
                    return Ok(pactoExistente);
                }
            }

            var evento = await _context.EventosGallera
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == eventoId);
            if (evento is null)
            {
                return NotFound("El evento no fue encontrado.");
            }

            if (evento.Estado == EstadoEvento.Finalizado)
            {
                return BadRequest("El evento ya fue finalizado; no se admiten nuevos pactos de apuesta.");
            }

            using var transaccion = await _context.Database.BeginTransactionAsync();
            try
            {
                var pelea = await ObtenerPeleaParaActualizacionAsync(eventoId, peleaId, usuario.EmpresaId);
                if (pelea is null)
                {
                    await transaccion.RollbackAsync();
                    return NotFound("La pelea especificada no existe en este evento.");
                }

                if (claveIdempotencia is not null)
                {
                    var pactoExistenteEnBloqueo = await BuscarPactoPorIdempotenciaDtoAsync(eventoId, claveIdempotencia);
                    if (pactoExistenteEnBloqueo is not null)
                    {
                        await transaccion.RollbackAsync();
                        return Ok(pactoExistenteEnBloqueo);
                    }
                }

                if (pelea.Estado != EstadoPelea.Programada)
                {
                    await transaccion.RollbackAsync();
                    return BadRequest("La pelea ya inició o concluyó; seleccione una pelea futura programada para registrar apuestas.");
                }

                var ahora = DateTimeOffset.UtcNow;
                var errorVentana = await ValidarVentanaPublicaAbiertaAsync(eventoId, pelea, ahora);
                if (errorVentana is not null)
                {
                    await transaccion.CommitAsync();
                    return Conflict(new { mensaje = errorVentana });
                }

                var (galponRojaId, taquillaRojaId) = await ResolverReferenciasPersonaAsync(
                    eventoId,
                    peticion.Rojo.GalponId,
                    peticion.Rojo.VentaTaquillaId);
                var (galponAzulId, taquillaAzulId) = await ResolverReferenciasPersonaAsync(
                    eventoId,
                    peticion.Azul.GalponId,
                    peticion.Azul.VentaTaquillaId);

                var esGabelaReal = montoRojo != montoAzul;
                var ventanaAbiertaId = await ObtenerVentanaAbiertaIdAsync(eventoId, peleaId);

                var pacto = new PactoApuesta
                {
                    EventoId = eventoId,
                    PeleaId = peleaId,
                    VentanaApuestasId = ventanaAbiertaId,
                    CodigoPacto = "PAC-PENDIENTE",
                    Modalidad = ModalidadApuesta.PactoDirecto,
                    CategoriaApuesta = CategoriaApuesta.VentanaPublica,
                    GalponRojaId = galponRojaId,
                    GalponAzulId = galponAzulId,
                    EsGabela = esGabelaReal,
                    MontoTotalRojoSoles = montoRojo,
                    MontoTotalAzulSoles = montoAzul,
                    Estado = EstadoPactoApuesta.Vigente,
                    ClaveIdempotencia = claveIdempotencia,
                    UsuarioOperadorId = usuario.Id,
                    NombreUsuarioOperador = usuario.NombreCompleto,
                    FechaRegistro = ahora,
                    Notas = string.IsNullOrWhiteSpace(peticion.Notas) ? null : peticion.Notas.Trim()
                };

                _context.PactosApuesta.Add(pacto);
                await _context.SaveChangesAsync();

                pacto.CodigoPacto = $"PAC-{pacto.Id:D6}";

                var aporteRojo = CrearEntidadAporteDesdeParticipante(
                    eventoId,
                    peleaId,
                    pacto.Id,
                    ModalidadApuesta.PactoDirecto,
                    LadoApuesta.Rojo,
                    peticion.Rojo,
                    usuario.Id,
                    usuario.NombreCompleto,
                    ahora,
                    galponRojaId,
                    taquillaRojaId,
                    ventanaAbiertaId);

                var aporteAzul = CrearEntidadAporteDesdeParticipante(
                    eventoId,
                    peleaId,
                    pacto.Id,
                    ModalidadApuesta.PactoDirecto,
                    LadoApuesta.Azul,
                    peticion.Azul,
                    usuario.Id,
                    usuario.NombreCompleto,
                    ahora,
                    galponAzulId,
                    taquillaAzulId,
                    ventanaAbiertaId);

                _context.AportesApuestas.Add(aporteRojo);
                _context.AportesApuestas.Add(aporteAzul);
                await _context.SaveChangesAsync();

                var emparejamiento = MotorCalculoApuestas.EjecutarCalcePactoDirecto(
                    aporteRojo,
                    aporteAzul,
                    pacto.Id,
                    ahora);

                _context.EmparejamientosApuestas.Add(emparejamiento);
                await _context.SaveChangesAsync();
                await transaccion.CommitAsync();

                _transmisionesApuestas.Publicar(eventoId, "PactoRegistrado", peleaId);

                var dto = ArmarPactoDto(
                    pacto,
                    pelea.NumeroPelea,
                    new List<AporteApuesta> { aporteRojo, aporteAzul },
                    new List<EmparejamientoApuesta> { emparejamiento });

                return CreatedAtAction(nameof(ObtenerApuestasPelea), new { eventoId, peleaId }, dto);
            }
            catch (InvalidOperationException ex)
            {
                await transaccion.RollbackAsync();
                return BadRequest(ex.Message);
            }
            catch (DbUpdateException) when (claveIdempotencia is not null)
            {
                await transaccion.RollbackAsync();
                _context.ChangeTracker.Clear();
                var pactoExistente = await BuscarPactoPorIdempotenciaDtoAsync(eventoId, claveIdempotencia);
                if (pactoExistente is null)
                {
                    throw;
                }

                return Ok(pactoExistente);
            }
            catch
            {
                await transaccion.RollbackAsync();
                throw;
            }
        }

        // =========================================================================
        // 3.0.2 Registrar pacto grupal (1 vs Varios o Varios vs Varios)
        // =========================================================================
        [RolesPermitidos(RolUsuario.OperadorApuestas, RolUsuario.Administrador)]
        [HttpPost("peleas/{peleaId:int}/pactos-grupales")]
        public async Task<ActionResult<PactoApuestaDto>> RegistrarPactoGrupal(
            int eventoId,
            int peleaId,
            [FromBody] PeticionRegistrarPactoGrupalDto peticion)
        {
            var usuario = ObtenerUsuarioAutenticado();
            if (usuario is null)
            {
                return Unauthorized(new { mensaje = "La sesión no es válida o ha vencido." });
            }

            if (peticion.ParticipantesRojo.Count == 0 || peticion.ParticipantesAzul.Count == 0)
            {
                return BadRequest("Debe registrar al menos un apostador en la esquina Roja y al menos uno en la esquina Azul.");
            }

            if (peticion.ParticipantesRojo.Count > 30 || peticion.ParticipantesAzul.Count > 30)
            {
                return BadRequest("Un pacto grupal admite como máximo 30 participantes por esquina.");
            }

            for (var idx = 0; idx < peticion.ParticipantesRojo.Count; idx++)
            {
                var error = ValidarParticipantePacto(peticion.ParticipantesRojo[idx], $"Roja #{idx + 1}");
                if (error is not null)
                {
                    return BadRequest(error);
                }
            }

            for (var idx = 0; idx < peticion.ParticipantesAzul.Count; idx++)
            {
                var error = ValidarParticipantePacto(peticion.ParticipantesAzul[idx], $"Azul #{idx + 1}");
                if (error is not null)
                {
                    return BadRequest(error);
                }
            }

            foreach (var rojo in peticion.ParticipantesRojo)
            {
                foreach (var azul in peticion.ParticipantesAzul)
                {
                    if (MotorCalculoApuestas.EsMismaPersona(
                        rojo.NombreApostador,
                        rojo.DocumentoIdentidad,
                        azul.NombreApostador,
                        azul.DocumentoIdentidad))
                    {
                        return BadRequest($"El apostador '{rojo.NombreApostador.Trim()}' no puede figurar simultáneamente en la esquina Roja y Azul.");
                    }
                }
            }

            var totalRojo = decimal.Round(peticion.ParticipantesRojo.Sum(p => decimal.Round(p.MontoSoles, 2)), 2);
            var totalAzul = decimal.Round(peticion.ParticipantesAzul.Sum(p => decimal.Round(p.MontoSoles, 2)), 2);
            if (totalRojo != totalAzul)
            {
                return BadRequest($"El monto total de la esquina Roja (S/ {totalRojo:0.00}) debe coincidir con la esquina Azul (S/ {totalAzul:0.00}).");
            }

            var claveIdempotencia = string.IsNullOrWhiteSpace(peticion.ClaveIdempotencia)
                ? null
                : peticion.ClaveIdempotencia.Trim();

            if (claveIdempotencia is not null && claveIdempotencia.Length > LongitudMaximaClaveIdempotencia)
            {
                return BadRequest("La clave de idempotencia excede la longitud permitida.");
            }

            if (claveIdempotencia is not null)
            {
                var pactoExistente = await BuscarPactoPorIdempotenciaDtoAsync(eventoId, claveIdempotencia);
                if (pactoExistente is not null)
                {
                    return Ok(pactoExistente);
                }
            }

            var evento = await _context.EventosGallera
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == eventoId);
            if (evento is null)
            {
                return NotFound("El evento no fue encontrado.");
            }

            if (evento.Estado == EstadoEvento.Finalizado)
            {
                return BadRequest("El evento ya fue finalizado; no se admiten nuevos pactos de apuesta.");
            }

            using var transaccion = await _context.Database.BeginTransactionAsync();
            try
            {
                var pelea = await ObtenerPeleaParaActualizacionAsync(eventoId, peleaId, usuario.EmpresaId);
                if (pelea is null)
                {
                    await transaccion.RollbackAsync();
                    return NotFound("La pelea especificada no existe en este evento.");
                }

                if (claveIdempotencia is not null)
                {
                    var pactoExistenteEnBloqueo = await BuscarPactoPorIdempotenciaDtoAsync(eventoId, claveIdempotencia);
                    if (pactoExistenteEnBloqueo is not null)
                    {
                        await transaccion.RollbackAsync();
                        return Ok(pactoExistenteEnBloqueo);
                    }
                }

                if (pelea.Estado != EstadoPelea.Programada)
                {
                    await transaccion.RollbackAsync();
                    return BadRequest("La pelea ya inició o concluyó; seleccione una pelea futura programada para registrar apuestas.");
                }

                var ahora = DateTimeOffset.UtcNow;
                var errorVentana = await ValidarVentanaPublicaAbiertaAsync(eventoId, pelea, ahora);
                if (errorVentana is not null)
                {
                    await transaccion.CommitAsync();
                    return Conflict(new { mensaje = errorVentana });
                }

                var modalidad = peticion.ParticipantesRojo.Count == 1 && peticion.ParticipantesAzul.Count == 1
                    ? ModalidadApuesta.PactoDirecto
                    : ModalidadApuesta.PactoGrupal;
                var ventanaAbiertaId = await ObtenerVentanaAbiertaIdAsync(eventoId, peleaId);

                var pacto = new PactoApuesta
                {
                    EventoId = eventoId,
                    PeleaId = peleaId,
                    VentanaApuestasId = ventanaAbiertaId,
                    CodigoPacto = "PAC-PENDIENTE",
                    Modalidad = modalidad,
                    CategoriaApuesta = CategoriaApuesta.VentanaPublica,
                    EsGabela = false,
                    MontoTotalRojoSoles = totalRojo,
                    MontoTotalAzulSoles = totalAzul,
                    Estado = EstadoPactoApuesta.Vigente,
                    ClaveIdempotencia = claveIdempotencia,
                    UsuarioOperadorId = usuario.Id,
                    NombreUsuarioOperador = usuario.NombreCompleto,
                    FechaRegistro = ahora,
                    Notas = string.IsNullOrWhiteSpace(peticion.Notas) ? null : peticion.Notas.Trim()
                };

                _context.PactosApuesta.Add(pacto);
                await _context.SaveChangesAsync();

                pacto.CodigoPacto = $"PAC-{pacto.Id:D6}";

                var galponesValidasEvento = (await _context.Galpones
                    .AsNoTracking()
                    .Where(t => t.EventoId == eventoId)
                    .Select(t => t.Id)
                    .ToListAsync())
                    .ToHashSet();
                var ventasValidasEvento = (await _context.VentasTaquilla
                    .AsNoTracking()
                    .Where(v => v.EventoId == eventoId)
                    .Select(v => v.Id)
                    .ToListAsync())
                    .ToHashSet();

                var aportesRojos = peticion.ParticipantesRojo
                    .Select(p => CrearEntidadAporteDesdeParticipante(
                        eventoId,
                        peleaId,
                        pacto.Id,
                        modalidad,
                        LadoApuesta.Rojo,
                        p,
                        usuario.Id,
                        usuario.NombreCompleto,
                        ahora,
                        p.GalponId.HasValue && galponesValidasEvento.Contains(p.GalponId.Value) ? p.GalponId : null,
                        p.VentaTaquillaId.HasValue && ventasValidasEvento.Contains(p.VentaTaquillaId.Value) ? p.VentaTaquillaId : null,
                        ventanaAbiertaId))
                    .ToList();

                var aportesAzules = peticion.ParticipantesAzul
                    .Select(p => CrearEntidadAporteDesdeParticipante(
                        eventoId,
                        peleaId,
                        pacto.Id,
                        modalidad,
                        LadoApuesta.Azul,
                        p,
                        usuario.Id,
                        usuario.NombreCompleto,
                        ahora,
                        p.GalponId.HasValue && galponesValidasEvento.Contains(p.GalponId.Value) ? p.GalponId : null,
                        p.VentaTaquillaId.HasValue && ventasValidasEvento.Contains(p.VentaTaquillaId.Value) ? p.VentaTaquillaId : null,
                        ventanaAbiertaId))
                    .ToList();

                _context.AportesApuestas.AddRange(aportesRojos);
                _context.AportesApuestas.AddRange(aportesAzules);
                await _context.SaveChangesAsync();

                var emparejamientos = MotorCalculoApuestas.EjecutarCalcePactoGrupal(
                    aportesRojos,
                    aportesAzules,
                    pacto.Id,
                    ahora);

                foreach (var emp in emparejamientos)
                {
                    emp.Modalidad = modalidad;
                }

                foreach (var ap in aportesRojos.Concat(aportesAzules))
                {
                    ap.ModalidadRegistro = modalidad;
                }

                _context.EmparejamientosApuestas.AddRange(emparejamientos);
                await _context.SaveChangesAsync();
                await transaccion.CommitAsync();

                _transmisionesApuestas.Publicar(eventoId, "PactoRegistrado", peleaId);

                var dto = ArmarPactoDto(
                    pacto,
                    pelea.NumeroPelea,
                    aportesRojos.Concat(aportesAzules).ToList(),
                    emparejamientos);

                return CreatedAtAction(nameof(ObtenerApuestasPelea), new { eventoId, peleaId }, dto);
            }
            catch (InvalidOperationException ex)
            {
                await transaccion.RollbackAsync();
                return BadRequest(ex.Message);
            }
            catch (DbUpdateException) when (claveIdempotencia is not null)
            {
                await transaccion.RollbackAsync();
                _context.ChangeTracker.Clear();
                var pactoExistente = await BuscarPactoPorIdempotenciaDtoAsync(eventoId, claveIdempotencia);
                if (pactoExistente is null)
                {
                    throw;
                }

                return Ok(pactoExistente);
            }
            catch
            {
                await transaccion.RollbackAsync();
                throw;
            }
        }

        // =========================================================================
        // 3.0.3 Anular un pacto completo por mutuo acuerdo antes de la suelta
        // =========================================================================
        [RolesPermitidos(RolUsuario.OperadorApuestas, RolUsuario.Administrador)]
        [HttpPost("peleas/{peleaId:int}/pactos/{pactoId:int}/anular")]
        public async Task<ActionResult<PactoApuestaDto>> AnularPacto(
            int eventoId,
            int peleaId,
            int pactoId,
            [FromBody] PeticionAnularPactoDto? peticion)
        {
            var usuario = ObtenerUsuarioAutenticado();
            if (usuario is null)
            {
                return Unauthorized(new { mensaje = "La sesión no es válida o ha vencido." });
            }

            var eventoAnularPacto = await _context.EventosGallera
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == eventoId);
            if (eventoAnularPacto is null)
            {
                return NotFound("El evento no fue encontrado.");
            }
            if (eventoAnularPacto.Estado == EstadoEvento.Finalizado)
            {
                return BadRequest("No se pueden anular pactos en un evento finalizado.");
            }

            using var transaccion = await _context.Database.BeginTransactionAsync();
            try
            {
                var pelea = await ObtenerPeleaParaActualizacionAsync(eventoId, peleaId, usuario.EmpresaId);
                if (pelea is null)
                {
                    await transaccion.RollbackAsync();
                    return NotFound("La pelea especificada no existe en este evento.");
                }

                var pacto = await ObtenerPactoParaActualizacionAsync(eventoId, peleaId, pactoId, usuario.EmpresaId);
                if (pacto is null)
                {
                    await transaccion.RollbackAsync();
                    return NotFound("El pacto de apuesta no fue encontrado.");
                }

                var aportesPacto = await _context.AportesApuestas
                    .Where(a => a.PeleaId == peleaId && a.PactoApuestaId == pactoId)
                    .ToListAsync();

                var emparejamientosPacto = await _context.EmparejamientosApuestas
                    .Where(e => e.PeleaId == peleaId && e.PactoApuestaId == pactoId)
                    .ToListAsync();

                MotorCalculoApuestas.AnularPacto(
                    pacto,
                    pelea,
                    aportesPacto,
                    emparejamientosPacto,
                    usuario.NombreCompleto,
                    peticion?.Motivo ?? string.Empty,
                    DateTimeOffset.UtcNow);
                pacto.UsuarioAnulacionId = usuario.Id;
                foreach (var ap in aportesPacto)
                {
                    ap.Notas = TruncarTextoOpcional(ap.Notas, 500);
                }

                await _context.SaveChangesAsync();
                await transaccion.CommitAsync();

                _transmisionesApuestas.Publicar(eventoId, "PactoAnulado", peleaId);

                return Ok(ArmarPactoDto(pacto, pelea.NumeroPelea, aportesPacto, emparejamientosPacto));
            }
            catch (InvalidOperationException ex)
            {
                await transaccion.RollbackAsync();
                return BadRequest(ex.Message);
            }
            catch
            {
                await transaccion.RollbackAsync();
                throw;
            }
        }

        // =========================================================================
        // 3.1 Anular un aporte pendiente (sin calces) antes del inicio de la pelea
        // =========================================================================
        [RolesPermitidos(RolUsuario.OperadorApuestas, RolUsuario.Administrador)]
        [HttpPost("peleas/{peleaId:int}/aportes/{aporteId:int}/anular")]
        public async Task<ActionResult<AporteApuestaDto>> AnularAporte(
            int eventoId,
            int peleaId,
            int aporteId,
            [FromBody] PeticionAnularAporteDto? peticion)
        {
            var usuario = ObtenerUsuarioAutenticado();
            if (usuario is null)
            {
                return Unauthorized(new { mensaje = "La sesión no es válida o ha vencido." });
            }

            var eventoAnularAporte = await _context.EventosGallera
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == eventoId);
            if (eventoAnularAporte is null)
            {
                return NotFound("El evento no fue encontrado.");
            }
            if (eventoAnularAporte.Estado == EstadoEvento.Finalizado)
            {
                return BadRequest("No se pueden anular aportes en un evento finalizado.");
            }

            using var transaccion = await _context.Database.BeginTransactionAsync();
            try
            {
                var pelea = await ObtenerPeleaParaActualizacionAsync(eventoId, peleaId, usuario.EmpresaId);

                if (pelea is null)
                {
                    await transaccion.RollbackAsync();
                    return NotFound("La pelea especificada no existe en este evento.");
                }

                var aporte = await ObtenerAporteParaActualizacionAsync(eventoId, peleaId, aporteId, usuario.EmpresaId);

                if (aporte is null)
                {
                    await transaccion.RollbackAsync();
                    return NotFound("El aporte no fue encontrado.");
                }

                if (pelea.Estado != EstadoPelea.Programada)
                {
                    await transaccion.RollbackAsync();
                    return BadRequest("No se puede anular un aporte cuando la pelea ya inició o concluyó.");
                }

                if (aporte.Estado == EstadoAporteApuesta.Cancelado)
                {
                    await transaccion.RollbackAsync();
                    return BadRequest("El aporte ya se encuentra anulado.");
                }

                if (aporte.PactoApuestaId.HasValue)
                {
                    await transaccion.RollbackAsync();
                    return BadRequest("Este aporte forma parte de un pacto entre apostadores. Use la opción 'Anular pacto' para cancelar ambos lados antes del inicio de la pelea.");
                }

                if (aporte.Estado != EstadoAporteApuesta.Pendiente || aporte.MontoEmparejadoSoles > 0m)
                {
                    await transaccion.RollbackAsync();
                    return BadRequest("Solo se pueden anular aportes sin calces (estado En espera).");
                }

                var tieneCalces = await _context.EmparejamientosApuestas
                    .AnyAsync(e => e.AporteRojoId == aporte.Id || e.AporteAzulId == aporte.Id);

                if (tieneCalces)
                {
                    await transaccion.RollbackAsync();
                    return BadRequest("El aporte ya tiene emparejamientos registrados y no puede anularse.");
                }

                var motivo = string.IsNullOrWhiteSpace(peticion?.Motivo)
                    ? "Sin motivo especificado"
                    : peticion!.Motivo!.Trim();

                var marca = $"[ANULADO POR: {usuario.NombreCompleto} - {MotorCalculoApuestas.FormatearHoraLima(DateTimeOffset.UtcNow)}] Motivo: {motivo}";
                aporte.Notas = ConcatenarNotaSegura(aporte.Notas, marca);
                aporte.Estado = EstadoAporteApuesta.Cancelado;

                await _context.SaveChangesAsync();
                await transaccion.CommitAsync();

                _transmisionesApuestas.Publicar(eventoId, "AporteAnulado", peleaId);
                return Ok(MapearAporteDto(aporte, pelea.NumeroPelea));
            }
            catch
            {
                await transaccion.RollbackAsync();
                throw;
            }
        }

        // =========================================================================
        // 3.2 Devolver anticipadamente saldo sin calce cuando la pelea ya inició
        // =========================================================================
        [RolesPermitidos(RolUsuario.OperadorApuestas, RolUsuario.Administrador)]
        [HttpPost("peleas/{peleaId:int}/aportes/{aporteId:int}/devolver-sin-calce")]
        public async Task<ActionResult<AporteApuestaDto>> DevolverSinCalce(
            int eventoId,
            int peleaId,
            int aporteId)
        {
            var usuario = ObtenerUsuarioAutenticado();
            if (usuario is null)
            {
                return Unauthorized(new { mensaje = "La sesión no es válida o ha vencido." });
            }

            var eventoDevolver = await _context.EventosGallera
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == eventoId);
            if (eventoDevolver is null)
            {
                return NotFound("El evento no fue encontrado.");
            }
            if (eventoDevolver.Estado == EstadoEvento.Finalizado)
            {
                return BadRequest("No se pueden registrar devoluciones en un evento finalizado.");
            }

            using var transaccion = await _context.Database.BeginTransactionAsync();
            try
            {
                var ahora = DateTimeOffset.UtcNow;
                var errorBloqueo = await ValidarPagosNoBloqueadosEnTransaccionAsync(eventoId, ahora);
                if (errorBloqueo is not null)
                {
                    await transaccion.CommitAsync();
                    return Conflict(new { mensaje = errorBloqueo });
                }

                var pelea = await ObtenerPeleaParaActualizacionAsync(eventoId, peleaId, usuario.EmpresaId);

                if (pelea is null)
                {
                    await transaccion.RollbackAsync();
                    return NotFound("La pelea especificada no existe en este evento.");
                }

                var aporte = await ObtenerAporteParaActualizacionAsync(eventoId, peleaId, aporteId, usuario.EmpresaId);

                if (aporte is null)
                {
                    await transaccion.RollbackAsync();
                    return NotFound("El aporte no fue encontrado.");
                }

                MotorCalculoApuestas.AplicarReembolsoAnticipado(
                    aporte,
                    pelea,
                    usuario.NombreCompleto,
                    ahora);
                aporte.UsuarioReembolsoAnticipadoId = usuario.Id;
                aporte.Notas = TruncarTextoOpcional(aporte.Notas, 500);

                if (aporte.Entregado && !aporte.UsuarioEntregaId.HasValue)
                {
                    aporte.UsuarioEntregaId = usuario.Id;
                }

                await _context.SaveChangesAsync();
                await transaccion.CommitAsync();

                _transmisionesApuestas.Publicar(eventoId, "ReembolsoAnticipado", peleaId);
                return Ok(MapearAporteDto(aporte, pelea.NumeroPelea));
            }
            catch (InvalidOperationException ex)
            {
                await transaccion.RollbackAsync();
                return BadRequest(ex.Message);
            }
            catch
            {
                await transaccion.RollbackAsync();
                throw;
            }
        }

        // =========================================================================
        // 4. Liquidar apuestas con el resultado oficial dictado por el Juez
        // =========================================================================
        [RolesPermitidos(RolUsuario.OperadorApuestas, RolUsuario.Administrador)]
        [HttpPost("peleas/{peleaId:int}/liquidar")]
        public async Task<ActionResult<ResultadoLiquidacionApuestasDto>> LiquidarApuestasPelea(int eventoId, int peleaId)
        {
            var usuario = ObtenerUsuarioAutenticado();
            if (usuario is null)
            {
                return Unauthorized(new { mensaje = "La sesión no es válida o ha vencido." });
            }

            var evento = await _context.EventosGallera
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == eventoId);

            if (evento is null)
            {
                return NotFound("El evento no fue encontrado.");
            }

            if (evento.Estado == EstadoEvento.Finalizado)
            {
                return BadRequest("No se pueden liquidar apuestas en un evento finalizado.");
            }

            using var transaccion = await _context.Database.BeginTransactionAsync();
            try
            {
                var pelea = await ObtenerPeleaParaActualizacionAsync(eventoId, peleaId, usuario.EmpresaId);

                if (pelea is null)
                {
                    await transaccion.RollbackAsync();
                    return NotFound("La pelea especificada no existe en este evento.");
                }

                var emparejamientos = await _context.EmparejamientosApuestas
                    .Where(e => e.PeleaId == peleaId)
                    .ToListAsync();

                var aportes = await _context.AportesApuestas
                    .Where(a => a.PeleaId == peleaId)
                    .OrderBy(a => a.FechaRegistro)
                    .ThenBy(a => a.Id)
                    .ToListAsync();

                if (aportes.Count == 0)
                {
                    await transaccion.RollbackAsync();
                    return BadRequest("Esta pelea no registra apuestas para liquidar.");
                }

                var resultado = MotorCalculoApuestas.LiquidarPelea(
                    pelea,
                    evento,
                    aportes,
                    emparejamientos,
                    usuario.NombreCompleto,
                    DateTimeOffset.UtcNow);

                var pactosVigentes = await _context.PactosApuesta
                    .Where(p => p.PeleaId == peleaId && p.Estado == EstadoPactoApuesta.Vigente)
                    .ToListAsync();
                foreach (var pacto in pactosVigentes)
                {
                    pacto.Estado = EstadoPactoApuesta.Liquidado;
                }

                await _context.SaveChangesAsync();
                await transaccion.CommitAsync();

                _transmisionesApuestas.Publicar(eventoId, "PeleaLiquidada", peleaId);

                return Ok(new ResultadoLiquidacionApuestasDto
                {
                    PeleaId = peleaId,
                    NumeroPelea = pelea.NumeroPelea,
                    ResultadoOficial = pelea.Resultado,
                    MensajeResultado = resultado.MensajeResultado,
                    TotalEmparejadoSoles = resultado.TotalEmparejadoSoles,
                    ComisionRetenidaSoles = resultado.ComisionRetenidaSoles,
                    TotalPremiosSoles = resultado.TotalPremiosSoles,
                    TotalDevolucionesSoles = resultado.TotalDevolucionesSoles,
                    AportesLiquidados = resultado.AportesLiquidados
                        .Select(a => MapearAporteDto(a, pelea.NumeroPelea))
                        .ToList()
                });
            }
            catch (InvalidOperationException ex)
            {
                await transaccion.RollbackAsync();
                return BadRequest(ex.Message);
            }
            catch
            {
                await transaccion.RollbackAsync();
                throw;
            }
        }

        // =========================================================================
        // 5. Marcar premio o devolución entregado físicamente al participante
        // =========================================================================
        [RolesPermitidos(RolUsuario.OperadorApuestas, RolUsuario.Administrador)]
        [HttpPost("peleas/{peleaId:int}/aportes/{aporteId:int}/marcar-pagado")]
        public async Task<ActionResult<AporteApuestaDto>> MarcarAportePagado(int eventoId, int peleaId, int aporteId)
        {
            var usuario = ObtenerUsuarioAutenticado();
            if (usuario is null)
            {
                return Unauthorized(new { mensaje = "La sesión no es válida o ha vencido." });
            }

            var eventoPagar = await _context.EventosGallera
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == eventoId);
            if (eventoPagar is null)
            {
                return NotFound("El evento no fue encontrado.");
            }
            if (eventoPagar.Estado == EstadoEvento.Finalizado)
            {
                return BadRequest("No se pueden registrar entregas en un evento finalizado.");
            }

            using var transaccion = await _context.Database.BeginTransactionAsync();
            try
            {
                var ahora = DateTimeOffset.UtcNow;
                var errorBloqueo = await ValidarPagosNoBloqueadosEnTransaccionAsync(eventoId, ahora);
                if (errorBloqueo is not null)
                {
                    await transaccion.CommitAsync();
                    return Conflict(new { mensaje = errorBloqueo });
                }

                var peleaDatos = await _context.PeleasCombate
                    .AsNoTracking()
                    .Where(p => p.Id == peleaId && p.EventoId == eventoId)
                    .Select(p => new { p.NumeroPelea, p.Estado })
                    .FirstOrDefaultAsync();

                if (peleaDatos is null)
                {
                    await transaccion.RollbackAsync();
                    return NotFound("La pelea especificada no existe en este evento.");
                }

                if (peleaDatos.Estado != EstadoPelea.Finalizada && peleaDatos.Estado != EstadoPelea.Descalificada)
                {
                    await transaccion.RollbackAsync();
                    return Conflict(new
                    {
                        mensaje = $"Los pagos solo están habilitados para peleas ya finalizadas (la Pelea #{peleaDatos.NumeroPelea} aún no concluye)."
                    });
                }

                var aporte = await ObtenerAporteParaActualizacionAsync(eventoId, peleaId, aporteId, usuario.EmpresaId);

                if (aporte is null)
                {
                    await transaccion.RollbackAsync();
                    return NotFound("El aporte no fue encontrado.");
                }

                if (aporte.Estado != EstadoAporteApuesta.Liquidado && aporte.Estado != EstadoAporteApuesta.Reembolsado)
                {
                    await transaccion.RollbackAsync();
                    return BadRequest("Solo se puede registrar la entrega de aportes ya liquidados.");
                }

                if (aporte.Entregado)
                {
                    await transaccion.RollbackAsync();
                    var fechaTexto = aporte.FechaEntrega.HasValue
                        ? MotorCalculoApuestas.FormatearHoraLima(aporte.FechaEntrega.Value)
                        : "fecha previa";
                    return BadRequest($"La entrega de este aporte ya fue registrada el {fechaTexto} por {aporte.UsuarioEntrega}.");
                }

                var montoPendiente = MotorCalculoApuestas.CalcularPendienteEntrega(aporte);
                if (montoPendiente <= 0m)
                {
                    await transaccion.RollbackAsync();
                    return BadRequest("El aporte no registra premios ni devoluciones pendientes de entrega.");
                }

                aporte.Entregado = true;
                aporte.FechaEntrega = ahora;
                aporte.UsuarioEntregaId = usuario.Id;
                aporte.UsuarioEntrega = usuario.NombreCompleto;

                var marca = $"[ENTREGADO POR: {usuario.NombreCompleto} - {MotorCalculoApuestas.FormatearHoraLima(ahora)}] S/ {montoPendiente:0.00}";
                aporte.Notas = ConcatenarNotaSegura(aporte.Notas, marca);

                var numeroPelea = peleaDatos.NumeroPelea;

                await _context.SaveChangesAsync();
                await transaccion.CommitAsync();

                _transmisionesApuestas.Publicar(eventoId, "EntregaRegistrada", peleaId);
                return Ok(MapearAporteDto(aporte, numeroPelea));
            }
            catch
            {
                await transaccion.RollbackAsync();
                throw;
            }
        }

        // =========================================================================
        // 5.1 Entrega en lote de premios o devoluciones (multi-ticket / apostador)
        // =========================================================================
        [RolesPermitidos(RolUsuario.OperadorApuestas, RolUsuario.Administrador)]
        [HttpPost("entregas-lote")]
        public async Task<ActionResult<ResultadoEntregaLoteApuestasDto>> EntregarEnLote(
            int eventoId,
            [FromBody] PeticionEntregaLoteApuestasDto peticion)
        {
            var usuario = ObtenerUsuarioAutenticado();
            if (usuario is null)
            {
                return Unauthorized(new { mensaje = "La sesión no es válida o ha vencido." });
            }

            var ids = peticion.AporteIds
                .Where(id => id > 0)
                .Distinct()
                .ToArray();

            if (ids.Length == 0 || ids.Length > 100)
            {
                return BadRequest("Seleccione entre 1 y 100 aportes válidos para registrar la entrega.");
            }

            var eventoLote = await _context.EventosGallera
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == eventoId);
            if (eventoLote is null)
            {
                return NotFound("El evento no fue encontrado.");
            }
            if (eventoLote.Estado == EstadoEvento.Finalizado)
            {
                return BadRequest("No se pueden registrar entregas en un evento finalizado.");
            }

            using var transaccion = await _context.Database.BeginTransactionAsync();
            try
            {
                var ahora = DateTimeOffset.UtcNow;
                var errorBloqueo = await ValidarPagosNoBloqueadosEnTransaccionAsync(eventoId, ahora);
                if (errorBloqueo is not null)
                {
                    await transaccion.CommitAsync();
                    return Conflict(new { mensaje = errorBloqueo });
                }

                var aportes = await _context.AportesApuestas
                    .FromSqlInterpolated($@"
                        SELECT * FROM ""AportesApuestas""
                        WHERE ""EmpresaId"" = {usuario.EmpresaId}
                          AND ""EventoId"" = {eventoId}
                          AND ""Id"" = ANY({ids})
                        ORDER BY ""Id"" ASC
                        FOR UPDATE")
                    .IgnoreQueryFilters()
                    .ToListAsync();

                if (aportes.Count != ids.Length)
                {
                    await transaccion.RollbackAsync();
                    return NotFound("Uno o más aportes indicados no existen en el evento.");
                }

                var peleas = await _context.PeleasCombate
                    .AsNoTracking()
                    .Where(p => p.EventoId == eventoId)
                    .ToDictionaryAsync(p => p.Id, p => new { p.NumeroPelea, p.Estado });

                var totalEntregado = 0m;
                var actualizados = new List<AporteApuestaDto>();

                foreach (var aporte in aportes)
                {
                    var montoPendiente = MotorCalculoApuestas.CalcularPendienteEntrega(aporte);
                    if (montoPendiente <= 0m)
                    {
                        continue;
                    }

                    if (!peleas.TryGetValue(aporte.PeleaId, out var peleaInfo)
                        || (peleaInfo.Estado != EstadoPelea.Finalizada && peleaInfo.Estado != EstadoPelea.Descalificada))
                    {
                        await transaccion.RollbackAsync();
                        return Conflict(new
                        {
                            mensaje = $"No se puede entregar el ticket #{aporte.Id} porque su pelea aún no ha finalizado."
                        });
                    }

                    aporte.Entregado = true;
                    aporte.FechaEntrega = ahora;
                    aporte.UsuarioEntregaId = usuario.Id;
                    aporte.UsuarioEntrega = usuario.NombreCompleto;

                    var marca = $"[ENTREGADO EN LOTE POR: {usuario.NombreCompleto} - {MotorCalculoApuestas.FormatearHoraLima(ahora)}] S/ {montoPendiente:0.00}";
                    aporte.Notas = ConcatenarNotaSegura(aporte.Notas, marca);

                    totalEntregado += montoPendiente;
                    actualizados.Add(MapearAporteDto(aporte, peleaInfo.NumeroPelea));
                }

                if (actualizados.Count == 0)
                {
                    await transaccion.RollbackAsync();
                    return BadRequest("Ninguno de los aportes seleccionados tiene saldo pendiente de entrega.");
                }

                await _context.SaveChangesAsync();
                await transaccion.CommitAsync();

                _transmisionesApuestas.Publicar(eventoId, "EntregaRegistrada");

                return Ok(new ResultadoEntregaLoteApuestasDto
                {
                    CantidadEntregada = actualizados.Count,
                    MontoTotalEntregadoSoles = totalEntregado,
                    AportesActualizados = actualizados
                });
            }
            catch
            {
                await transaccion.RollbackAsync();
                throw;
            }
        }

        // =========================================================================
        // 6. Conciliar comisiones de apuestas con Tesorería (por pelea)
        // =========================================================================
        [RolesPermitidos(RolUsuario.OperadorApuestas, RolUsuario.Administrador)]
        [HttpPost("peleas/{peleaId:int}/conciliar-tesoreria")]
        public async Task<ActionResult<MovimientoTesoreriaDto>> ConciliarConTesoreria(
            int eventoId,
            int peleaId,
            [FromBody] PeticionConciliarTesoreriaDto peticion)
        {
            var usuario = ObtenerUsuarioAutenticado();
            if (usuario is null)
            {
                return Unauthorized(new { mensaje = "La sesión no es válida o ha vencido." });
            }

            var pelea = await _context.PeleasCombate
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == peleaId && p.EventoId == eventoId);
            if (pelea is null)
            {
                return NotFound("La pelea especificada no existe en este evento.");
            }

            var eventoConciliacion = await _context.EventosGallera
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == eventoId);

            if (eventoConciliacion is null)
            {
                return NotFound("El evento no fue encontrado.");
            }

            if (eventoConciliacion.Estado == EstadoEvento.Finalizado)
            {
                return BadRequest("No se pueden conciliar comisiones de un evento finalizado.");
            }

            var metodoPago = string.IsNullOrWhiteSpace(peticion.MetodoPago)
                ? "Efectivo"
                : peticion.MetodoPago.Trim();

            if (!CatalogosTesoreria.EsMetodoPagoValido(metodoPago))
            {
                return BadRequest("El medio de pago indicado no pertenece al catálogo permitido.");
            }

            var aportesLiquidados = await _context.AportesApuestas
                .AsNoTracking()
                .Where(a => a.PeleaId == peleaId
                    && (a.Estado == EstadoAporteApuesta.Liquidado || a.Estado == EstadoAporteApuesta.Reembolsado))
                .ToListAsync();

            var emparejamientosLiquidados = await _context.EmparejamientosApuestas
                .AsNoTracking()
                .Where(e => e.PeleaId == peleaId && e.Estado == EstadoEmparejamientoApuesta.Liquidado)
                .ToListAsync();

            if (aportesLiquidados.Count == 0 && emparejamientosLiquidados.Count == 0)
            {
                return BadRequest("No existen apuestas liquidadas en esta pelea para conciliar con Tesorería.");
            }

            var comisionTotal = aportesLiquidados.Count > 0
                ? aportesLiquidados.Sum(a => a.MontoComisionCobradaSoles)
                : emparejamientosLiquidados.Sum(e => e.MontoComisionSoles);

            if (comisionTotal <= 0m)
            {
                return BadRequest("El monto de comisiones retenidas es cero.");
            }

            var conceptoEsperado = ConceptoConciliacion(pelea.NumeroPelea);
            var ahora = DateTimeOffset.UtcNow;
            var rolEtiqueta = JerarquiaRoles.ObtenerEtiquetaRol(usuario.Rol);

            MovimientoTesoreria movimiento;
            await using var transaccion = await _context.Database.BeginTransactionAsync();
            try
            {
                await _context.EventosGallera
                    .FromSqlInterpolated($@"
                        SELECT *
                        FROM ""EventosGallera""
                        WHERE ""Id"" = {eventoId}
                          AND ""EmpresaId"" = {usuario.EmpresaId}
                        FOR UPDATE")
                    .FirstOrDefaultAsync();

                var yaConciliado = await _context.MovimientosTesoreria
                    .AnyAsync(m => m.EventoId == eventoId
                        && m.Categoria == CatalogosTesoreria.CategoriaComisionApuestas
                        && (m.PeleaId == peleaId || m.Concepto == conceptoEsperado)
                        && !m.Anulado);

                if (yaConciliado)
                {
                    await transaccion.RollbackAsync();
                    return Conflict(new
                    {
                        mensaje = $"Las comisiones de la Pelea #{pelea.NumeroPelea} ya han sido conciliadas en Tesorería."
                    });
                }

                movimiento = new MovimientoTesoreria
                {
                    EmpresaId = eventoConciliacion.EmpresaId,
                    EventoId = eventoId,
                    PeleaId = peleaId,
                    Tipo = TipoMovimientoTesoreria.Ingreso,
                    Categoria = CatalogosTesoreria.CategoriaComisionApuestas,
                    Concepto = conceptoEsperado,
                    MontoSoles = comisionTotal,
                    MetodoPago = metodoPago,
                    NumeroComprobante = string.IsNullOrWhiteSpace(peticion.NumeroComprobante)
                        ? null
                        : TruncarTexto(peticion.NumeroComprobante.Trim(), 80),
                    UsuarioResponsableId = usuario.Id,
                    NombreUsuarioResponsable = TruncarTexto($"{usuario.NombreCompleto} ({usuario.Rol})", 100),
                    RolResponsable = TruncarTexto(rolEtiqueta, 40),
                    FechaRegistro = ahora
                };

                _context.MovimientosTesoreria.Add(movimiento);
                await _context.SaveChangesAsync();

                _context.BitacoraTesoreria.Add(new BitacoraTesoreria
                {
                    EmpresaId = eventoConciliacion.EmpresaId,
                    EventoId = eventoId,
                    AperturaCajaId = null,
                    TipoAccion = AccionesBitacoraTesoreria.Ingreso,
                    EntidadAfectada = "MovimientoTesoreria",
                    EntidadId = movimiento.Id,
                    EntidadOrigenId = null,
                    MontoSoles = comisionTotal,
                    MetodoPago = metodoPago,
                    Detalle = TruncarTexto(
                        $"Conciliación de comisiones de apuestas - Pelea #{pelea.NumeroPelea} por S/ {comisionTotal:N2} vía {metodoPago}.",
                        600),
                    UsuarioResponsableId = usuario.Id,
                    NombreUsuarioResponsable = TruncarTexto(usuario.NombreUsuario, 50),
                    NombreCompletoResponsable = TruncarTexto(usuario.NombreCompleto, 120),
                    RolResponsable = TruncarTexto(rolEtiqueta, 40),
                    FechaRegistro = ahora
                });

                await _context.SaveChangesAsync();
                await transaccion.CommitAsync();
            }
            catch (DbUpdateException)
            {
                await transaccion.RollbackAsync();
                return Conflict($"Las comisiones de la Pelea #{pelea.NumeroPelea} ya han sido conciliadas en Tesorería.");
            }
            catch
            {
                await transaccion.RollbackAsync();
                throw;
            }

            _transmisionesApuestas.Publicar(eventoId, "ConciliacionTesoreria", peleaId);

            return Ok(MapearMovimientoTesoreriaDto(movimiento));
        }

        // =========================================================================
        // 6.1 Conciliar todas las peleas pendientes con Tesorería en lote
        // =========================================================================
        [RolesPermitidos(RolUsuario.OperadorApuestas, RolUsuario.Administrador)]
        [HttpPost("conciliar-pendientes")]
        public async Task<ActionResult<ResultadoConciliacionLoteDto>> ConciliarPendientesTesoreria(
            int eventoId,
            [FromBody] PeticionConciliarTesoreriaDto peticion)
        {
            var usuario = ObtenerUsuarioAutenticado();
            if (usuario is null)
            {
                return Unauthorized(new { mensaje = "La sesión no es válida o ha vencido." });
            }

            var evento = await _context.EventosGallera
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == eventoId);

            if (evento is null)
            {
                return NotFound("El evento no fue encontrado.");
            }

            if (evento.Estado == EstadoEvento.Finalizado)
            {
                return BadRequest("No se pueden conciliar comisiones de un evento finalizado.");
            }

            var metodoPago = string.IsNullOrWhiteSpace(peticion.MetodoPago)
                ? "Efectivo"
                : peticion.MetodoPago.Trim();

            if (!CatalogosTesoreria.EsMetodoPagoValido(metodoPago))
            {
                return BadRequest("El medio de pago indicado no pertenece al catálogo permitido.");
            }

            var ahora = DateTimeOffset.UtcNow;
            var comprobante = string.IsNullOrWhiteSpace(peticion.NumeroComprobante)
                ? null
                : TruncarTexto(peticion.NumeroComprobante.Trim(), 80);
            var rolEtiqueta = JerarquiaRoles.ObtenerEtiquetaRol(usuario.Rol);

            var peleas = await _context.PeleasCombate
                .AsNoTracking()
                .Where(p => p.EventoId == eventoId)
                .OrderBy(p => p.NumeroPelea)
                .ToListAsync();

            var aportesLiquidados = await _context.AportesApuestas
                .AsNoTracking()
                .Where(a => a.EventoId == eventoId
                    && (a.Estado == EstadoAporteApuesta.Liquidado || a.Estado == EstadoAporteApuesta.Reembolsado))
                .ToListAsync();

            var comisionPorPelea = aportesLiquidados
                .GroupBy(a => a.PeleaId)
                .ToDictionary(g => g.Key, g => g.Sum(x => x.MontoComisionCobradaSoles));

            var nuevosMovimientos = new List<MovimientoTesoreria>();
            using var transaccion = await _context.Database.BeginTransactionAsync();
            try
            {
                await _context.EventosGallera
                    .FromSqlInterpolated($@"
                        SELECT *
                        FROM ""EventosGallera""
                        WHERE ""Id"" = {eventoId}
                          AND ""EmpresaId"" = {usuario.EmpresaId}
                        FOR UPDATE")
                    .FirstOrDefaultAsync();

                var conciliacionesExistentes = await _context.MovimientosTesoreria
                    .AsNoTracking()
                    .Where(m => m.EventoId == eventoId
                        && m.Categoria == CatalogosTesoreria.CategoriaComisionApuestas
                        && !m.Anulado)
                    .Select(m => new { m.PeleaId, m.Concepto })
                    .ToListAsync();

                var peleasConciliadasExistentes = conciliacionesExistentes
                    .Where(c => c.PeleaId.HasValue)
                    .Select(c => c.PeleaId!.Value)
                    .ToHashSet();
                var conceptosExistentes = conciliacionesExistentes
                    .Select(c => c.Concepto)
                    .ToHashSet(StringComparer.Ordinal);

                foreach (var pelea in peleas)
                {
                    if (!comisionPorPelea.TryGetValue(pelea.Id, out var comision) || comision <= 0m)
                    {
                        continue;
                    }

                    var concepto = ConceptoConciliacion(pelea.NumeroPelea);
                    if (peleasConciliadasExistentes.Contains(pelea.Id) || conceptosExistentes.Contains(concepto))
                    {
                        continue;
                    }

                    nuevosMovimientos.Add(new MovimientoTesoreria
                    {
                        EmpresaId = evento.EmpresaId,
                        EventoId = eventoId,
                        PeleaId = pelea.Id,
                        Tipo = TipoMovimientoTesoreria.Ingreso,
                        Categoria = CatalogosTesoreria.CategoriaComisionApuestas,
                        Concepto = concepto,
                        MontoSoles = comision,
                        MetodoPago = metodoPago,
                        NumeroComprobante = comprobante,
                        UsuarioResponsableId = usuario.Id,
                        NombreUsuarioResponsable = TruncarTexto($"{usuario.NombreCompleto} ({usuario.Rol})", 100),
                        RolResponsable = TruncarTexto(rolEtiqueta, 40),
                        FechaRegistro = ahora
                    });
                }

                if (nuevosMovimientos.Count == 0)
                {
                    await transaccion.RollbackAsync();
                    return BadRequest("No existen comisiones pendientes por conciliar en Tesorería.");
                }

                _context.MovimientosTesoreria.AddRange(nuevosMovimientos);
                await _context.SaveChangesAsync();

                var bitacoras = nuevosMovimientos.Select(mov => new BitacoraTesoreria
                {
                    EmpresaId = evento.EmpresaId,
                    EventoId = eventoId,
                    AperturaCajaId = null,
                    TipoAccion = AccionesBitacoraTesoreria.Ingreso,
                    EntidadAfectada = "MovimientoTesoreria",
                    EntidadId = mov.Id,
                    EntidadOrigenId = null,
                    MontoSoles = mov.MontoSoles,
                    MetodoPago = metodoPago,
                    Detalle = TruncarTexto(
                        $"Conciliación en lote ({mov.Concepto}) por S/ {mov.MontoSoles:N2} vía {metodoPago}.",
                        600),
                    UsuarioResponsableId = usuario.Id,
                    NombreUsuarioResponsable = TruncarTexto(usuario.NombreUsuario, 50),
                    NombreCompletoResponsable = TruncarTexto(usuario.NombreCompleto, 120),
                    RolResponsable = TruncarTexto(rolEtiqueta, 40),
                    FechaRegistro = ahora
                }).ToList();

                _context.BitacoraTesoreria.AddRange(bitacoras);
                await _context.SaveChangesAsync();
                await transaccion.CommitAsync();
            }
            catch (DbUpdateException)
            {
                await transaccion.RollbackAsync();
                return Conflict("Algunas comisiones fueron conciliadas de forma simultánea. Actualice el resumen antes de reintentar.");
            }
            catch
            {
                await transaccion.RollbackAsync();
                throw;
            }

            _transmisionesApuestas.Publicar(eventoId, "ConciliacionTesoreria");

            return Ok(new ResultadoConciliacionLoteDto
            {
                CantidadPeleasConciliadas = nuevosMovimientos.Count,
                MontoTotalConciliadoSoles = nuevosMovimientos.Sum(m => m.MontoSoles),
                MovimientosGenerados = nuevosMovimientos.Select(MapearMovimientoTesoreriaDto).ToList()
            });
        }

        // =========================================================================
        // MÉTODOS PRIVADOS AUXILIARES
        // =========================================================================
        private static ResumenApuestasPeleaDto ArmarResumenPeleaDto(
            PeleaCombate pelea,
            EventoGallera evento,
            List<AporteApuesta> aportes,
            List<EmparejamientoApuesta> emparejamientos,
            List<PactoApuesta> pactos,
            bool conciliada,
            VentanaApuestasEstadoDto? ventanaApuestas = null,
            bool pagosBloqueados = false,
            string? motivoBloqueoPagos = null,
            bool sinCombateEnRuedo = true)
        {
            var aportesPorId = aportes.ToDictionary(a => a.Id);
            var pactosPorId = pactos.ToDictionary(p => p.Id);

            var contrapartesPorAporte = ConstruirMapaContrapartes(aportesPorId, emparejamientos);

            var aportesRojos = aportes
                .Where(a => a.Lado == LadoApuesta.Rojo)
                .Select(a => MapearAporteDto(
                    a,
                    pelea.NumeroPelea,
                    a.PactoApuestaId.HasValue && pactosPorId.TryGetValue(a.PactoApuestaId.Value, out var p)
                        ? p.CodigoPacto
                        : null,
                    contrapartesPorAporte.TryGetValue(a.Id, out var nombres) ? nombres : null))
                .ToList();

            var aportesAzules = aportes
                .Where(a => a.Lado == LadoApuesta.Azul)
                .Select(a => MapearAporteDto(
                    a,
                    pelea.NumeroPelea,
                    a.PactoApuestaId.HasValue && pactosPorId.TryGetValue(a.PactoApuestaId.Value, out var p)
                        ? p.CodigoPacto
                        : null,
                    contrapartesPorAporte.TryGetValue(a.Id, out var nombres) ? nombres : null))
                .ToList();

            var emparejamientosDto = emparejamientos
                .Select(e => MapearEmparejamientoDto(e, aportesPorId, pactosPorId))
                .ToList();

            var aportesPorPacto = aportes
                .Where(a => a.PactoApuestaId.HasValue)
                .ToLookup(a => a.PactoApuestaId!.Value);

            var emparejamientosPorPacto = emparejamientos
                .Where(e => e.PactoApuestaId.HasValue)
                .ToLookup(e => e.PactoApuestaId!.Value);

            var pactosDto = pactos
                .Select(p => ArmarPactoDto(
                    p,
                    pelea.NumeroPelea,
                    aportesPorPacto[p.Id].ToList(),
                    emparejamientosPorPacto[p.Id].ToList()))
                .ToList();

            var totales = MotorCalculoApuestas.CalcularTotalesPelea(pelea, evento, aportes, emparejamientos);

            return new ResumenApuestasPeleaDto
            {
                PeleaId = pelea.Id,
                NumeroPelea = pelea.NumeroPelea,
                GalloRojoId = pelea.GalloRojoId,
                NombreGalloRojo = $"Gallo {pelea.GalloRojo?.NumeroAnillo ?? "Rojo"}",
                NombreGalponRoja = pelea.GalloRojo?.Galpon?.NombreGalpon ?? "Galpon Roja",
                GalloAzulId = pelea.GalloAzulId,
                NombreGalloAzul = $"Gallo {pelea.GalloAzul?.NumeroAnillo ?? "Azul"}",
                NombreGalponAzul = pelea.GalloAzul?.Galpon?.NombreGalpon ?? "Galpon Azul",
                EstadoPelea = pelea.Estado,
                ResultadoOficial = pelea.Resultado,
                EstaFinalizada = totales.EstaFinalizada,
                EstaLiquidada = totales.EstaLiquidada,
                EsPeleaSinSuelta = totales.EsPeleaSinSuelta,
                TotalAportadoRojoSoles = totales.TotalAportadoRojoSoles,
                TotalAportadoAzulSoles = totales.TotalAportadoAzulSoles,
                TotalEmparejadoSoles = totales.TotalEmparejadoSoles,
                PozoCasadoTotalSoles = totales.PozoCasadoTotalSoles,
                PendienteRojoSoles = totales.PendienteRojoSoles,
                PendienteAzulSoles = totales.PendienteAzulSoles,
                PorcentajeComisionApuesta = evento.PorcentajeComisionApuesta,
                PorcentajeComisionEmpate = evento.PorcentajeComisionEmpate,
                ComisionEstimadaSoles = totales.ComisionEstimadaSoles,
                ComisionRetenidaSoles = totales.ComisionRetenidaSoles,
                TotalPremiosPagadosSoles = totales.TotalPremiosPagadosSoles,
                TotalDevolucionesSoles = totales.TotalDevolucionesSoles,
                CantidadAportesVigentes = totales.CantidadAportesVigentes,
                CantidadAportesAnulados = totales.CantidadAportesAnulados,
                CantidadPendientesEntrega = totales.CantidadPendientesEntrega,
                ConciliadaConTesoreria = conciliada,
                VentanaApuestas = ventanaApuestas,
                RegistrosPublicosHabilitados = pelea.Estado == EstadoPelea.Programada
                    && sinCombateEnRuedo
                    && ventanaApuestas?.Estado != EstadoVentanaApuestas.CerradaPorTiempo
                    && ventanaApuestas?.Estado != EstadoVentanaApuestas.CerradaManual
                    && ventanaApuestas?.Estado != EstadoVentanaApuestas.CerradaPorInicioPelea,
                PagosBloqueados = pagosBloqueados,
                MotivoBloqueoPagos = motivoBloqueoPagos,
                AportesRojos = aportesRojos,
                AportesAzules = aportesAzules,
                Emparejamientos = emparejamientosDto,
                Pactos = pactosDto
            };
        }

        private static Dictionary<int, List<string>> ConstruirMapaContrapartes(
            Dictionary<int, AporteApuesta> aportesPorId,
            List<EmparejamientoApuesta> emparejamientos)
        {
            var mapa = new Dictionary<int, List<string>>();

            foreach (var emp in emparejamientos.Where(e => e.Estado != EstadoEmparejamientoApuesta.Anulado))
            {
                aportesPorId.TryGetValue(emp.AporteRojoId, out var rojo);
                aportesPorId.TryGetValue(emp.AporteAzulId, out var azul);

                if (rojo is not null && azul is not null)
                {
                    if (!mapa.TryGetValue(rojo.Id, out var listaRojo))
                    {
                        listaRojo = new List<string>();
                        mapa[rojo.Id] = listaRojo;
                    }
                    if (!listaRojo.Contains(azul.NombreApostador, StringComparer.OrdinalIgnoreCase))
                    {
                        listaRojo.Add(azul.NombreApostador);
                    }

                    if (!mapa.TryGetValue(azul.Id, out var listaAzul))
                    {
                        listaAzul = new List<string>();
                        mapa[azul.Id] = listaAzul;
                    }
                    if (!listaAzul.Contains(rojo.NombreApostador, StringComparer.OrdinalIgnoreCase))
                    {
                        listaAzul.Add(rojo.NombreApostador);
                    }
                }
            }

            return mapa;
        }

        private static EmparejamientoApuestaDto MapearEmparejamientoDto(
            EmparejamientoApuesta e,
            Dictionary<int, AporteApuesta> aportesPorId,
            Dictionary<int, PactoApuesta>? pactosPorId = null)
        {
            aportesPorId.TryGetValue(e.AporteRojoId, out var rojo);
            aportesPorId.TryGetValue(e.AporteAzulId, out var azul);
            string? codigoPacto = null;
            if (e.PactoApuestaId.HasValue
                && pactosPorId is not null
                && pactosPorId.TryGetValue(e.PactoApuestaId.Value, out var pacto))
            {
                codigoPacto = pacto.CodigoPacto;
            }

            return new EmparejamientoApuestaDto
            {
                Id = e.Id,
                EventoId = e.EventoId,
                PeleaId = e.PeleaId,
                PactoApuestaId = e.PactoApuestaId,
                CodigoPacto = codigoPacto,
                Modalidad = e.Modalidad,
                AporteRojoId = e.AporteRojoId,
                NombreApostadorRojo = rojo?.NombreApostador ?? $"Aporte #{e.AporteRojoId}",
                AporteAzulId = e.AporteAzulId,
                NombreApostadorAzul = azul?.NombreApostador ?? $"Aporte #{e.AporteAzulId}",
                MontoEmparejadoSoles = e.MontoEmparejadoSoles,
                MontoRojoSoles = MotorCalculoApuestas.ObtenerMontoRojoCalce(e),
                MontoAzulSoles = MotorCalculoApuestas.ObtenerMontoAzulCalce(e),
                FechaEmparejamiento = e.FechaEmparejamiento,
                Estado = e.Estado,
                MontoComisionSoles = e.MontoComisionSoles,
                FechaLiquidacion = e.FechaLiquidacion
            };
        }

        private static PactoApuestaDto ArmarPactoDto(
            PactoApuesta pacto,
            int numeroPelea,
            List<AporteApuesta> aportesPacto,
            List<EmparejamientoApuesta> emparejamientosPacto)
        {
            var aportesPorId = aportesPacto.ToDictionary(a => a.Id);
            var pactosPorId = new Dictionary<int, PactoApuesta> { [pacto.Id] = pacto };
            var mapaContrapartes = ConstruirMapaContrapartes(aportesPorId, emparejamientosPacto);

            return new PactoApuestaDto
            {
                Id = pacto.Id,
                EventoId = pacto.EventoId,
                PeleaId = pacto.PeleaId,
                NumeroPelea = numeroPelea,
                CodigoPacto = pacto.CodigoPacto,
                Modalidad = pacto.Modalidad,
                CategoriaApuesta = pacto.CategoriaApuesta,
                GalponRojaId = pacto.GalponRojaId,
                GalponAzulId = pacto.GalponAzulId,
                GalloRojoId = pacto.GalloRojoId,
                GalloAzulId = pacto.GalloAzulId,
                NombreGalponRoja = pacto.GalponRoja?.NombreGalpon,
                NombreGalponAzul = pacto.GalponAzul?.NombreGalpon,
                NombreDuenioRojo = pacto.GalponRoja?.NombreDuenio,
                NombreDuenioAzul = pacto.GalponAzul?.NombreDuenio,
                NumeroAnilloRojo = pacto.GalloRojo?.NumeroAnillo,
                NumeroAnilloAzul = pacto.GalloAzul?.NumeroAnillo,
                EsGabela = pacto.EsGabela,
                MontoTotalRojoSoles = pacto.MontoTotalRojoSoles,
                MontoTotalAzulSoles = pacto.MontoTotalAzulSoles,
                Estado = pacto.Estado,
                NombreUsuarioOperador = pacto.NombreUsuarioOperador,
                FechaRegistro = pacto.FechaRegistro,
                FechaAnulacion = pacto.FechaAnulacion,
                UsuarioAnulacion = pacto.UsuarioAnulacion,
                MotivoAnulacion = pacto.MotivoAnulacion,
                Notas = pacto.Notas,
                AportesRojos = aportesPacto
                    .Where(a => a.Lado == LadoApuesta.Rojo)
                    .Select(a => MapearAporteDto(
                        a,
                        numeroPelea,
                        pacto.CodigoPacto,
                        mapaContrapartes.TryGetValue(a.Id, out var c) ? c : null))
                    .ToList(),
                AportesAzules = aportesPacto
                    .Where(a => a.Lado == LadoApuesta.Azul)
                    .Select(a => MapearAporteDto(
                        a,
                        numeroPelea,
                        pacto.CodigoPacto,
                        mapaContrapartes.TryGetValue(a.Id, out var c) ? c : null))
                    .ToList(),
                Emparejamientos = emparejamientosPacto
                    .Select(e => MapearEmparejamientoDto(e, aportesPorId, pactosPorId))
                    .ToList()
            };
        }

        private static string? ValidarParticipantePacto(PeticionParticipantePactoDto participante, string etiquetaEsquina)
        {
            if (participante is null)
            {
                return $"Debe completar los datos del apostador de la esquina {etiquetaEsquina}.";
            }

            if (string.IsNullOrWhiteSpace(participante.NombreApostador))
            {
                return $"El nombre del apostador ({etiquetaEsquina}) es obligatorio.";
            }

            if (participante.NombreApostador.Trim().Length > 120)
            {
                return $"El nombre del apostador ({etiquetaEsquina}) no debe exceder los 120 caracteres.";
            }

            if (participante.MontoSoles <= 0m || participante.MontoSoles > 1000000m)
            {
                return $"El monto del apostador ({etiquetaEsquina}) debe ser mayor a cero y no exceder S/ 1,000,000.00.";
            }

            if (participante.MontoSoles != decimal.Round(participante.MontoSoles, 2))
            {
                return $"El monto del apostador ({etiquetaEsquina}) debe expresarse con un máximo de dos decimales.";
            }

            var dni = string.IsNullOrWhiteSpace(participante.DocumentoIdentidad) ? null : participante.DocumentoIdentidad.Trim();
            var tel = string.IsNullOrWhiteSpace(participante.Telefono) ? null : participante.Telefono.Trim();
            var errorContacto = MotorCalculoApuestas.ValidarContactoPeruano(dni, tel);
            if (errorContacto is not null)
            {
                return $"{etiquetaEsquina}: {errorContacto}";
            }

            var metodo = string.IsNullOrWhiteSpace(participante.MetodoPago) ? "Efectivo" : participante.MetodoPago.Trim();
            if (!CatalogosTesoreria.EsMetodoPagoValido(metodo))
            {
                return $"El medio de pago del apostador ({etiquetaEsquina}) no pertenece al catálogo permitido.";
            }

            return null;
        }

        private static AporteApuesta CrearEntidadAporteDesdeParticipante(
            int eventoId,
            int peleaId,
            int pactoApuestaId,
            ModalidadApuesta modalidad,
            LadoApuesta lado,
            PeticionParticipantePactoDto participante,
            int? usuarioOperadorId,
            string nombreOperador,
            DateTimeOffset ahora,
            int? galponId = null,
            int? ventaTaquillaId = null,
            int? ventanaApuestasId = null)
        {
            var metodo = string.IsNullOrWhiteSpace(participante.MetodoPago)
                ? "Efectivo"
                : participante.MetodoPago.Trim();

            return new AporteApuesta
            {
                EventoId = eventoId,
                PeleaId = peleaId,
                VentanaApuestasId = ventanaApuestasId,
                PactoApuestaId = pactoApuestaId,
                ModalidadRegistro = modalidad,
                CategoriaApuesta = CategoriaApuesta.VentanaPublica,
                GalponId = galponId,
                VentaTaquillaId = ventaTaquillaId,
                Lado = lado,
                NombreApostador = participante.NombreApostador.Trim().ToUpperInvariant(),
                DocumentoIdentidad = string.IsNullOrWhiteSpace(participante.DocumentoIdentidad)
                    ? null
                    : participante.DocumentoIdentidad.Trim(),
                Telefono = string.IsNullOrWhiteSpace(participante.Telefono)
                    ? null
                    : participante.Telefono.Trim(),
                MontoAportadoSoles = decimal.Round(participante.MontoSoles, 2),
                MontoEmparejadoSoles = 0m,
                MontoReembolsadoSoles = 0m,
                MontoReembolsoAnticipadoEntregadoSoles = 0m,
                MontoPremioPagadoSoles = 0m,
                MontoComisionCobradaSoles = 0m,
                Estado = EstadoAporteApuesta.Pendiente,
                MetodoPago = metodo,
                NumeroComprobante = string.IsNullOrWhiteSpace(participante.NumeroComprobante)
                    ? null
                    : participante.NumeroComprobante.Trim(),
                UsuarioOperadorId = usuarioOperadorId,
                NombreUsuarioOperador = nombreOperador,
                FechaRegistro = ahora,
                Notas = string.IsNullOrWhiteSpace(participante.Notas)
                    ? null
                    : participante.Notas.Trim()
            };
        }

        private async Task<PactoApuestaDto?> BuscarPactoPorIdempotenciaDtoAsync(int eventoId, string claveIdempotencia)
        {
            var pacto = await _context.PactosApuesta
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.EventoId == eventoId && p.ClaveIdempotencia == claveIdempotencia);
            if (pacto is null)
            {
                return null;
            }

            var numeroPelea = await _context.PeleasCombate
                .AsNoTracking()
                .Where(p => p.Id == pacto.PeleaId)
                .Select(p => p.NumeroPelea)
                .FirstOrDefaultAsync();

            var aportes = await _context.AportesApuestas
                .AsNoTracking()
                .Where(a => a.PactoApuestaId == pacto.Id)
                .ToListAsync();

            var emparejamientos = await _context.EmparejamientosApuestas
                .AsNoTracking()
                .Where(e => e.PactoApuestaId == pacto.Id)
                .ToListAsync();

            return ArmarPactoDto(pacto, numeroPelea, aportes, emparejamientos);
        }

        private static AporteApuestaDto MapearAporteDto(
            AporteApuesta a,
            int numeroPelea,
            string? codigoPacto = null,
            List<string>? nombresContrapartes = null)
        {
            return new AporteApuestaDto
            {
                Id = a.Id,
                EventoId = a.EventoId,
                PeleaId = a.PeleaId,
                NumeroPelea = numeroPelea,
                PactoApuestaId = a.PactoApuestaId,
                CodigoPacto = codigoPacto,
                ModalidadRegistro = a.ModalidadRegistro,
                CategoriaApuesta = a.CategoriaApuesta,
                GalponId = a.GalponId,
                VentaTaquillaId = a.VentaTaquillaId,
                Lado = a.Lado,
                NombreApostador = a.NombreApostador,
                DocumentoIdentidad = a.DocumentoIdentidad,
                Telefono = a.Telefono,
                MontoAportadoSoles = a.MontoAportadoSoles,
                MontoEmparejadoSoles = a.MontoEmparejadoSoles,
                MontoReembolsadoSoles = a.MontoReembolsadoSoles,
                MontoReembolsoAnticipadoEntregadoSoles = a.MontoReembolsoAnticipadoEntregadoSoles,
                MontoPremioPagadoSoles = a.MontoPremioPagadoSoles,
                MontoComisionCobradaSoles = a.MontoComisionCobradaSoles,
                Estado = a.Estado,
                MetodoPago = a.MetodoPago,
                NumeroComprobante = a.NumeroComprobante,
                ClaveIdempotencia = a.ClaveIdempotencia,
                NombreUsuarioOperador = a.NombreUsuarioOperador,
                FechaRegistro = a.FechaRegistro,
                FechaLiquidacion = a.FechaLiquidacion,
                FechaReembolsoAnticipado = a.FechaReembolsoAnticipado,
                UsuarioReembolsoAnticipado = a.UsuarioReembolsoAnticipado,
                Entregado = a.Entregado,
                FechaEntrega = a.FechaEntrega,
                UsuarioEntrega = a.UsuarioEntrega,
                Notas = a.Notas,
                NombresContrapartes = nombresContrapartes ?? new List<string>()
            };
        }

        private static MovimientoTesoreriaDto MapearMovimientoTesoreriaDto(MovimientoTesoreria movimiento)
        {
            return new MovimientoTesoreriaDto
            {
                Id = movimiento.Id,
                EventoId = movimiento.EventoId,
                PeleaId = movimiento.PeleaId,
                Tipo = movimiento.Tipo,
                Categoria = movimiento.Categoria,
                Concepto = movimiento.Concepto,
                MontoSoles = movimiento.MontoSoles,
                MetodoPago = movimiento.MetodoPago,
                NumeroComprobante = movimiento.NumeroComprobante,
                NombreUsuarioResponsable = movimiento.NombreUsuarioResponsable,
                FechaRegistro = movimiento.FechaRegistro
            };
        }

        private static string ConceptoConciliacion(int numeroPelea)
            => $"Comisión de apuestas oficiales - Pelea #{numeroPelea}";

        private static string NormalizarTextoBusqueda(string? texto)
        {
            if (string.IsNullOrWhiteSpace(texto))
            {
                return string.Empty;
            }

            var descompuesto = texto.Trim().Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(descompuesto.Length);
            foreach (var caracter in descompuesto)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(caracter) != UnicodeCategory.NonSpacingMark)
                {
                    sb.Append(char.ToLowerInvariant(caracter));
                }
            }

            return sb.ToString().Normalize(NormalizationForm.FormC);
        }

        private static JsonSerializerOptions CrearOpcionesJsonTransmision()
        {
            var opciones = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            opciones.Converters.Add(new JsonStringEnumConverter());
            return opciones;
        }

        private async Task<PeleaCombate?> ObtenerPeleaParaActualizacionAsync(
            int eventoId,
            int peleaId,
            int empresaId)
        {
            return await _context.PeleasCombate
                .FromSqlInterpolated($@"
                    SELECT * FROM ""PeleasCombate""
                    WHERE ""EmpresaId"" = {empresaId}
                      AND ""Id"" = {peleaId}
                      AND ""EventoId"" = {eventoId}
                    FOR UPDATE")
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync();
        }

        private async Task<AporteApuesta?> ObtenerAporteParaActualizacionAsync(
            int eventoId,
            int peleaId,
            int aporteId,
            int empresaId)
        {
            return await _context.AportesApuestas
                .FromSqlInterpolated($@"
                    SELECT * FROM ""AportesApuestas""
                    WHERE ""EmpresaId"" = {empresaId}
                      AND ""Id"" = {aporteId}
                      AND ""PeleaId"" = {peleaId}
                      AND ""EventoId"" = {eventoId}
                    FOR UPDATE")
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync();
        }

        private async Task<PactoApuesta?> ObtenerPactoParaActualizacionAsync(
            int eventoId,
            int peleaId,
            int pactoId,
            int empresaId)
        {
            return await _context.PactosApuesta
                .FromSqlInterpolated($@"
                    SELECT * FROM ""PactosApuesta""
                    WHERE ""EmpresaId"" = {empresaId}
                      AND ""Id"" = {pactoId}
                      AND ""PeleaId"" = {peleaId}
                      AND ""EventoId"" = {eventoId}
                    FOR UPDATE")
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync();
        }

        private UsuarioSistema? ObtenerUsuarioAutenticado()
        {
            return HttpContext.Items.TryGetValue(
                AutorizacionApiFiltro.ClaveUsuarioAutenticado,
                out var valor)
                ? valor as UsuarioSistema
                : null;
        }

        private static VentanaApuestasEstadoDto ConstruirVentanaPeleaDto(
            int eventoId,
            PeleaCombate? pelea,
            VentanaApuestasPelea? ventana,
            DateTimeOffset ahora)
        {
            var eval = ReglasElegibilidadGallo.EvaluarVentana(ventana, ahora);
            return new VentanaApuestasEstadoDto
            {
                Id = ventana?.Id,
                EventoId = eventoId,
                PeleaId = pelea?.Id ?? ventana?.PeleaId,
                NumeroPelea = pelea?.NumeroPelea,
                NombreGalponRoja = pelea?.GalloRojo?.Galpon?.NombreGalpon,
                NombreGalponAzul = pelea?.GalloAzul?.Galpon?.NombreGalpon,
                Estado = eval.EstadoEfectivo,
                DuracionSegundos = ventana?.DuracionSegundos ?? 0,
                FechaInicioUtc = ventana?.FechaInicioUtc,
                FechaFinProgramadaUtc = ventana?.FechaFinProgramadaUtc,
                FechaCierreRealUtc = ventana?.FechaCierreRealUtc,
                SegundosRestantes = eval.SegundosRestantes,
                EstaAbiertaVigente = eval.EstaAbiertaVigente,
                EnCuentaRegresiva = eval.EnCuentaRegresiva,
                SinLimiteTiempo = eval.SinLimiteTiempo,
                PagosBloqueados = eval.EnCuentaRegresiva && eval.EstaAbiertaVigente,
                NombreUsuarioApertura = ventana?.NombreUsuarioApertura,
                NombreUsuarioCuentaRegresiva = ventana?.NombreUsuarioCuentaRegresiva,
                NombreUsuarioCierre = ventana?.NombreUsuarioCierre,
                MotivoCierre = ventana?.MotivoCierre
            };
        }

        private static VentanaApuestasEstadoDto? ConstruirVentanaActivaEventoDto(
            int eventoId,
            List<VentanaApuestasPelea> ventanas,
            Dictionary<int, PeleaCombate> peleasPorId,
            DateTimeOffset ahora)
        {
            var candidatas = ventanas
                .Where(v =>
                    v.Estado == EstadoVentanaApuestas.CuentaRegresivaCierre
                    || v.Estado == EstadoVentanaApuestas.Abierta)
                .OrderByDescending(v => v.Estado == EstadoVentanaApuestas.CuentaRegresivaCierre)
                .ThenByDescending(v => v.Id);

            foreach (var candidata in candidatas)
            {
                peleasPorId.TryGetValue(candidata.PeleaId, out var pelea);
                var dto = ConstruirVentanaPeleaDto(eventoId, pelea, candidata, ahora);
                if (dto.EstaAbiertaVigente)
                {
                    return dto;
                }
            }

            return null;
        }

        private static string? ConstruirMotivoBloqueoPagos(VentanaApuestasEstadoDto? ventanaActiva)
        {
            if (ventanaActiva is null || !ventanaActiva.EstaAbiertaVigente || !ventanaActiva.PagosBloqueados)
            {
                return null;
            }

            var mins = ventanaActiva.SegundosRestantes / 60;
            var segs = ventanaActiva.SegundosRestantes % 60;
            var etiquetaPelea = ventanaActiva.NumeroPelea.HasValue
                ? $"Pelea #{ventanaActiva.NumeroPelea.Value}"
                : "la pelea en turno";
            return $"Pagos pausados mientras cierra la ventana de apuestas de {etiquetaPelea} (quedan {mins:D2}:{segs:D2}).";
        }

        private async Task CerrarVentanasVencidasEnTransaccionAsync(int eventoId, DateTimeOffset ahora)
        {
            var vencidas = await _context.VentanasApuestasPelea
                .Where(v => v.EventoId == eventoId
                    && (v.Estado == EstadoVentanaApuestas.CuentaRegresivaCierre
                        || v.Estado == EstadoVentanaApuestas.Abierta)
                    && v.FechaFinProgramadaUtc != null
                    && v.FechaFinProgramadaUtc <= ahora)
                .ToListAsync();

            if (vencidas.Count == 0)
            {
                return;
            }

            foreach (var v in vencidas)
            {
                v.Estado = EstadoVentanaApuestas.CerradaPorTiempo;
                v.FechaCierreRealUtc = v.FechaFinProgramadaUtc;
                v.NombreUsuarioCierre = "Sistema (plazo vencido)";
                v.MotivoCierre = "El tiempo de inscripci�n de apuestas concluy� autom�ticamente.";
            }

            await _context.SaveChangesAsync();
        }

        private async Task<string?> ValidarVentanaPublicaAbiertaAsync(
            int eventoId,
            PeleaCombate pelea,
            DateTimeOffset ahora)
        {
            if (pelea.Estado != EstadoPelea.Programada)
            {
                return $"No se permiten nuevas apuestas en la Pelea #{pelea.NumeroPelea} porque su estado actual es {pelea.Estado}. Solo se registran apuestas antes de iniciar la pelea.";
            }

            var peleaEnCombate = await _context.PeleasCombate
                .AsNoTracking()
                .Where(p => p.EventoId == eventoId
                    && (p.Estado == EstadoPelea.EnRuedo || p.Estado == EstadoPelea.Pausada))
                .Select(p => (int?)p.NumeroPelea)
                .FirstOrDefaultAsync();

            if (peleaEnCombate.HasValue)
            {
                return $"La Pelea #{peleaEnCombate.Value} se encuentra en ruedo. Mientras hay combate en curso solo se permiten pagos de peleas finalizadas.";
            }

            var ultimaVentana = await _context.VentanasApuestasPelea
                .AsNoTracking()
                .Where(v => v.EventoId == eventoId && v.PeleaId == pelea.Id)
                .OrderByDescending(v => v.Id)
                .FirstOrDefaultAsync();

            if (ultimaVentana is not null)
            {
                var eval = ReglasElegibilidadGallo.EvaluarVentana(ultimaVentana, ahora);
                if (!eval.EstaAbiertaVigente)
                {
                    return $"Las apuestas para la Pelea #{pelea.NumeroPelea} ya fueron cerradas ({eval.EstadoEtiqueta}).";
                }
            }

            return null;
        }

        private async Task<string?> ValidarPagosNoBloqueadosEnTransaccionAsync(
            int eventoId,
            DateTimeOffset ahora)
        {
            await CerrarVentanasVencidasEnTransaccionAsync(eventoId, ahora);

            var ventanasEvento = await _context.VentanasApuestasPelea
                .AsNoTracking()
                .Where(v => v.EventoId == eventoId
                    && (v.Estado == EstadoVentanaApuestas.Abierta
                        || v.Estado == EstadoVentanaApuestas.CuentaRegresivaCierre))
                .OrderByDescending(v => v.FechaInicioUtc)
                .ToListAsync();

            var ventanaActiva = ventanasEvento
                .FirstOrDefault(v => ReglasElegibilidadGallo.EvaluarVentana(v, ahora).EstaAbiertaVigente);

            if (ventanaActiva is null)
            {
                return null;
            }

            var peleaVentana = await _context.PeleasCombate
                .AsNoTracking()
                .Include(p => p.GalloRojo)!.ThenInclude(g => g!.Galpon)
                .Include(p => p.GalloAzul)!.ThenInclude(g => g!.Galpon)
                .FirstOrDefaultAsync(p => p.Id == ventanaActiva.PeleaId);

            if (peleaVentana is null)
            {
                return null;
            }

            var ventanaDto = ConstruirVentanaPeleaDto(eventoId, peleaVentana, ventanaActiva, ahora);
            return ConstruirMotivoBloqueoPagos(ventanaDto);
        }

        private async Task<int?> ObtenerVentanaAbiertaIdAsync(int eventoId, int peleaId)
        {
            return await _context.VentanasApuestasPelea
                .AsNoTracking()
                .Where(v => v.EventoId == eventoId
                    && v.PeleaId == peleaId
                    && (v.Estado == EstadoVentanaApuestas.Abierta
                        || v.Estado == EstadoVentanaApuestas.CuentaRegresivaCierre))
                .OrderByDescending(v => v.Id)
                .Select(v => (int?)v.Id)
                .FirstOrDefaultAsync();
        }

        private async Task<(int? GalponId, int? VentaTaquillaId)> ResolverReferenciasPersonaAsync(
            int eventoId,
            int? galponIdSolicitada,
            int? ventaTaquillaIdSolicitada)
        {
            int? galponIdValida = null;
            if (galponIdSolicitada.HasValue && galponIdSolicitada.Value > 0)
            {
                var existeGalpon = await _context.Galpones
                    .AsNoTracking()
                    .AnyAsync(t => t.Id == galponIdSolicitada.Value && t.EventoId == eventoId);
                if (existeGalpon)
                {
                    galponIdValida = galponIdSolicitada.Value;
                }
            }

            int? ventaValida = null;
            if (ventaTaquillaIdSolicitada.HasValue && ventaTaquillaIdSolicitada.Value > 0)
            {
                var existeVenta = await _context.VentasTaquilla
                    .AsNoTracking()
                    .AnyAsync(v => v.Id == ventaTaquillaIdSolicitada.Value && v.EventoId == eventoId);
                if (existeVenta)
                {
                    ventaValida = ventaTaquillaIdSolicitada.Value;
                }
            }

            return (galponIdValida, ventaValida);
        }

        private async Task PublicarTvSiActivaAsync(int eventoId)
        {
            if (!_transmisionesTv.ObtenerEventosActivos().Contains(eventoId))
            {
                return;
            }

            try
            {
                var datosTv = await _cotejoServicio.ObtenerDatosTvEnVivoAsync(eventoId);
                _transmisionesTv.Publicar(eventoId, datosTv);
            }
            catch
            {
                // Si la TV no tiene suscriptores activos o falla la consulta auxiliar, no interrumpir la operación principal.
            }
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

        private static string? TruncarTextoOpcional(string? texto, int longitudMaxima)
        {
            if (string.IsNullOrWhiteSpace(texto))
            {
                return null;
            }

            var limpio = texto.Trim();
            return limpio.Length <= longitudMaxima ? limpio : limpio[..longitudMaxima];
        }

        private static string ConcatenarNotaSegura(string? notasActuales, string nuevaMarca, int longitudMaxima = 500)
        {
            var combinado = string.IsNullOrWhiteSpace(notasActuales)
                ? nuevaMarca
                : $"{notasActuales} | {nuevaMarca}";
            return combinado.Length <= longitudMaxima ? combinado : combinado[..longitudMaxima];
        }
    }
}
