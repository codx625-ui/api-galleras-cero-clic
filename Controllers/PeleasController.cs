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
    public class PeleasController : ControllerBase
    {
        private readonly ApplicationDbContext _context;
        private readonly ICotejoServicio _cotejoServicio;
        private readonly AdministradorTransmisionesApuestas _transmisionesApuestas;
        private readonly AdministradorTransmisionesTv _transmisionesTv;
        private readonly AdministradorTransmisionesTorneo _transmisionesTorneo;
        private readonly ILogger<PeleasController> _registro;

        public PeleasController(
            ApplicationDbContext context,
            ICotejoServicio cotejoServicio,
            AdministradorTransmisionesApuestas transmisionesApuestas,
            AdministradorTransmisionesTv transmisionesTv,
            AdministradorTransmisionesTorneo transmisionesTorneo,
            ILogger<PeleasController> registro)
        {
            _context = context;
            _cotejoServicio = cotejoServicio;
            _transmisionesApuestas = transmisionesApuestas;
            _transmisionesTv = transmisionesTv;
            _transmisionesTorneo = transmisionesTorneo;
            _registro = registro;
        }

        [RolesPermitidos(
            RolUsuario.Administrador,
            RolUsuario.JuezPelea,
            RolUsuario.OperadorEmparejamientosPactos,
            RolUsuario.MesaInscripcionBalanza,
            RolUsuario.OperadorApuestas)]
        [HttpGet]
        public async Task<ActionResult<IEnumerable<PeleaCombate>>> ObtenerTodas(
            [FromQuery] int? eventoId,
            [FromQuery] TipoPelea? tipoPelea,
            [FromQuery] bool incluirFotos = true,
            [FromQuery] bool fotosComoUrl = false)
        {
            var usuario = ObtenerUsuarioAutenticado();
            if (usuario is null)
            {
                return Unauthorized("Inicie sesión para consultar las peleas.");
            }

            var puedeVerPii = PuedeVerDatosContacto(usuario);
            var puedeVerNotasJuez = PuedeVerNotasJuez(usuario);
            var consulta = _context.PeleasCombate
                .AsNoTracking()
                .AsQueryable();

            if (eventoId.HasValue)
            {
                consulta = consulta.Where(p => p.EventoId == eventoId.Value);
            }

            if (tipoPelea.HasValue)
            {
                consulta = consulta.Where(p => p.TipoPelea == tipoPelea.Value);
            }

            List<PeleaCombate> peleas;
            if (!incluirFotos)
            {
                peleas = await consulta
                    .OrderBy(p => p.NumeroPelea)
                    .Select(p => new PeleaCombate
                    {
                        Id = p.Id,
                        EmpresaId = p.EmpresaId,
                        EventoId = p.EventoId,
                        NumeroPelea = p.NumeroPelea,
                        GalloRojoId = p.GalloRojoId,
                        GalloAzulId = p.GalloAzulId,
                        DiferenciaPesoGramos = p.DiferenciaPesoGramos,
                        EsPactoManual = p.EsPactoManual,
                        TipoPelea = p.TipoPelea,
                        MotivoPactoLibre = p.MotivoPactoLibre,
                        MontoApuestaPactadaSoles = p.MontoApuestaPactadaSoles,
                        Estado = p.Estado,
                        Resultado = p.Resultado,
                        GalloGanadorId = p.GalloGanadorId,
                        GalponGanadoraId = p.GalponGanadoraId,
                        DuracionSegundos = p.DuracionSegundos,
                        SinLimiteTiempo = p.SinLimiteTiempo,
                        TiempoLimitePersonalizadoSegundos = p.TiempoLimitePersonalizadoSegundos,
                        FechaInicioReloj = p.FechaInicioReloj,
                        VersionRegistro = p.VersionRegistro,
                        MotivoFin = p.MotivoFin,
                        NotasJuez = puedeVerNotasJuez ? p.NotasJuez : null,
                        FechaInicio = p.FechaInicio,
                        FechaFinalizacion = p.FechaFinalizacion,
                        Evento = null,
                        GalloRojo = p.GalloRojo == null ? null : new GalloCombate
                        {
                            Id = p.GalloRojo.Id,
                            EventoId = p.GalloRojo.EventoId,
                            GalponId = p.GalloRojo.GalponId,
                            NumeroAnillo = p.GalloRojo.NumeroAnillo,
                            PesoGramos = p.GalloRojo.PesoGramos,
                            ColorPluma = p.GalloRojo.ColorPluma,
                            TipoArma = p.GalloRojo.TipoArma,
                            EstadoSanitario = p.GalloRojo.EstadoSanitario,
                            MotivoObservacion = p.GalloRojo.MotivoObservacion,
                            CasillaJaula = p.GalloRojo.CasillaJaula,
                            FechaPesaje = p.GalloRojo.FechaPesaje,
                            Galpon = p.GalloRojo.Galpon == null ? null : new Galpon
                            {
                                Id = p.GalloRojo.Galpon.Id,
                                EventoId = p.GalloRojo.Galpon.EventoId,
                                NombreGalpon = p.GalloRojo.Galpon.NombreGalpon,
                                NombreDuenio = p.GalloRojo.Galpon.NombreDuenio,
                                DocumentoIdentidad = puedeVerPii ? p.GalloRojo.Galpon.DocumentoIdentidad : null,
                                Telefono = puedeVerPii ? p.GalloRojo.Galpon.Telefono : null,
                                Ciudad = p.GalloRojo.Galpon.Ciudad,
                                Pais = p.GalloRojo.Galpon.Pais,
                                FotoUrl = null,
                                FechaRegistro = p.GalloRojo.Galpon.FechaRegistro
                            }
                        },
                        GalloAzul = p.GalloAzul == null ? null : new GalloCombate
                        {
                            Id = p.GalloAzul.Id,
                            EventoId = p.GalloAzul.EventoId,
                            GalponId = p.GalloAzul.GalponId,
                            NumeroAnillo = p.GalloAzul.NumeroAnillo,
                            PesoGramos = p.GalloAzul.PesoGramos,
                            ColorPluma = p.GalloAzul.ColorPluma,
                            TipoArma = p.GalloAzul.TipoArma,
                            EstadoSanitario = p.GalloAzul.EstadoSanitario,
                            MotivoObservacion = p.GalloAzul.MotivoObservacion,
                            CasillaJaula = p.GalloAzul.CasillaJaula,
                            FechaPesaje = p.GalloAzul.FechaPesaje,
                            Galpon = p.GalloAzul.Galpon == null ? null : new Galpon
                            {
                                Id = p.GalloAzul.Galpon.Id,
                                EventoId = p.GalloAzul.Galpon.EventoId,
                                NombreGalpon = p.GalloAzul.Galpon.NombreGalpon,
                                NombreDuenio = p.GalloAzul.Galpon.NombreDuenio,
                                DocumentoIdentidad = puedeVerPii ? p.GalloAzul.Galpon.DocumentoIdentidad : null,
                                Telefono = puedeVerPii ? p.GalloAzul.Galpon.Telefono : null,
                                Ciudad = p.GalloAzul.Galpon.Ciudad,
                                Pais = p.GalloAzul.Galpon.Pais,
                                FotoUrl = null,
                                FechaRegistro = p.GalloAzul.Galpon.FechaRegistro
                            }
                        }
                    })
                    .ToListAsync();
            }
            else
            {
                peleas = await consulta
                    .Include(p => p.Evento)
                    .Include(p => p.GalloRojo)!.ThenInclude(g => g!.Galpon)
                    .Include(p => p.GalloAzul)!.ThenInclude(g => g!.Galpon)
                    .OrderBy(p => p.NumeroPelea)
                    .ToListAsync();

                if (fotosComoUrl)
                {
                    foreach (var pelea in peleas)
                    {
                        AplicarFotosUrlLigera(pelea);
                    }
                }

                foreach (var pelea in peleas)
                {
                    AplicarRedaccionSegunRol(pelea, puedeVerPii, puedeVerNotasJuez);
                }
            }

            foreach (var pelea in peleas)
            {
                pelea.DuracionSegundos = ReglasRuedo.ObtenerDuracionActual(
                    pelea,
                    ReglasRuedo.ObtenerLimiteEfectivoSegundos(pelea));
            }

            await EnriquecerAuditoriaDictamenAsync(peleas);
            await EnriquecerVentanasApuestasAsync(peleas);
            return Ok(peleas);
        }

        [RolesPermitidos(
            RolUsuario.Administrador,
            RolUsuario.JuezPelea,
            RolUsuario.OperadorEmparejamientosPactos,
            RolUsuario.MesaInscripcionBalanza,
            RolUsuario.OperadorApuestas)]
        [HttpGet("{id:int}")]
        public async Task<ActionResult<PeleaCombate>> ObtenerPorId(int id, [FromQuery] bool fotosComoUrl = false)
        {
            var usuario = ObtenerUsuarioAutenticado();
            if (usuario is null)
            {
                return Unauthorized("Inicie sesión para consultar las peleas.");
            }

            var pelea = await ObtenerPeleaCompletaAsync(id);
            if (pelea is null)
            {
                return NotFound("Pelea no encontrada.");
            }

            if (fotosComoUrl)
            {
                AplicarFotosUrlLigera(pelea);
            }

            pelea.DuracionSegundos = ReglasRuedo.ObtenerDuracionActual(
                pelea,
                ReglasRuedo.ObtenerLimiteEfectivoSegundos(pelea));
            AplicarRedaccionSegunRol(pelea, PuedeVerDatosContacto(usuario), PuedeVerNotasJuez(usuario));
            await EnriquecerAuditoriaDictamenAsync([pelea]);
            await EnriquecerVentanasApuestasAsync([pelea]);
            return Ok(pelea);
        }

        [RolesPermitidos(RolUsuario.Administrador, RolUsuario.OperadorEmparejamientosPactos)]
        [HttpPost("pactada-libre")]
        public async Task<ActionResult<PeleaCombate>> RegistrarPactoLibre(
            [FromBody] PeticionPactoLibreDto peticion)
        {
            var usuario = ObtenerUsuarioAutenticado();
            if (usuario is null)
            {
                return Unauthorized("Inicie sesión para registrar una pelea pactada.");
            }

            if (!JerarquiaRoles.EsRolDirectivo(usuario.Rol)
                && usuario.Rol != RolUsuario.OperadorEmparejamientosPactos)
            {
                return StatusCode(StatusCodes.Status403Forbidden);
            }

            try
            {
                var pelea = await _cotejoServicio.RegistrarPactoLibreAsync(peticion);
                _transmisionesApuestas.Publicar(pelea.EventoId, "ProgramaCombatesActualizado", pelea.Id);
                _transmisionesTorneo.Publicar(pelea.EventoId, "ProgramaCombatesActualizado", pelea.Id);
                await PublicarActualizacionTvSiActivaAsync(pelea.EventoId);
                return CreatedAtAction(nameof(ObtenerPorId), new { id = pelea.Id }, pelea);
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { mensaje = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { mensaje = ex.Message });
            }
        }

        [RolesPermitidos(RolUsuario.Administrador, RolUsuario.OperadorEmparejamientosPactos)]
        [HttpPost("{id:int}/intercambiar-esquinas")]
        public async Task<ActionResult<PeleaCombate>> IntercambiarEsquinas(int id)
        {
            try
            {
                var pelea = await _cotejoServicio.IntercambiarEsquinasAsync(id);
                _transmisionesApuestas.Publicar(pelea.EventoId, "ProgramaCombatesActualizado", pelea.Id);
                _transmisionesTorneo.Publicar(pelea.EventoId, "ProgramaCombatesActualizado", pelea.Id);
                await PublicarActualizacionTvSiActivaAsync(pelea.EventoId);
                return Ok(pelea);
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { mensaje = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { mensaje = ex.Message });
            }
        }

        [RolesPermitidos(RolUsuario.Administrador, RolUsuario.OperadorEmparejamientosPactos)]
        [HttpPut("reordenar/{eventoId:int}")]
        public async Task<ActionResult<IEnumerable<PeleaCombate>>> ReordenarPeleas(
            int eventoId,
            [FromBody] PeticionReordenarPeleasDto peticion)
        {
            try
            {
                var peleas = await _cotejoServicio.ReordenarPeleasProgramadasAsync(
                    eventoId,
                    peticion.OrdenPeleaIds);
                _transmisionesApuestas.Publicar(eventoId, "ProgramaCombatesActualizado");
                _transmisionesTorneo.Publicar(eventoId, "ProgramaCombatesActualizado");
                await PublicarActualizacionTvSiActivaAsync(eventoId);
                return Ok(peleas);
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { mensaje = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { mensaje = ex.Message });
            }
        }

        [RolesPermitidos(RolUsuario.Administrador, RolUsuario.OperadorEmparejamientosPactos)]
        [HttpDelete("{id:int}")]
        public async Task<IActionResult> AnularPelea(int id)
        {
            try
            {
                var eventoId = await _cotejoServicio.AnularPeleaProgramadaAsync(id);
                _transmisionesApuestas.Publicar(eventoId, "ProgramaCombatesActualizado", id);
                _transmisionesTorneo.Publicar(eventoId, "ProgramaCombatesActualizado", id);
                await PublicarActualizacionTvSiActivaAsync(eventoId);
                return NoContent();
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { mensaje = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { mensaje = ex.Message });
            }
        }

        [RolesPermitidos(RolUsuario.Administrador, RolUsuario.JuezPelea)]
        [HttpPost("{id:int}/reloj")]
        public async Task<IActionResult> ActualizarReloj(int id, PeticionControlRelojDto peticion)
        {
            var usuario = ObtenerUsuarioAutenticado();
            if (usuario is null)
            {
                return Unauthorized("Inicie sesión para controlar el reloj.");
            }

            if (usuario.Rol != RolUsuario.JuezPelea && !JerarquiaRoles.EsRolDirectivo(usuario.Rol))
            {
                return StatusCode(StatusCodes.Status403Forbidden);
            }

            if (peticion.NuevoEstado != EstadoPelea.EnRuedo
                && peticion.NuevoEstado != EstadoPelea.Pausada)
            {
                return BadRequest("El reloj solo puede iniciarse, reanudarse o pausarse.");
            }

            if (peticion.SegundosTranscurridos < 0 || peticion.SegundosTranscurridos > 7200)
            {
                return BadRequest("El tiempo enviado está fuera del rango permitido.");
            }

            var usarTransaccion = _context.Database.IsRelational();
            await using var transaccion = usarTransaccion
                ? await _context.Database.BeginTransactionAsync()
                : null;

            PeleaCombate? pelea;
            try
            {
                if (usarTransaccion)
                {
                    await _context.PeleasCombate
                        .FromSqlInterpolated($"SELECT * FROM \"PeleasCombate\" WHERE \"Id\" = {id} FOR UPDATE")
                        .AsNoTracking()
                        .FirstOrDefaultAsync();
                }

                pelea = await ObtenerPeleaCompletaAsync(id);
                if (pelea is null)
                {
                    if (transaccion is not null) await transaccion.RollbackAsync();
                    return NotFound("Pelea no encontrada.");
                }

                if (pelea.Evento?.Estado == EstadoEvento.Finalizado
                    || pelea.Estado == EstadoPelea.Finalizada
                    || pelea.Estado == EstadoPelea.Descalificada)
                {
                    if (transaccion is not null) await transaccion.RollbackAsync();
                    return Conflict("La pelea o el evento ya fueron finalizados.");
                }

                if (ReglasRuedo.TieneConflictoDeVersion(pelea, peticion.VersionRegistro))
                {
                    if (transaccion is not null) await transaccion.RollbackAsync();
                    return Conflict("Otro usuario modificó el reloj o estado de esta pelea. Se actualizaron los datos vigentes.");
                }

                var limiteSegundos = ReglasRuedo.ObtenerLimiteEfectivoSegundos(pelea);
                var ahora = DateTimeOffset.UtcNow;
                var duracionActual = ReglasRuedo.ObtenerDuracionActual(pelea, limiteSegundos, ahora);

                if (peticion.NuevoEstado == EstadoPelea.EnRuedo)
                {
                    if (limiteSegundos.HasValue && duracionActual >= limiteSegundos.Value)
                    {
                        if (transaccion is not null) await transaccion.RollbackAsync();
                        return Conflict("Se alcanzó el límite de tiempo y el reloj no puede reanudarse.");
                    }

                    if (pelea.Estado != EstadoPelea.EnRuedo)
                    {
                        if (usarTransaccion)
                        {
                            await _context.EventosGallera
                                .FromSqlInterpolated($"SELECT * FROM \"EventosGallera\" WHERE \"Id\" = {pelea.EventoId} FOR UPDATE")
                                .IgnoreQueryFilters()
                                .AsNoTracking()
                                .FirstOrDefaultAsync();
                        }

                        var otraPeleaActiva = await _context.PeleasCombate
                            .AsNoTracking()
                            .Where(p => p.EventoId == pelea.EventoId
                                && p.Id != pelea.Id
                                && (p.Estado == EstadoPelea.EnRuedo || p.Estado == EstadoPelea.Pausada))
                            .Select(p => (int?)p.NumeroPelea)
                            .FirstOrDefaultAsync();

                        if (otraPeleaActiva.HasValue)
                        {
                            if (transaccion is not null) await transaccion.RollbackAsync();
                            return Conflict($"La Pelea #{otraPeleaActiva.Value} aún está activa en ruedo. Finalícela antes de iniciar otra.");
                        }

                        var nombreOperador = !string.IsNullOrWhiteSpace(usuario.NombreCompleto)
                            ? (usuario.NombreCompleto.Length > 120 ? usuario.NombreCompleto[..120] : usuario.NombreCompleto)
                            : usuario.NombreUsuario;

                        pelea.FechaInicio ??= ahora;
                        pelea.FechaInicioReloj = ahora;
                        pelea.Estado = EstadoPelea.EnRuedo;
                        pelea.VersionRegistro++;

                        // Al iniciar el combate se cierra automaticamente cualquier ventana de apuestas
                        // abierta del evento para desbloquear pagos y se anulan pactos pendientes sin custodia cobrada de la pelea que inicia.
                        var ventanasAbiertas = await _context.VentanasApuestasPelea
                            .Where(v => v.EventoId == pelea.EventoId
                                && (v.Estado == EstadoVentanaApuestas.Abierta
                                    || v.Estado == EstadoVentanaApuestas.CuentaRegresivaCierre))
                            .ToListAsync();

                        foreach (var ventana in ventanasAbiertas)
                        {
                            ventana.Estado = EstadoVentanaApuestas.CerradaPorInicioPelea;
                            ventana.FechaCierreRealUtc = ahora;
                            ventana.UsuarioCierreId = usuario.Id;
                            ventana.NombreUsuarioCierre = nombreOperador;
                            ventana.MotivoCierre = ventana.PeleaId == pelea.Id
                                ? "Cerrada automáticamente al iniciar el combate en ruedo."
                                : $"Cerrada automáticamente al iniciar la Pelea #{pelea.NumeroPelea} en ruedo.";
                        }

                        var pactosSinCustodia = await _context.PactosApuesta
                            .Where(p => p.EventoId == pelea.EventoId
                                && p.PeleaId == pelea.Id
                                && p.Estado == EstadoPactoApuesta.PendienteCustodia)
                            .ToListAsync();

                        foreach (var pacto in pactosSinCustodia)
                        {
                            pacto.Estado = EstadoPactoApuesta.Anulado;
                            pacto.FechaAnulacion = ahora;
                            pacto.UsuarioAnulacionId = usuario.Id;
                            pacto.UsuarioAnulacion = nombreOperador;
                            pacto.MotivoAnulacion = "Custodia no recibida en caja de apuestas antes del inicio del combate.";
                        }
                    }
                }
                else if (pelea.Estado == EstadoPelea.EnRuedo)
                {
                    pelea.DuracionSegundos = duracionActual;
                    pelea.FechaInicioReloj = null;
                    pelea.Estado = EstadoPelea.Pausada;
                    pelea.VersionRegistro++;
                }
                else if (pelea.Estado != EstadoPelea.Pausada)
                {
                    if (transaccion is not null) await transaccion.RollbackAsync();
                    return Conflict("El reloj solo se puede pausar después de iniciar la pelea.");
                }

                await _context.SaveChangesAsync();
                if (transaccion is not null)
                {
                    await transaccion.CommitAsync();
                }
            }
            catch (DbUpdateConcurrencyException)
            {
                if (transaccion is not null) await transaccion.RollbackAsync();
                return Conflict("Otro usuario modificó el reloj o estado de esta pelea. Actualice la vista.");
            }
            catch
            {
                if (transaccion is not null) await transaccion.RollbackAsync();
                throw;
            }

            pelea.DuracionSegundos = ReglasRuedo.ObtenerDuracionActual(
                pelea,
                ReglasRuedo.ObtenerLimiteEfectivoSegundos(pelea));
            await EnriquecerVentanasApuestasAsync([pelea]);
            _transmisionesApuestas.Publicar(pelea.EventoId, "EstadoPeleaActualizado", pelea.Id);
            _transmisionesTorneo.Publicar(pelea.EventoId, "EstadoPeleaActualizado", pelea.Id);
            await PublicarActualizacionTvSiActivaAsync(pelea.EventoId);
            return Ok(pelea);
        }

        [RolesPermitidos(RolUsuario.Administrador, RolUsuario.JuezPelea)]
        [HttpPost("{id:int}/iniciar-cierre-apuestas")]
        public async Task<ActionResult<PeleaCombate>> IniciarCierreApuestas(
            int id,
            [FromBody] PeticionIniciarCierreApuestasDto? peticion = null)
        {
            var usuario = ObtenerUsuarioAutenticado();
            if (usuario is null)
            {
                return Unauthorized("Inicie sesión para iniciar el cierre de apuestas.");
            }

            if (usuario.Rol != RolUsuario.JuezPelea && !JerarquiaRoles.EsRolDirectivo(usuario.Rol))
            {
                return StatusCode(StatusCodes.Status403Forbidden);
            }

            var usarTransaccion = _context.Database.IsRelational();
            await using var transaccion = usarTransaccion
                ? await _context.Database.BeginTransactionAsync()
                : null;

            PeleaCombate? pelea;
            try
            {
                if (usarTransaccion)
                {
                    await _context.PeleasCombate
                        .FromSqlInterpolated($"SELECT * FROM \"PeleasCombate\" WHERE \"Id\" = {id} FOR UPDATE")
                        .AsNoTracking()
                        .FirstOrDefaultAsync();
                }

                pelea = await ObtenerPeleaCompletaAsync(id);
                if (pelea is null)
                {
                    if (transaccion is not null) await transaccion.RollbackAsync();
                    return NotFound("Pelea no encontrada.");
                }

                if (pelea.Evento?.Estado == EstadoEvento.Finalizado)
                {
                    if (transaccion is not null) await transaccion.RollbackAsync();
                    return Conflict("El evento ya fue finalizado.");
                }

                if (pelea.Estado != EstadoPelea.Programada)
                {
                    if (transaccion is not null) await transaccion.RollbackAsync();
                    return Conflict("La cuenta regresiva de cierre de apuestas solo aplica a peleas programadas antes de iniciar.");
                }

                if (usarTransaccion)
                {
                    await _context.EventosGallera
                        .FromSqlInterpolated($"SELECT * FROM \"EventosGallera\" WHERE \"Id\" = {pelea.EventoId} FOR UPDATE")
                        .IgnoreQueryFilters()
                        .AsNoTracking()
                        .FirstOrDefaultAsync();
                }

                var peleaActivaEnRuedo = await _context.PeleasCombate
                    .AsNoTracking()
                    .Where(p => p.EventoId == pelea.EventoId
                        && p.Id != pelea.Id
                        && (p.Estado == EstadoPelea.EnRuedo || p.Estado == EstadoPelea.Pausada))
                    .Select(p => (int?)p.NumeroPelea)
                    .FirstOrDefaultAsync();

                if (peleaActivaEnRuedo.HasValue)
                {
                    if (transaccion is not null) await transaccion.RollbackAsync();
                    return Conflict($"La Pelea #{peleaActivaEnRuedo.Value} aún está en ruedo. Finalícela antes de llamar a cierre de apuestas de la siguiente.");
                }

                var ahora = DateTimeOffset.UtcNow;
                var duracionSegundos = Math.Clamp(
                    peticion?.DuracionSegundos ?? pelea.Evento?.DuracionVentanaApuestasSegundos ?? ReglasElegibilidadGallo.DuracionDefectoVentanaSegundos,
                    60,
                    600);

                var nombreJuezBruto = !string.IsNullOrWhiteSpace(usuario.NombreCompleto)
                    ? usuario.NombreCompleto
                    : usuario.NombreUsuario;
                var nombreJuez = nombreJuezBruto.Length > 120 ? nombreJuezBruto[..120] : nombreJuezBruto;

                var ventanaExistente = await _context.VentanasApuestasPelea
                    .Where(v => v.EventoId == pelea.EventoId && v.PeleaId == pelea.Id)
                    .OrderByDescending(v => v.Id)
                    .FirstOrDefaultAsync();

                var otrasAbiertas = await _context.VentanasApuestasPelea
                    .Where(v => v.EventoId == pelea.EventoId
                        && v.PeleaId != pelea.Id
                        && (v.Estado == EstadoVentanaApuestas.Abierta
                            || v.Estado == EstadoVentanaApuestas.CuentaRegresivaCierre))
                    .ToListAsync();

                if (ventanaExistente is not null)
                {
                    var eval = ReglasElegibilidadGallo.EvaluarVentana(ventanaExistente, ahora);
                    if (eval.EnCuentaRegresiva && eval.EstaAbiertaVigente)
                    {
                        if (transaccion is not null) await transaccion.RollbackAsync();
                        await EnriquecerVentanasApuestasAsync([pelea]);
                        return Ok(pelea);
                    }

                    if (ventanaExistente.Estado == EstadoVentanaApuestas.Abierta && !eval.ExpiroPorTiempo)
                    {
                        foreach (var otra in otrasAbiertas)
                        {
                            otra.Estado = EstadoVentanaApuestas.CerradaManual;
                            otra.FechaCierreRealUtc = ahora;
                            otra.UsuarioCierreId = usuario.Id;
                            otra.NombreUsuarioCierre = nombreJuez;
                            otra.MotivoCierre = $"Cerrada automáticamente al llamar a cierre de apuestas de la Pelea #{pelea.NumeroPelea}.";
                        }

                        ventanaExistente.Estado = EstadoVentanaApuestas.CuentaRegresivaCierre;
                        ventanaExistente.DuracionSegundos = duracionSegundos;
                        ventanaExistente.FechaInicioCuentaRegresivaUtc = ahora;
                        ventanaExistente.FechaFinProgramadaUtc = ahora.AddSeconds(duracionSegundos);
                        ventanaExistente.NombreUsuarioCuentaRegresiva = nombreJuez;
                    }
                    else
                    {
                        if (transaccion is not null) await transaccion.RollbackAsync();
                        return Conflict("Las apuestas de esta pelea ya fueron cerradas.");
                    }
                }
                else
                {
                    foreach (var otra in otrasAbiertas)
                    {
                        otra.Estado = EstadoVentanaApuestas.CerradaManual;
                        otra.FechaCierreRealUtc = ahora;
                        otra.UsuarioCierreId = usuario.Id;
                        otra.NombreUsuarioCierre = nombreJuez;
                        otra.MotivoCierre = $"Cerrada automáticamente al llamar a cierre de apuestas de la Pelea #{pelea.NumeroPelea}.";
                    }

                    _context.VentanasApuestasPelea.Add(new VentanaApuestasPelea
                    {
                        EventoId = pelea.EventoId,
                        PeleaId = pelea.Id,
                        Estado = EstadoVentanaApuestas.CuentaRegresivaCierre,
                        DuracionSegundos = duracionSegundos,
                        FechaInicioUtc = ahora,
                        FechaInicioCuentaRegresivaUtc = ahora,
                        FechaFinProgramadaUtc = ahora.AddSeconds(duracionSegundos),
                        UsuarioAperturaId = usuario.Id,
                        NombreUsuarioApertura = nombreJuez,
                        NombreUsuarioCuentaRegresiva = nombreJuez
                    });
                }

                await _context.SaveChangesAsync();
                if (transaccion is not null)
                {
                    await transaccion.CommitAsync();
                }
            }
            catch
            {
                if (transaccion is not null) await transaccion.RollbackAsync();
                throw;
            }

            await EnriquecerVentanasApuestasAsync([pelea]);

            _transmisionesApuestas.Publicar(pelea.EventoId, "CuentaRegresivaApuestasIniciada", pelea.Id);
            _transmisionesTorneo.Publicar(pelea.EventoId, "CuentaRegresivaApuestasIniciada", pelea.Id);
            await PublicarActualizacionTvSiActivaAsync(pelea.EventoId);
            return Ok(pelea);
        }

        [RolesPermitidos(RolUsuario.Administrador, RolUsuario.JuezPelea)]
        [HttpPut("{id:int}/configurar-tiempo")]
        public async Task<ActionResult<PeleaCombate>> ConfigurarTiempo(
            int id,
            [FromBody] PeticionConfigurarTiempoPeleaDto peticion)
        {
            var usuario = ObtenerUsuarioAutenticado();
            if (usuario is null)
            {
                return Unauthorized("Inicie sesión para configurar el tiempo del combate.");
            }

            if (usuario.Rol != RolUsuario.JuezPelea && !JerarquiaRoles.EsRolDirectivo(usuario.Rol))
            {
                return StatusCode(StatusCodes.Status403Forbidden);
            }

            await using var transaccion = await _context.Database.BeginTransactionAsync();
            PeleaCombate? pelea;
            try
            {
                pelea = await _context.PeleasCombate
                    .FromSqlInterpolated($@"
                        SELECT *
                        FROM ""PeleasCombate""
                        WHERE ""Id"" = {id}
                          AND ""EmpresaId"" = {usuario.EmpresaId}
                        FOR UPDATE")
                    .Include(p => p.Evento)
                    .Include(p => p.GalloRojo)!.ThenInclude(g => g!.Galpon)
                    .Include(p => p.GalloAzul)!.ThenInclude(g => g!.Galpon)
                    .FirstOrDefaultAsync();

                if (pelea is null)
                {
                    await transaccion.RollbackAsync();
                    return NotFound("Pelea no encontrada.");
                }

                if (pelea.Evento?.Estado == EstadoEvento.Finalizado
                    || pelea.Estado == EstadoPelea.Finalizada
                    || pelea.Estado == EstadoPelea.Descalificada)
                {
                    await transaccion.RollbackAsync();
                    return Conflict("La pelea o el evento ya fueron finalizados.");
                }

                if (ReglasRuedo.TieneConflictoDeVersion(pelea, peticion.VersionRegistro))
                {
                    await transaccion.RollbackAsync();
                    return Conflict("Otro usuario modificó el reloj o estado de esta pelea. Se actualizaron los datos vigentes.");
                }

                var ahora = DateTimeOffset.UtcNow;
                var limiteActual = ReglasRuedo.ObtenerLimiteEfectivoSegundos(pelea);
                var duracionActual = ReglasRuedo.ObtenerDuracionActual(pelea, limiteActual, ahora);

                if (peticion.SinLimiteTiempo)
                {
                    pelea.SinLimiteTiempo = true;
                    pelea.TiempoLimitePersonalizadoSegundos = null;
                }
                else
                {
                    if (!peticion.MinutosLimite.HasValue || peticion.MinutosLimite.Value < 1 || peticion.MinutosLimite.Value > 120)
                    {
                        await transaccion.RollbackAsync();
                        return BadRequest("Seleccione un tiempo válido entre 1 y 120 minutos.");
                    }

                    var nuevosSegundos = peticion.MinutosLimite.Value * 60;
                    if (duracionActual > nuevosSegundos)
                    {
                        await transaccion.RollbackAsync();
                        return BadRequest("El tiempo elegido no puede ser menor al tiempo ya transcurrido en el combate.");
                    }

                    pelea.SinLimiteTiempo = false;
                    pelea.TiempoLimitePersonalizadoSegundos = nuevosSegundos;
                }

                pelea.VersionRegistro++;
                await _context.SaveChangesAsync();
                await transaccion.CommitAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                await transaccion.RollbackAsync();
                return Conflict("Otro usuario modificó esta pelea. Actualice los datos antes de continuar.");
            }
            catch
            {
                await transaccion.RollbackAsync();
                throw;
            }

            pelea.DuracionSegundos = ReglasRuedo.ObtenerDuracionActual(
                pelea,
                ReglasRuedo.ObtenerLimiteEfectivoSegundos(pelea));
            await EnriquecerVentanasApuestasAsync([pelea]);
            _transmisionesApuestas.Publicar(pelea.EventoId, "EstadoPeleaActualizado", pelea.Id);
            _transmisionesTorneo.Publicar(pelea.EventoId, "EstadoPeleaActualizado", pelea.Id);
            await PublicarActualizacionTvSiActivaAsync(pelea.EventoId);
            return Ok(pelea);
        }

        [RolesPermitidos(RolUsuario.Administrador, RolUsuario.JuezPelea)]
        [HttpPost("{id:int}/dictamen")]
        public async Task<IActionResult> RegistrarDictamen(int id, PeticionDictamenJuezDto peticion)
        {
            var usuario = ObtenerUsuarioAutenticado();
            if (usuario is null)
            {
                return Unauthorized("Inicie sesión para registrar un dictamen.");
            }

            if (usuario.Rol != RolUsuario.JuezPelea && !JerarquiaRoles.EsRolDirectivo(usuario.Rol))
            {
                return StatusCode(StatusCodes.Status403Forbidden);
            }

            if (!Enum.IsDefined(peticion.Resultado) || peticion.Resultado == ResultadoPelea.Pendiente)
            {
                return BadRequest("El resultado del dictamen no es válido.");
            }

            if (!Enum.IsDefined(peticion.MotivoFin) || peticion.MotivoFin == MotivoFinalizacionPelea.Pendiente)
            {
                return BadRequest("El motivo de finalización del dictamen no es válido.");
            }

            var nombreJuez = !string.IsNullOrWhiteSpace(usuario.NombreCompleto)
                ? usuario.NombreCompleto
                : usuario.NombreUsuario;

            var usarTransaccion = _context.Database.IsRelational();
            await using var transaccion = usarTransaccion
                ? await _context.Database.BeginTransactionAsync()
                : null;

            PeleaCombate? pelea;
            DictamenPelea dictamen;
            try
            {
                if (usarTransaccion)
                {
                    // Bloquea la pelea antes de emitir voto o evaluar quórum para evitar votos huérfanos y carreras.
                    await _context.PeleasCombate
                        .FromSqlInterpolated($@"SELECT * FROM ""PeleasCombate"" WHERE ""Id"" = {id} FOR UPDATE")
                        .AsNoTracking()
                        .FirstOrDefaultAsync();
                }

                pelea = await ObtenerPeleaCompletaAsync(id);
                if (pelea is null)
                {
                    if (transaccion is not null) await transaccion.RollbackAsync();
                    return NotFound("Pelea no encontrada.");
                }

                var limiteSegundos = ReglasRuedo.ObtenerLimiteEfectivoSegundos(pelea);
                var ahora = DateTimeOffset.UtcNow;
                var validacion = ReglasRuedo.ValidarSolicitudDictamen(
                    pelea,
                    peticion.Resultado,
                    peticion.MotivoFin,
                    peticion.VersionRegistro,
                    limiteSegundos,
                    ahora);

                if (!validacion.EsValido)
                {
                    if (transaccion is not null) await transaccion.RollbackAsync();
                    return StatusCode(validacion.CodigoHttp, validacion.MensajeError);
                }

                var votoExistente = await _context.DictamenesPelea
                    .AsNoTracking()
                    .AnyAsync(d => d.PeleaId == pelea.Id && d.JuezUsuarioId == usuario.Id);
                if (votoExistente)
                {
                    if (transaccion is not null) await transaccion.RollbackAsync();
                    return Conflict("Este juez ya emitió su dictamen para la pelea activa.");
                }

                dictamen = new DictamenPelea
                {
                    PeleaId = pelea.Id,
                    JuezUsuarioId = usuario.Id,
                    Resultado = peticion.Resultado,
                    DuracionSegundos = validacion.DuracionFinalSegundos,
                    MotivoFin = peticion.MotivoFin,
                    NotasJuez = string.IsNullOrWhiteSpace(peticion.NotasJuez)
                        ? null
                        : (peticion.NotasJuez.Trim().Length > 500 ? peticion.NotasJuez.Trim()[..500] : peticion.NotasJuez.Trim()),
                    FechaRegistro = ahora
                };
                _context.DictamenesPelea.Add(dictamen);

                var resultadoFinal = peticion.Resultado;
                var motivoFinal = peticion.MotivoFin;
                var duracionFinal = validacion.DuracionFinalSegundos;
                var notasFinal = dictamen.NotasJuez;
                var votacionFinalizada = false;

                var cantidadJuecesActivos = await _context.UsuariosSistema
                    .AsNoTracking()
                    .CountAsync(u => u.Rol == RolUsuario.JuezPelea && u.Activo && !u.SuspendidoPorPlataforma);

                if (JerarquiaRoles.EsRolDirectivo(usuario.Rol) || cantidadJuecesActivos <= 1)
                {
                    votacionFinalizada = true;
                }
                else
                {
                    await _context.SaveChangesAsync();

                    var votos = await _context.DictamenesPelea
                        .AsNoTracking()
                        .Where(d => d.PeleaId == pelea.Id)
                        .OrderBy(d => d.FechaRegistro)
                        .ThenBy(d => d.Id)
                        .ToListAsync();

                    var ganadorVotacion = votos
                        .GroupBy(v => v.Resultado)
                        .Select(grupo => new
                        {
                            Resultado = grupo.Key,
                            Cantidad = grupo.Count(),
                            VotosCoincidentes = grupo.ToList()
                        })
                        .OrderByDescending(g => g.Cantidad)
                        .FirstOrDefault();

                    var umbralMayoritario = cantidadJuecesActivos switch
                    {
                        2 => 2,
                        3 => 2,
                        >= 4 => 3,
                        _ => cantidadJuecesActivos
                    };

                    votacionFinalizada =
                        ganadorVotacion is not null &&
                        ganadorVotacion.Cantidad >= umbralMayoritario &&
                        votos.Count >= umbralMayoritario;

                    if (votacionFinalizada)
                    {
                        resultadoFinal = ganadorVotacion!.Resultado;
                        var votoRepresentativo = ganadorVotacion.VotosCoincidentes[^1];
                        motivoFinal = votoRepresentativo.MotivoFin;
                        duracionFinal = votoRepresentativo.DuracionSegundos;
                        notasFinal = votoRepresentativo.NotasJuez;
                    }
                }

                if (!votacionFinalizada)
                {
                    await _context.SaveChangesAsync();
                    if (transaccion is not null)
                    {
                        await transaccion.CommitAsync();
                    }

                    await PublicarActualizacionTvSiActivaAsync(pelea.EventoId);
                    return Ok(pelea);
                }

                pelea.Resultado = resultadoFinal;
                pelea.DuracionSegundos = duracionFinal;
                pelea.MotivoFin = motivoFinal;
                pelea.NotasJuez = notasFinal;
                pelea.Estado = EstadoPelea.Finalizada;
                pelea.FechaFinalizacion = ahora;
                pelea.FechaInicioReloj = null;
                pelea.VersionRegistro++;

                (pelea.GalloGanadorId, pelea.GalponGanadoraId) = ReglasRuedo.ObtenerGanador(pelea);

                var nombreCierreSeguro = nombreJuez.Length > 120 ? nombreJuez[..120] : nombreJuez;

                // Cerrar cualquier ventana de apuestas pendiente y anular pactos sin custodia de esta pelea.
                var ventanasPendientes = await _context.VentanasApuestasPelea
                    .Where(v => v.PeleaId == pelea.Id
                        && (v.Estado == EstadoVentanaApuestas.Abierta
                            || v.Estado == EstadoVentanaApuestas.CuentaRegresivaCierre))
                    .ToListAsync();
                foreach (var ventana in ventanasPendientes)
                {
                    ventana.Estado = EstadoVentanaApuestas.CerradaManual;
                    ventana.FechaCierreRealUtc = ahora;
                    ventana.UsuarioCierreId = usuario.Id;
                    ventana.NombreUsuarioCierre = nombreCierreSeguro;
                    ventana.MotivoCierre = "Cerrada automáticamente al emitirse el dictamen de la pelea.";
                }

                var pactosSinCustodia = await _context.PactosApuesta
                    .Where(p => p.PeleaId == pelea.Id && p.Estado == EstadoPactoApuesta.PendienteCustodia)
                    .ToListAsync();
                foreach (var pactoPendiente in pactosSinCustodia)
                {
                    pactoPendiente.Estado = EstadoPactoApuesta.Anulado;
                    pactoPendiente.FechaAnulacion = ahora;
                    pactoPendiente.UsuarioAnulacionId = usuario.Id;
                    pactoPendiente.UsuarioAnulacion = nombreCierreSeguro;
                    pactoPendiente.MotivoAnulacion = "Custodia no recibida antes del dictamen final.";
                }

                // Auto-liquidación de apuestas y auto-conciliación de comisión hacia Tesorería
                if (pelea.Evento is not null)
                {
                    var aportesPelea = await _context.AportesApuestas
                        .Where(a => a.PeleaId == pelea.Id)
                        .OrderBy(a => a.FechaRegistro)
                        .ThenBy(a => a.Id)
                        .ToListAsync();

                    var tieneAportesNoCancelados = aportesPelea.Any(a => a.Estado != EstadoAporteApuesta.Cancelado);
                    if (tieneAportesNoCancelados)
                    {
                        var emparejamientosPelea = await _context.EmparejamientosApuestas
                            .Where(e => e.PeleaId == pelea.Id)
                            .ToListAsync();

                        if (!MotorCalculoApuestas.EstaPeleaYaLiquidada(aportesPelea, emparejamientosPelea))
                        {
                            var resultadoLiq = MotorCalculoApuestas.LiquidarPelea(
                                pelea,
                                pelea.Evento,
                                aportesPelea,
                                emparejamientosPelea,
                                nombreJuez,
                                ahora);

                            var pactosVigentes = await _context.PactosApuesta
                                .Where(p => p.PeleaId == pelea.Id && p.Estado == EstadoPactoApuesta.Vigente)
                                .ToListAsync();
                            foreach (var pacto in pactosVigentes)
                            {
                                pacto.Estado = EstadoPactoApuesta.Liquidado;
                            }

                            if (resultadoLiq.ComisionRetenidaSoles > 0m)
                            {
                                var conceptoComision = $"Comisión de apuestas oficiales - Pelea #{pelea.NumeroPelea}";
                                var yaConciliado = await _context.MovimientosTesoreria
                                    .AnyAsync(m => m.EventoId == pelea.EventoId
                                        && m.Categoria == CatalogosTesoreria.CategoriaComisionApuestas
                                        && (m.PeleaId == pelea.Id || m.Concepto == conceptoComision)
                                        && !m.Anulado);

                                if (!yaConciliado)
                                {
                                    var responsableTexto = $"{nombreJuez} ({usuario.Rol})";
                                    if (responsableTexto.Length > 100)
                                    {
                                        responsableTexto = responsableTexto[..100];
                                    }

                                    var aperturasEv = await _context.AperturasCajaTesoreria
                                        .AsNoTracking()
                                        .Where(a => a.EventoId == pelea.EventoId)
                                        .ToListAsync();
                                    var cortesEv = await _context.CortesCajaTesoreria
                                        .AsNoTracking()
                                        .Where(c => c.EventoId == pelea.EventoId)
                                        .ToListAsync();
                                    var aperturaActivaId = MotorCalculoTesoreria.CalcularEstadoCaja(aperturasEv, cortesEv).AperturaActiva?.Id;

                                    var movimientoComision = new MovimientoTesoreria
                                    {
                                        EventoId = pelea.EventoId,
                                        PeleaId = pelea.Id,
                                        AperturaCajaId = aperturaActivaId,
                                        Tipo = TipoMovimientoTesoreria.Ingreso,
                                        Naturaleza = NaturalezaMovimientoTesoreria.RegistroOriginal,
                                        Categoria = CatalogosTesoreria.CategoriaComisionApuestas,
                                        Concepto = conceptoComision,
                                        MontoSoles = decimal.Round(resultadoLiq.ComisionRetenidaSoles, 2),
                                        MetodoPago = "Efectivo",
                                        UsuarioResponsableId = usuario.Id,
                                        NombreUsuarioResponsable = responsableTexto,
                                        RolResponsable = usuario.Rol.ToString(),
                                        FechaRegistro = ahora
                                    };
                                    _context.MovimientosTesoreria.Add(movimientoComision);
                                    await _context.SaveChangesAsync();

                                    var rolBitacora = JerarquiaRoles.ObtenerEtiquetaRol(usuario.Rol);
                                    if (rolBitacora.Length > 40) rolBitacora = rolBitacora[..40];
                                    var usuarioCorto = usuario.NombreUsuario.Length > 50 ? usuario.NombreUsuario[..50] : usuario.NombreUsuario;
                                    var nombreCompletoCorto = nombreJuez.Length > 120 ? nombreJuez[..120] : nombreJuez;

                                    _context.BitacoraTesoreria.Add(new BitacoraTesoreria
                                    {
                                        EventoId = pelea.EventoId,
                                        AperturaCajaId = aperturaActivaId,
                                        TipoAccion = AccionesBitacoraTesoreria.Ingreso,
                                        EntidadAfectada = "MovimientoTesoreria",
                                        EntidadId = movimientoComision.Id,
                                        MontoSoles = movimientoComision.MontoSoles,
                                        MetodoPago = "Efectivo",
                                        Detalle = $"Conciliación automática de comisión Pelea #{pelea.NumeroPelea}: S/ {movimientoComision.MontoSoles:N2}.",
                                        UsuarioResponsableId = usuario.Id,
                                        NombreUsuarioResponsable = usuarioCorto,
                                        NombreCompletoResponsable = nombreCompletoCorto,
                                        RolResponsable = rolBitacora,
                                        FechaRegistro = ahora
                                    });
                                }
                            }
                        }
                    }
                }

                await _context.SaveChangesAsync();
                if (transaccion is not null)
                {
                    await transaccion.CommitAsync();
                }
            }
            catch (DbUpdateConcurrencyException)
            {
                if (transaccion is not null) await transaccion.RollbackAsync();
                return Conflict("Otro usuario registró un cambio primero. Actualice la pelea antes de continuar.");
            }
            catch (DbUpdateException)
            {
                if (transaccion is not null) await transaccion.RollbackAsync();
                return Conflict("Este juez ya registró su dictamen o se produjo un conflicto concurrente.");
            }
            catch
            {
                if (transaccion is not null) await transaccion.RollbackAsync();
                throw;
            }

            pelea.NombreJuezDictamen = nombreJuez;
            pelea.FechaDictamen = dictamen.FechaRegistro;

            _transmisionesApuestas.Publicar(pelea.EventoId, "DictamenRegistrado", pelea.Id);
            _transmisionesApuestas.Publicar(pelea.EventoId, "PeleaLiquidada", pelea.Id);
            _transmisionesTorneo.Publicar(pelea.EventoId, "DictamenRegistrado", pelea.Id);
            _transmisionesTorneo.Publicar(pelea.EventoId, "TesoreriaActualizada", pelea.Id);
            await PublicarActualizacionTvSiActivaAsync(pelea.EventoId);
            return Ok(pelea);
        }

        private async Task<PeleaCombate?> ObtenerPeleaCompletaAsync(int id)
        {
            return await _context.PeleasCombate
                .Include(p => p.Evento)
                .Include(p => p.GalloRojo)!.ThenInclude(g => g!.Galpon)
                .Include(p => p.GalloAzul)!.ThenInclude(g => g!.Galpon)
                .FirstOrDefaultAsync(p => p.Id == id);
        }

        private async Task EnriquecerAuditoriaDictamenAsync(IList<PeleaCombate> peleas)
        {
            var idsCerradas = peleas
                .Where(p => p.Estado == EstadoPelea.Finalizada || p.Estado == EstadoPelea.Descalificada)
                .Select(p => p.Id)
                .Distinct()
                .ToList();
            if (idsCerradas.Count == 0)
            {
                return;
            }

            var dictamenes = await _context.DictamenesPelea
                .AsNoTracking()
                .Include(d => d.JuezUsuario)
                .Where(d => idsCerradas.Contains(d.PeleaId))
                .OrderByDescending(d => d.FechaRegistro)
                .ToListAsync();

            var ultimoPorPelea = dictamenes
                .GroupBy(d => d.PeleaId)
                .ToDictionary(grupo => grupo.Key, grupo => grupo.First());

            foreach (var pelea in peleas)
            {
                if (!ultimoPorPelea.TryGetValue(pelea.Id, out var dictamen))
                {
                    continue;
                }

                pelea.NombreJuezDictamen = !string.IsNullOrWhiteSpace(dictamen.JuezUsuario?.NombreCompleto)
                    ? dictamen.JuezUsuario.NombreCompleto
                    : dictamen.JuezUsuario?.NombreUsuario;
                pelea.FechaDictamen = dictamen.FechaRegistro;
            }
        }

        private async Task EnriquecerVentanasApuestasAsync(IList<PeleaCombate> peleas)
        {
            var idsPeleas = peleas.Select(p => p.Id).Distinct().ToList();
            if (idsPeleas.Count == 0)
            {
                return;
            }

            var ventanas = await _context.VentanasApuestasPelea
                .AsNoTracking()
                .Where(v => idsPeleas.Contains(v.PeleaId))
                .OrderByDescending(v => v.Id)
                .ToListAsync();

            var ultimaPorPelea = ventanas
                .GroupBy(v => v.PeleaId)
                .ToDictionary(grupo => grupo.Key, grupo => grupo.First());

            var ahora = DateTimeOffset.UtcNow;
            foreach (var pelea in peleas)
            {
                if (ultimaPorPelea.TryGetValue(pelea.Id, out var ventana))
                {
                    var eval = ReglasElegibilidadGallo.EvaluarVentana(ventana, ahora);
                    pelea.VentanaApuestas = new VentanaApuestasEstadoDto
                    {
                        Id = ventana.Id,
                        EventoId = pelea.EventoId,
                        PeleaId = pelea.Id,
                        NumeroPelea = pelea.NumeroPelea,
                        NombreGalponRoja = pelea.GalloRojo?.Galpon?.NombreGalpon,
                        NombreGalponAzul = pelea.GalloAzul?.Galpon?.NombreGalpon,
                        Estado = eval.EstadoEfectivo,
                        DuracionSegundos = ventana.DuracionSegundos,
                        FechaInicioUtc = ventana.FechaInicioUtc,
                        FechaFinProgramadaUtc = ventana.FechaFinProgramadaUtc,
                        FechaCierreRealUtc = ventana.FechaCierreRealUtc,
                        SegundosRestantes = eval.SegundosRestantes,
                        EstaAbiertaVigente = eval.EstaAbiertaVigente,
                        EnCuentaRegresiva = eval.EnCuentaRegresiva,
                        SinLimiteTiempo = eval.SinLimiteTiempo,
                        PagosBloqueados = eval.EnCuentaRegresiva && eval.EstaAbiertaVigente,
                        NombreUsuarioApertura = ventana.NombreUsuarioApertura,
                        NombreUsuarioCuentaRegresiva = ventana.NombreUsuarioCuentaRegresiva,
                        NombreUsuarioCierre = ventana.NombreUsuarioCierre,
                        MotivoCierre = ventana.MotivoCierre
                    };
                }
                else if (pelea.Estado == EstadoPelea.Programada)
                {
                    pelea.VentanaApuestas = new VentanaApuestasEstadoDto
                    {
                        Id = null,
                        EventoId = pelea.EventoId,
                        PeleaId = pelea.Id,
                        NumeroPelea = pelea.NumeroPelea,
                        NombreGalponRoja = pelea.GalloRojo?.Galpon?.NombreGalpon,
                        NombreGalponAzul = pelea.GalloAzul?.Galpon?.NombreGalpon,
                        Estado = EstadoVentanaApuestas.Abierta,
                        DuracionSegundos = 0,
                        FechaInicioUtc = null,
                        FechaFinProgramadaUtc = null,
                        SegundosRestantes = 0,
                        EstaAbiertaVigente = true,
                        EnCuentaRegresiva = false,
                        SinLimiteTiempo = true,
                        PagosBloqueados = false
                    };
                }
            }
        }

        private static void AplicarFotosUrlLigera(PeleaCombate pelea)
        {
            if (pelea.GalloRojo?.Galpon is not null)
            {
                pelea.GalloRojo.Galpon.FotoUrl = UtilidadesFotos.ResolverUrlFotoLigera(
                    pelea.GalloRojo.Galpon.Id,
                    pelea.GalloRojo.Galpon.FotoUrl);
            }
            if (pelea.GalloAzul?.Galpon is not null)
            {
                pelea.GalloAzul.Galpon.FotoUrl = UtilidadesFotos.ResolverUrlFotoLigera(
                    pelea.GalloAzul.Galpon.Id,
                    pelea.GalloAzul.Galpon.FotoUrl);
            }
        }

        private async Task PublicarActualizacionTvSiActivaAsync(int eventoId)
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
            catch (Exception excepcion)
            {
                _registro.LogWarning(
                    excepcion,
                    "No se pudo publicar la actualización inmediata de TV para el evento {EventoId}.",
                    eventoId);
            }
        }

        private UsuarioSistema? ObtenerUsuarioAutenticado()
        {
            return HttpContext.Items.TryGetValue(
                AutorizacionApiFiltro.ClaveUsuarioAutenticado,
                out var valor)
                ? valor as UsuarioSistema
                : null;
        }

        private static bool PuedeVerDatosContacto(UsuarioSistema usuario)
        {
            return JerarquiaRoles.EsRolDirectivo(usuario.Rol)
                || usuario.Rol == RolUsuario.MesaInscripcionBalanza;
        }

        private static bool PuedeVerNotasJuez(UsuarioSistema usuario)
        {
            return JerarquiaRoles.EsRolDirectivo(usuario.Rol)
                || usuario.Rol == RolUsuario.JuezPelea;
        }

        private static void AplicarRedaccionSegunRol(
            PeleaCombate pelea,
            bool puedeVerPii,
            bool puedeVerNotasJuez)
        {
            if (!puedeVerNotasJuez)
            {
                pelea.NotasJuez = null;
            }

            if (!puedeVerPii)
            {
                if (pelea.GalloRojo?.Galpon is not null)
                {
                    pelea.GalloRojo.Galpon.DocumentoIdentidad = null;
                    pelea.GalloRojo.Galpon.Telefono = null;
                }
                if (pelea.GalloAzul?.Galpon is not null)
                {
                    pelea.GalloAzul.Galpon.DocumentoIdentidad = null;
                    pelea.GalloAzul.Galpon.Telefono = null;
                }
            }
        }
    }
}
