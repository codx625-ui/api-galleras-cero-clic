using System.Security.Cryptography;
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
    public class EventosController : ControllerBase
    {
        private readonly ApplicationDbContext _context;
        private readonly ICotejoServicio _cotejoServicio;
        private readonly AdministradorTransmisionesApuestas _transmisionesApuestas;
        private readonly AdministradorTransmisionesTorneo _transmisionesTorneo;
        private readonly AdministradorTransmisionesTv _transmisionesTv;
        private readonly IHostEnvironment _entorno;
        private readonly IDepuracionDatosServicio? _depuracionServicio;

        public EventosController(
            ApplicationDbContext context,
            ICotejoServicio cotejoServicio,
            AdministradorTransmisionesApuestas transmisionesApuestas,
            AdministradorTransmisionesTorneo transmisionesTorneo,
            AdministradorTransmisionesTv transmisionesTv,
            IHostEnvironment entorno,
            IDepuracionDatosServicio? depuracionServicio = null)
        {
            _context = context;
            _cotejoServicio = cotejoServicio;
            _transmisionesApuestas = transmisionesApuestas;
            _transmisionesTorneo = transmisionesTorneo;
            _transmisionesTv = transmisionesTv;
            _entorno = entorno;
            _depuracionServicio = depuracionServicio;
        }

        [RolesPermitidos(
            RolUsuario.Administrador,
            RolUsuario.Tesorero,
            RolUsuario.JuezPelea,
            RolUsuario.OperadorEmparejamientosPactos,
            RolUsuario.MesaInscripcionBalanza,
            RolUsuario.OperadorApuestas,
            RolUsuario.Taquilla)]
        [HttpGet]
        public async Task<ActionResult<IEnumerable<EventoGallera>>> ObtenerTodos()
        {
            var eventos = await _context.EventosGallera
                .AsNoTracking()
                .OrderByDescending(e => e.Fecha)
                .ToListAsync();

            if (!PuedeVerCodigoTv())
            {
                foreach (var ev in eventos)
                {
                    ev.CodigoPublico = string.Empty;
                }
            }

            return Ok(eventos);
        }

        [RolesPermitidos(
            RolUsuario.Administrador,
            RolUsuario.Tesorero,
            RolUsuario.JuezPelea,
            RolUsuario.OperadorEmparejamientosPactos,
            RolUsuario.MesaInscripcionBalanza,
            RolUsuario.OperadorApuestas,
            RolUsuario.Taquilla)]
        [HttpGet("{id:int}")]
        public async Task<ActionResult<EventoGallera>> ObtenerPorId(int id)
        {
            var evento = await _context.EventosGallera
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == id);

            if (evento is null)
            {
                return NotFound("El evento no fue encontrado.");
            }

            if (!PuedeVerCodigoTv())
            {
                evento.CodigoPublico = string.Empty;
            }

            return Ok(evento);
        }

        [RolesPermitidos(RolUsuario.Administrador)]
        [HttpPost]
        public async Task<ActionResult<EventoGallera>> Crear(PeticionCrearEventoDto peticion)
        {
            if (string.IsNullOrWhiteSpace(peticion.Nombre))
            {
                return BadRequest("El nombre del evento es obligatorio.");
            }

            if (peticion.PorcentajeComisionApuesta < 0m || peticion.PorcentajeComisionApuesta > 100m)
            {
                return BadRequest("El porcentaje de comisión por peleas ganadas debe estar entre 0% y 100%.");
            }

            if (peticion.PorcentajeComisionEmpate < 0m || peticion.PorcentajeComisionEmpate > 100m)
            {
                return BadRequest("El porcentaje de comisión por empate o pelea nula debe estar entre 0% y 100%.");
            }

            if (peticion.PorcentajePozoPremios <= 0m || peticion.PorcentajePozoPremios > 100m)
            {
                return BadRequest("El porcentaje del pozo de premios debe estar entre 1% y 100%.");
            }

            if (peticion.PrecioEntradaTaquillaSoles <= 0m
                || peticion.PrecioEntradaTaquillaSoles > 10000m
                || peticion.PrecioEntradaTaquillaSoles != decimal.Round(peticion.PrecioEntradaTaquillaSoles, 2)
                || peticion.PrecioEntradaNinoSoles != decimal.Round(peticion.PrecioEntradaNinoSoles, 2)
                || peticion.PrecioEntradaTaquillaSoles == peticion.PrecioEntradaNinoSoles)
            {
                return BadRequest("Configure tarifas de adulto y niño diferentes, con un máximo de dos decimales.");
            }

            var errorDuracionVentana = ReglasElegibilidadGallo.ValidarDuracionVentana(
                peticion.DuracionVentanaApuestasSegundos);
            if (errorDuracionVentana is not null)
            {
                return BadRequest(errorDuracionVentana);
            }

            var proximoNumero = (await _context.EventosGallera
                .AsNoTracking()
                .Select(e => (int?)e.NumeroEvento)
                .MaxAsync() ?? 0) + 1;

            var nuevoEvento = new EventoGallera
            {
                NumeroEvento = proximoNumero,
                CodigoPublico = await GenerarCodigoPublicoUnicoAsync(),
                Nombre = peticion.Nombre.Trim(),
                Fecha = peticion.Fecha.ToUniversalTime(),
                Ubicacion = peticion.Ubicacion?.Trim(),
                PuntosVictoria = peticion.PuntosVictoria,
                PuntosEmpate = peticion.PuntosEmpate,
                PuntosDerrota = peticion.PuntosDerrota,
                TiempoLimiteSegundos = peticion.TiempoLimiteSegundos,
                ToleranciaPesoGramos = peticion.ToleranciaPesoGramos,
                TarifaInscripcionSoles = peticion.TarifaInscripcionSoles,
                PrecioEntradaTaquillaSoles = peticion.PrecioEntradaTaquillaSoles,
                PrecioEntradaNinoSoles = peticion.PrecioEntradaNinoSoles,
                PrecioEntradaEstandarSoles = peticion.PrecioEntradaEstandarSoles,
                PrecioEntradaBalconSoles = peticion.PrecioEntradaBalconSoles,
                PorcentajeComisionApuesta = peticion.PorcentajeComisionApuesta,
                PorcentajeComisionEmpate = peticion.PorcentajeComisionEmpate,
                PorcentajePozoPremios = peticion.PorcentajePozoPremios,
                DuracionVentanaApuestasSegundos = peticion.DuracionVentanaApuestasSegundos,
                AbrirVentanaApuestasAlIniciar = peticion.AbrirVentanaApuestasAlIniciar,
                Estado = EstadoEvento.InscripcionAbierta
            };

            _context.EventosGallera.Add(nuevoEvento);
            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                return Conflict("No se pudo crear el evento por una colisión concurrente de numeración. Intente nuevamente.");
            }

            await AplicarRetencionAutomaticaSiCorrespondeAsync(nuevoEvento.EmpresaId);

            return CreatedAtAction(nameof(ObtenerPorId), new { id = nuevoEvento.Id }, nuevoEvento);
        }

        [RolesPermitidos(RolUsuario.Administrador)]
        [HttpPut("{id:int}/tarifas-taquilla")]
        public async Task<IActionResult> ActualizarTarifasTaquilla(
            int id,
            [FromBody] PeticionActualizarTarifasTaquillaDto peticion)
        {
            if (peticion.PrecioEntradaTaquillaSoles != decimal.Round(peticion.PrecioEntradaTaquillaSoles, 2)
                || peticion.PrecioEntradaNinoSoles != decimal.Round(peticion.PrecioEntradaNinoSoles, 2)
                || peticion.PrecioEntradaTaquillaSoles == peticion.PrecioEntradaNinoSoles)
            {
                return BadRequest("Las tarifas de adulto y niño deben ser diferentes y tener un máximo de dos decimales.");
            }

            var evento = await _context.EventosGallera.FirstOrDefaultAsync(e => e.Id == id);
            if (evento is null)
            {
                return NotFound("Evento no encontrado.");
            }

            if (evento.Estado == EstadoEvento.Finalizado)
            {
                return BadRequest("No se pueden modificar las tarifas de un evento finalizado.");
            }

            if (evento.BlindadoPorDuenio && !EsUsuarioDuenio())
            {
                return StatusCode(StatusCodes.Status403Forbidden, new
                {
                    mensaje = "Este evento está blindado por el Dueño. Solo el propietario puede modificar las tarifas."
                });
            }

            evento.PrecioEntradaTaquillaSoles = peticion.PrecioEntradaTaquillaSoles;
            evento.PrecioEntradaNinoSoles = peticion.PrecioEntradaNinoSoles;
            evento.PrecioEntradaEstandarSoles = peticion.PrecioEntradaEstandarSoles;
            evento.PrecioEntradaBalconSoles = peticion.PrecioEntradaBalconSoles;
            await _context.SaveChangesAsync();

            return NoContent();
        }

        [RolesPermitidos(RolUsuario.Administrador)]
        [HttpPut("{id:int}")]
        public async Task<IActionResult> Actualizar(int id, EventoGallera evento)
        {
            if (id != evento.Id)
            {
                return BadRequest("El identificador no coincide.");
            }

            var existente = await _context.EventosGallera.FirstOrDefaultAsync(e => e.Id == id);
            if (existente is null)
            {
                return NotFound("Evento no encontrado.");
            }

            if (existente.Estado == EstadoEvento.Finalizado)
            {
                return BadRequest("No se puede modificar un evento que ya fue finalizado y bloqueado.");
            }

            if (existente.BlindadoPorDuenio && !EsUsuarioDuenio())
            {
                return StatusCode(StatusCodes.Status403Forbidden, new
                {
                    mensaje = "Este evento está blindado por el Dueño. Solo el propietario puede editarlo."
                });
            }

            if (!Enum.IsDefined(evento.Estado))
            {
                return BadRequest("El estado indicado no es válido.");
            }

            if (evento.Estado == EstadoEvento.Finalizado)
            {
                return BadRequest("Para finalizar y bloquear el evento utilice el cierre oficial en el acta.");
            }

            if (string.IsNullOrWhiteSpace(evento.Nombre) || evento.Nombre.Trim().Length > 150)
            {
                return BadRequest("El nombre del evento es obligatorio y no puede superar los 150 caracteres.");
            }

            if ((evento.Ubicacion?.Trim().Length ?? 0) > 200 || (evento.Observaciones?.Trim().Length ?? 0) > 500)
            {
                return BadRequest("La ubicación u observaciones exceden el largo máximo permitido.");
            }

            if (evento.PuntosVictoria < 1 || evento.PuntosVictoria > 10
                || evento.PuntosEmpate < 0 || evento.PuntosEmpate > 5
                || evento.PuntosDerrota < 0 || evento.PuntosDerrota > 5
                || evento.TiempoLimiteSegundos < 60 || evento.TiempoLimiteSegundos > 3600
                || evento.ToleranciaPesoGramos < 1m || evento.ToleranciaPesoGramos > 500m
                || evento.TarifaInscripcionSoles < 0m || evento.TarifaInscripcionSoles > 100000m
                || evento.TarifaInscripcionSoles != decimal.Round(evento.TarifaInscripcionSoles, 2))
            {
                return BadRequest("Alguno de los parámetros de puntaje, tiempo, tolerancia o tarifa está fuera del rango permitido.");
            }

            if (evento.PorcentajeComisionApuesta < 0m || evento.PorcentajeComisionApuesta > 100m
                || evento.PorcentajeComisionEmpate < 0m || evento.PorcentajeComisionEmpate > 100m)
            {
                return BadRequest("Los porcentajes de comisión deben estar entre 0% y 100%.");
            }

            if (evento.PorcentajePozoPremios <= 0m || evento.PorcentajePozoPremios > 100m)
            {
                return BadRequest("El porcentaje del pozo de premios debe estar entre 1% y 100%.");
            }

            if (evento.PrecioEntradaTaquillaSoles <= 0m
                || evento.PrecioEntradaTaquillaSoles > 10000m
                || evento.PrecioEntradaNinoSoles < 0m
                || evento.PrecioEntradaNinoSoles > 10000m
                || evento.PrecioEntradaTaquillaSoles == evento.PrecioEntradaNinoSoles
                || evento.PrecioEntradaTaquillaSoles != decimal.Round(evento.PrecioEntradaTaquillaSoles, 2)
                || evento.PrecioEntradaNinoSoles != decimal.Round(evento.PrecioEntradaNinoSoles, 2))
            {
                return BadRequest("Configure tarifas de adulto y niño diferentes, con un máximo de dos decimales.");
            }

            var duracionVentana = evento.DuracionVentanaApuestasSegundos > 0
                ? evento.DuracionVentanaApuestasSegundos
                : existente.DuracionVentanaApuestasSegundos;
            var errorDuracionVentana = ReglasElegibilidadGallo.ValidarDuracionVentana(duracionVentana);
            if (errorDuracionVentana is not null)
            {
                return BadRequest(errorDuracionVentana);
            }

            existente.Nombre = evento.Nombre.Trim();
            existente.Fecha = evento.Fecha.ToUniversalTime();
            existente.Ubicacion = evento.Ubicacion?.Trim();
            existente.PuntosVictoria = evento.PuntosVictoria;
            existente.PuntosEmpate = evento.PuntosEmpate;
            existente.PuntosDerrota = evento.PuntosDerrota;
            existente.TiempoLimiteSegundos = evento.TiempoLimiteSegundos;
            existente.ToleranciaPesoGramos = evento.ToleranciaPesoGramos;
            existente.TarifaInscripcionSoles = evento.TarifaInscripcionSoles;
            existente.PrecioEntradaTaquillaSoles = evento.PrecioEntradaTaquillaSoles;
            existente.PrecioEntradaNinoSoles = evento.PrecioEntradaNinoSoles;
            existente.PrecioEntradaEstandarSoles = evento.PrecioEntradaEstandarSoles;
            existente.PrecioEntradaBalconSoles = evento.PrecioEntradaBalconSoles;
            existente.PorcentajeComisionApuesta = evento.PorcentajeComisionApuesta;
            existente.PorcentajeComisionEmpate = evento.PorcentajeComisionEmpate;
            existente.PorcentajePozoPremios = evento.PorcentajePozoPremios;
            existente.DuracionVentanaApuestasSegundos = duracionVentana;
            existente.AbrirVentanaApuestasAlIniciar = evento.AbrirVentanaApuestasAlIniciar;
            existente.Estado = evento.Estado;
            existente.Observaciones = evento.Observaciones;

            await _context.SaveChangesAsync();
            _transmisionesTorneo.Publicar(id, "EventoActualizado");
            await PublicarTvSiActivaAsync(id);
            return NoContent();
        }

        [RolesPermitidos(RolUsuario.Administrador)]
        [HttpPut("{id:int}/estado")]
        public async Task<ActionResult<EventoGallera>> CambiarEstado(
            int id,
            [FromBody] PeticionCambiarEstadoEventoDto peticion)
        {
            if (!Enum.IsDefined(peticion.Estado))
            {
                return BadRequest("El estado indicado no es válido.");
            }

            if (peticion.Estado == EstadoEvento.Finalizado)
            {
                return BadRequest("Para finalizar y bloquear el torneo utilice el cierre oficial en el acta.");
            }

            var evento = await _context.EventosGallera.FirstOrDefaultAsync(e => e.Id == id);
            if (evento is null)
            {
                return NotFound("Evento no encontrado.");
            }

            if (evento.Estado == EstadoEvento.Finalizado)
            {
                return BadRequest("No se puede cambiar el estado de un evento ya finalizado.");
            }

            if (evento.BlindadoPorDuenio && !EsUsuarioDuenio())
            {
                return StatusCode(StatusCodes.Status403Forbidden, new
                {
                    mensaje = "Este evento está blindado por el Dueño. Solo el propietario puede cambiar su estado."
                });
            }

            var estadoAnterior = evento.Estado;
            evento.Estado = peticion.Estado;

            int? peleaVentanaAbiertaId = null;
            if (peticion.Estado == EstadoEvento.EnProgreso
                && estadoAnterior != EstadoEvento.EnProgreso
                && evento.AbrirVentanaApuestasAlIniciar)
            {
                var ahora = DateTimeOffset.UtcNow;
                var existeAbierta = await _context.VentanasApuestasPelea
                    .AnyAsync(v => v.EventoId == id
                        && (v.Estado == EstadoVentanaApuestas.Abierta
                            || v.Estado == EstadoVentanaApuestas.CuentaRegresivaCierre)
                        && (v.FechaFinProgramadaUtc == null || v.FechaFinProgramadaUtc > ahora));

                if (!existeAbierta)
                {
                    var primeraProgramada = await _context.PeleasCombate
                        .AsNoTracking()
                        .Where(p => p.EventoId == id && p.Estado == EstadoPelea.Programada)
                        .OrderBy(p => p.NumeroPelea)
                        .FirstOrDefaultAsync();

                    if (primeraProgramada is not null)
                    {
                        var usuarioActual = HttpContext.Items.TryGetValue(
                            AutorizacionApiFiltro.ClaveUsuarioAutenticado,
                            out var valUsuario)
                            ? valUsuario as UsuarioSistema
                            : null;

                        _context.VentanasApuestasPelea.Add(new VentanaApuestasPelea
                        {
                            EventoId = id,
                            PeleaId = primeraProgramada.Id,
                            Estado = EstadoVentanaApuestas.Abierta,
                            DuracionSegundos = 0,
                            FechaInicioUtc = ahora,
                            FechaFinProgramadaUtc = null,
                            UsuarioAperturaId = usuarioActual?.Id,
                            NombreUsuarioApertura = usuarioActual?.NombreCompleto ?? "Inicio automático de evento"
                        });
                        peleaVentanaAbiertaId = primeraProgramada.Id;
                    }
                }
            }

            await _context.SaveChangesAsync();
            _transmisionesTorneo.Publicar(id, "EventoActualizado", peleaVentanaAbiertaId);
            if (peleaVentanaAbiertaId.HasValue)
            {
                _transmisionesApuestas.Publicar(id, "VentanaApuestasAbierta", peleaVentanaAbiertaId.Value);
            }
            await PublicarTvSiActivaAsync(id);
            return Ok(evento);
        }

        [RolesPermitidos(RolUsuario.Administrador)]
        [HttpPost("{id:int}/cerrar")]
        public async Task<IActionResult> CerrarYBloquearEvento(int id)
        {
            var usarTransaccion = _context.Database.IsRelational();
            await using var transaccion = usarTransaccion
                ? await _context.Database.BeginTransactionAsync()
                : null;

            EventoGallera? evento;
            if (usarTransaccion)
            {
                evento = await _context.EventosGallera
                    .FromSqlInterpolated($@"SELECT * FROM ""EventosGallera"" WHERE ""Id"" = {id} FOR UPDATE")
                    .FirstOrDefaultAsync();
            }
            else
            {
                evento = await _context.EventosGallera.FirstOrDefaultAsync(e => e.Id == id);
            }

            if (evento is null)
            {
                if (transaccion is not null) await transaccion.RollbackAsync();
                return NotFound("Evento no encontrado.");
            }

            if (evento.BlindadoPorDuenio && !EsUsuarioDuenio())
            {
                if (transaccion is not null) await transaccion.RollbackAsync();
                return StatusCode(StatusCodes.Status403Forbidden, new
                {
                    mensaje = "Este evento está blindado por el Dueño. Solo el propietario puede cerrarlo."
                });
            }

            if (evento.Estado == EstadoEvento.Finalizado)
            {
                if (transaccion is not null) await transaccion.RollbackAsync();
                return Ok(new { Mensaje = "El evento ya se encontraba finalizado.", FechaCierre = evento.FechaCierre });
            }

            var aportes = await _context.AportesApuestas
                .AsNoTracking()
                .Where(aporte => aporte.EventoId == id)
                .ToListAsync();

            var emparejamientos = await _context.EmparejamientosApuestas
                .AsNoTracking()
                .Where(emparejamiento => emparejamiento.EventoId == id)
                .ToListAsync();

            var apuestasSinLiquidar = aportes.Count(aporte =>
                    aporte.Estado == EstadoAporteApuesta.Pendiente
                    || aporte.Estado == EstadoAporteApuesta.EmparejadoParcial
                    || aporte.Estado == EstadoAporteApuesta.EmparejadoTotal)
                + emparejamientos.Count(emparejamiento =>
                    emparejamiento.Estado == EstadoEmparejamientoApuesta.Vigente);

            if (apuestasSinLiquidar > 0)
            {
                if (transaccion is not null) await transaccion.RollbackAsync();
                return BadRequest(new
                {
                    mensaje = $"No se puede cerrar el evento: hay {apuestasSinLiquidar} apuesta(s) sin liquidar."
                });
            }

            var premiosSinEntregar = aportes.Count(aporte =>
                MotorCalculoApuestas.CalcularPendienteEntrega(aporte) > 0m);

            if (premiosSinEntregar > 0)
            {
                if (transaccion is not null) await transaccion.RollbackAsync();
                return BadRequest(new
                {
                    mensaje = $"No se puede cerrar el evento: hay {premiosSinEntregar} premio(s) o devolución(es) pendientes de entrega."
                });
            }

            var numerosPelea = await _context.PeleasCombate
                .AsNoTracking()
                .Where(pelea => pelea.EventoId == id)
                .Select(pelea => new { pelea.Id, pelea.NumeroPelea })
                .ToListAsync();

            var movimientosComision = await _context.MovimientosTesoreria
                .AsNoTracking()
                .Where(movimiento => movimiento.EventoId == id
                    && movimiento.Categoria == CatalogosTesoreria.CategoriaComisionApuestas)
                .ToListAsync();

            var analisisComisiones = MotorCalculoTesoreria.AnalizarMovimientos(movimientosComision);
            var conciliacionesVigentes = analisisComisiones.Movimientos
                .Where(item => item.EstadoVigencia == EstadoVigenciaMovimientoTesoreria.Vigente)
                .Select(item => item.Movimiento)
                .ToList();

            var peleasConciliadasPorId = conciliacionesVigentes
                .Where(c => c.PeleaId.HasValue)
                .Select(c => c.PeleaId!.Value)
                .ToHashSet();
            var conceptosConciliados = conciliacionesVigentes
                .Select(c => c.Concepto)
                .ToHashSet(StringComparer.Ordinal);

            var comisionesPendientes = numerosPelea
                .Where(pelea =>
                {
                    var comisionRetenida = aportes
                        .Where(aporte => aporte.PeleaId == pelea.Id)
                        .Sum(aporte => aporte.MontoComisionCobradaSoles);
                    return comisionRetenida > 0m
                        && !peleasConciliadasPorId.Contains(pelea.Id)
                        && !conceptosConciliados.Contains(
                            $"Comisión de apuestas oficiales - Pelea #{pelea.NumeroPelea}");
                })
                .Select(pelea => pelea.NumeroPelea)
                .ToList();

            if (comisionesPendientes.Count > 0)
            {
                if (transaccion is not null) await transaccion.RollbackAsync();
                return BadRequest(new
                {
                    mensaje = $"No se puede cerrar el evento: las comisiones de las peleas #{string.Join(", #", comisionesPendientes)} aún no fueron conciliadas en Tesorería."
                });
            }

            var ventanasAbiertas = await _context.VentanasApuestasPelea
                .Where(v => v.EventoId == id
                    && (v.Estado == EstadoVentanaApuestas.Abierta
                        || v.Estado == EstadoVentanaApuestas.CuentaRegresivaCierre))
                .ToListAsync();
            var ahoraCierre = DateTimeOffset.UtcNow;
            foreach (var ventana in ventanasAbiertas)
            {
                ventana.Estado = EstadoVentanaApuestas.CerradaManual;
                ventana.FechaCierreRealUtc = ahoraCierre;
                ventana.NombreUsuarioCierre = "Cierre oficial de evento";
                ventana.MotivoCierre = "Ventana cerrada por clausura del evento.";
            }

            evento.Estado = EstadoEvento.Finalizado;
            evento.FechaCierre = ahoraCierre;
            evento.TvPublicaRevocada = true;
            evento.FechaRevocacionTv = ahoraCierre;
            await _context.SaveChangesAsync();

            if (transaccion is not null)
            {
                await transaccion.CommitAsync();
            }

            _transmisionesApuestas.Publicar(id, "EventoFinalizado");
            _transmisionesTorneo.Publicar(id, "EventoFinalizado");
            _transmisionesTv.PublicarCierreDefinitivo(id);

            await AplicarRetencionAutomaticaSiCorrespondeAsync(evento.EmpresaId);

            return Ok(new { Mensaje = "Evento finalizado y base de datos bloqueada para alteraciones.", FechaCierre = evento.FechaCierre });
        }

        [RolesPermitidos(RolUsuario.Administrador, RolUsuario.Tesorero)]
        [HttpGet("{id:int}/acta")]
        public async Task<ActionResult<ActaFinalEventoDto>> ObtenerActaFinal(int id)
        {
            try
            {
                var acta = await _cotejoServicio.GenerarActaFinalAsync(id);
                return Ok(acta);
            }
            catch (InvalidOperationException ex)
            {
                return NotFound(ex.Message);
            }
        }

        [RolesPermitidos(RolUsuario.Administrador, RolUsuario.Tesorero)]
        [HttpGet("{id:int}/liquidacion")]
        public async Task<ActionResult<ResumenLiquidacionFinancieraDto>> ObtenerLiquidacion(int id)
        {
            try
            {
                var liquidacion = await _cotejoServicio.ObtenerLiquidacionFinancieraAsync(id);
                return Ok(liquidacion);
            }
            catch (InvalidOperationException ex)
            {
                return NotFound(ex.Message);
            }
        }

        [RolesPermitidos(RolUsuario.Administrador)]
        [HttpPost("inicializar-ejemplo")]
        public async Task<IActionResult> InicializarEjemplo()
        {
            if (!_entorno.IsDevelopment())
            {
                return NotFound("Este recurso solo está disponible en entorno de desarrollo.");
            }

            await _cotejoServicio.InicializarDatosEjemploAsync();
            return Ok(new { Mensaje = "Datos de demostración del derbi inicializados exitosamente." });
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
                // Si el evento aún no está disponible para TV o no hay suscriptores activos, ignorar en este contexto.
            }
        }

        private async Task AplicarRetencionAutomaticaSiCorrespondeAsync(int empresaId)
        {
            if (_depuracionServicio is null)
            {
                return;
            }

            try
            {
                var usuario = HttpContext?.Items.TryGetValue(
                    AutorizacionApiFiltro.ClaveUsuarioAutenticado,
                    out var valor) == true
                    ? valor as UsuarioSistema
                    : null;

                await _depuracionServicio.AplicarRetencionAutomaticaDosEventosAsync(
                    empresaId,
                    usuario?.Id ?? 0,
                    usuario?.NombreUsuario ?? "sistema",
                    usuario?.NombreCompleto ?? "Retención automática del sistema",
                    usuario is not null ? JerarquiaRoles.ObtenerEtiquetaRol(usuario.Rol) : "Sistema");
            }
            catch
            {
                // No interrumpir el flujo operativo si no hay eventos finalizados elegibles
            }
        }

        private bool EsUsuarioDuenio()
        {
            return HttpContext.Items.TryGetValue(
                AutorizacionApiFiltro.ClaveUsuarioAutenticado,
                out var valor)
                && valor is UsuarioSistema usuario
                && usuario.Rol == RolUsuario.Duenio;
        }

        private bool PuedeVerCodigoTv()
        {
            return HttpContext.Items.TryGetValue(
                AutorizacionApiFiltro.ClaveUsuarioAutenticado,
                out var valor)
                && valor is UsuarioSistema usuario
                && (JerarquiaRoles.EsRolDirectivo(usuario.Rol)
                    || usuario.Rol == RolUsuario.OperadorEmparejamientosPactos
                    || usuario.Rol == RolUsuario.JuezPelea);
        }

        private async Task<string> GenerarCodigoPublicoUnicoAsync()
        {
            for (var intento = 0; intento < 8; intento++)
            {
                var candidato = CodigoPublicoEvento.Generar();
                var existe = await _context.EventosGallera
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .AnyAsync(e => e.CodigoPublico == candidato);
                if (!existe)
                {
                    return candidato;
                }
            }

            throw new InvalidOperationException("No se pudo generar un código público único para el evento.");
        }
    }
}
