using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using SilogisApi.Data;
using SilogisApi.Models;

namespace SilogisApi.Services
{
    public class CotejoServicio : ICotejoServicio
    {
        private readonly ApplicationDbContext _context;

        public CotejoServicio(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<ResultadoCotejoDto> GenerarCotejoAutomaticoAsync(int eventoId)
        {
            await using var transaccion = await _context.Database.BeginTransactionAsync();
            try
            {
                var evento = await ObtenerEventoParaActualizacionAsync(eventoId);

                if (evento is null)
                {
                    throw new KeyNotFoundException("El evento especificado no existe.");
                }

                if (evento.Estado == EstadoEvento.Finalizado)
                {
                    throw new InvalidOperationException("No se puede generar el cotejo en un evento finalizado.");
                }

                var (candidatos, ultimoNumeroPelea) = await ObtenerCandidatosCotejoAsync(eventoId);
                if (candidatos.Count < 2)
                {
                    throw new InvalidOperationException(
                        "Se requieren al menos 2 ejemplares aprobados y sin pelea para ejecutar el cotejo.");
                }

                var tolerancia = evento.ToleranciaPesoGramos;
                var emparejamiento = MotorCotejoYRanking.CalcularEmparejamientoOptimo(candidatos, tolerancia);

                var peleasGeneradas = new List<PeleaCombate>();
                var numeroActual = ultimoNumeroPelea;
                foreach (var cruce in emparejamiento.Cruces)
                {
                    numeroActual++;
                    peleasGeneradas.Add(new PeleaCombate
                    {
                        EventoId = eventoId,
                        NumeroPelea = numeroActual,
                        GalloRojoId = cruce.GalloRojo.Id,
                        GalloAzulId = cruce.GalloAzul.Id,
                        DiferenciaPesoGramos = cruce.DiferenciaPesoGramos,
                        EsPactoManual = false,
                        TipoPelea = TipoPelea.TorneoOficial,
                        Estado = EstadoPelea.Programada,
                        Resultado = ResultadoPelea.Pendiente,
                        DuracionSegundos = 0,
                        MotivoFin = MotivoFinalizacionPelea.Pendiente
                    });
                }

                if (peleasGeneradas.Count > 0)
                {
                    var pasabaAEnProgreso = evento.Estado != EstadoEvento.EnProgreso;
                    _context.PeleasCombate.AddRange(peleasGeneradas);
                    evento.Estado = EstadoEvento.EnProgreso;
                    await _context.SaveChangesAsync();

                    if (pasabaAEnProgreso && evento.AbrirVentanaApuestasAlIniciar)
                    {
                        var ahora = DateTimeOffset.UtcNow;
                        var yaHayVentana = await _context.VentanasApuestasPelea
                            .AnyAsync(v => v.EventoId == eventoId);
                        if (!yaHayVentana)
                        {
                            var primeraPelea = peleasGeneradas.OrderBy(p => p.NumeroPelea).First();

                            _context.VentanasApuestasPelea.Add(new VentanaApuestasPelea
                            {
                                EventoId = eventoId,
                                PeleaId = primeraPelea.Id,
                                Estado = EstadoVentanaApuestas.Abierta,
                                DuracionSegundos = 0,
                                FechaInicioUtc = ahora,
                                FechaFinProgramadaUtc = null,
                                NombreUsuarioApertura = "Inicio automático de evento"
                            });
                            await _context.SaveChangesAsync();
                        }
                    }
                }

                await transaccion.CommitAsync();

                foreach (var gallo in candidatos)
                {
                    if (gallo.Galpon is not null)
                    {
                        gallo.Galpon.FotoUrl = null;
                    }
                }

                var gallosPorId = candidatos.ToDictionary(g => g.Id);
                foreach (var pelea in peleasGeneradas)
                {
                    if (gallosPorId.TryGetValue(pelea.GalloRojoId, out var rojo))
                    {
                        pelea.GalloRojo = rojo;
                    }
                    if (gallosPorId.TryGetValue(pelea.GalloAzulId, out var azul))
                    {
                        pelea.GalloAzul = azul;
                    }
                }

                var motivos = MotorCotejoYRanking.DiagnosticarMotivosSinPareja(
                    candidatos,
                    emparejamiento.SinPareja,
                    tolerancia);

                return new ResultadoCotejoDto
                {
                    PeleasGeneradas = peleasGeneradas,
                    GallosSinPareja = emparejamiento.SinPareja,
                    TotalGallosEmparejados = peleasGeneradas.Count * 2,
                    TotalPeleas = peleasGeneradas.Count,
                    ToleranciaAplicadaGramos = tolerancia,
                    MotivosSinPareja = motivos
                };
            }
            catch
            {
                await transaccion.RollbackAsync();
                throw;
            }
        }

        public async Task<PeleaCombate> RegistrarPactoManualAsync(PeticionPactoManualDto peticion)
        {
            if (peticion.GalloRojoId == peticion.GalloAzulId)
            {
                throw new InvalidOperationException("Debe seleccionar dos ejemplares distintos.");
            }

            await using var transaccion = await _context.Database.BeginTransactionAsync();
            try
            {
                var evento = await ObtenerEventoParaActualizacionAsync(peticion.EventoId);

                if (evento is null)
                {
                    throw new KeyNotFoundException("El evento especificado no existe.");
                }

                if (evento.Estado == EstadoEvento.Finalizado)
                {
                    throw new InvalidOperationException("No se pueden registrar peleas en un evento finalizado.");
                }

                var galloRojo = await _context.GallosCombate
                    .AsNoTracking()
                    .Include(g => g.Galpon)
                    .FirstOrDefaultAsync(g => g.Id == peticion.GalloRojoId);
                var galloAzul = await _context.GallosCombate
                    .AsNoTracking()
                    .Include(g => g.Galpon)
                    .FirstOrDefaultAsync(g => g.Id == peticion.GalloAzulId);

                if (galloRojo is null || galloAzul is null)
                {
                    throw new InvalidOperationException("Uno o ambos gallos indicados no existen.");
                }

                if (galloRojo.EventoId != peticion.EventoId || galloAzul.EventoId != peticion.EventoId)
                {
                    throw new InvalidOperationException("Ambos gallos deben pertenecer al evento indicado.");
                }

                if (galloRojo.EstadoSanitario != EstadoSanitarioGallo.Aprobado ||
                    galloAzul.EstadoSanitario != EstadoSanitarioGallo.Aprobado)
                {
                    throw new InvalidOperationException("Solo se pueden pactar gallos con estado sanitario aprobado.");
                }

                if (galloRojo.Galpon?.Suspendida == true || galloAzul.Galpon?.Suspendida == true)
                {
                    throw new InvalidOperationException("No se pueden pactar gallos pertenecientes a una galpon suspendida.");
                }

                if (MotorCotejoYRanking.EsMismoDuenioOGalpon(galloRojo, galloAzul))
                {
                    throw new InvalidOperationException(
                        "Restricción de compadres: no se permite emparejar gallos de la misma galpon o propietario.");
                }

                var peleasEvento = await _context.PeleasCombate
                    .AsNoTracking()
                    .Where(p => p.EventoId == peticion.EventoId)
                    .ToListAsync();

                var evalRojo = ReglasElegibilidadGallo.EvaluarGallo(galloRojo, peleasEvento);
                if (!evalRojo.PuedeCrearNuevaPelea)
                {
                    throw new InvalidOperationException($"Gallo Rojo ({galloRojo.NumeroAnillo}): {evalRojo.Motivo}");
                }

                var evalAzul = ReglasElegibilidadGallo.EvaluarGallo(galloAzul, peleasEvento);
                if (!evalAzul.PuedeCrearNuevaPelea)
                {
                    throw new InvalidOperationException($"Gallo Azul ({galloAzul.NumeroAnillo}): {evalAzul.Motivo}");
                }

                var ultimoNumero = await _context.PeleasCombate
                    .Where(p => p.EventoId == peticion.EventoId)
                    .Select(p => (int?)p.NumeroPelea)
                    .MaxAsync() ?? 0;

                var diferencia = Math.Abs(galloRojo.PesoGramos - galloAzul.PesoGramos);
                var observacionLimpia = string.IsNullOrWhiteSpace(peticion.ObservacionPacto)
                    ? "Pacto manual convenido por acuerdo formal de ambas galpones dentro del torneo."
                    : peticion.ObservacionPacto.Trim();

                var peleaPactada = new PeleaCombate
                {
                    EventoId = peticion.EventoId,
                    NumeroPelea = ultimoNumero + 1,
                    GalloRojoId = galloRojo.Id,
                    GalloAzulId = galloAzul.Id,
                    DiferenciaPesoGramos = diferencia,
                    EsPactoManual = true,
                    TipoPelea = TipoPelea.TorneoOficial,
                    Estado = EstadoPelea.Programada,
                    Resultado = ResultadoPelea.Pendiente,
                    DuracionSegundos = 0,
                    MotivoFin = MotivoFinalizacionPelea.Pendiente,
                    NotasJuez = observacionLimpia
                };

                _context.PeleasCombate.Add(peleaPactada);
                await _context.SaveChangesAsync();
                await transaccion.CommitAsync();

                LimpiarFotosParaRespuestaLigera(galloRojo, galloAzul);
                peleaPactada.GalloRojo = galloRojo;
                peleaPactada.GalloAzul = galloAzul;
                return peleaPactada;
            }
            catch
            {
                await transaccion.RollbackAsync();
                throw;
            }
        }

        public async Task<PeleaCombate> RegistrarPactoLibreAsync(PeticionPactoLibreDto peticion)
        {
            if (peticion.GalloRojoId == peticion.GalloAzulId)
            {
                throw new InvalidOperationException("Debe seleccionar dos ejemplares distintos.");
            }

            if (peticion.MontoApuestaPactadaSoles.HasValue &&
                (peticion.MontoApuestaPactadaSoles.Value < 0m || peticion.MontoApuestaPactadaSoles.Value > 10_000_000m))
            {
                throw new InvalidOperationException("El monto de apuesta pactada debe estar entre S/ 0.00 y S/ 10,000,000.00.");
            }

            await using var transaccion = await _context.Database.BeginTransactionAsync();
            try
            {
                var evento = await ObtenerEventoParaActualizacionAsync(peticion.EventoId);

                if (evento is null)
                {
                    throw new KeyNotFoundException("El evento especificado no existe.");
                }

                if (evento.Estado == EstadoEvento.Finalizado)
                {
                    throw new InvalidOperationException("No se pueden registrar peleas en un evento finalizado.");
                }

                var galloRojo = await _context.GallosCombate
                    .AsNoTracking()
                    .Include(g => g.Galpon)
                    .FirstOrDefaultAsync(g => g.Id == peticion.GalloRojoId);
                var galloAzul = await _context.GallosCombate
                    .AsNoTracking()
                    .Include(g => g.Galpon)
                    .FirstOrDefaultAsync(g => g.Id == peticion.GalloAzulId);

                if (galloRojo is null || galloAzul is null)
                {
                    throw new InvalidOperationException("Uno o ambos gallos indicados no existen.");
                }

                if (galloRojo.EventoId != peticion.EventoId || galloAzul.EventoId != peticion.EventoId)
                {
                    throw new InvalidOperationException("Ambos gallos deben pertenecer al evento indicado.");
                }

                if (galloRojo.EstadoSanitario != EstadoSanitarioGallo.Aprobado ||
                    galloAzul.EstadoSanitario != EstadoSanitarioGallo.Aprobado)
                {
                    throw new InvalidOperationException("Solo se pueden pactar gallos con estado sanitario aprobado.");
                }

                if (galloRojo.Galpon?.Suspendida == true || galloAzul.Galpon?.Suspendida == true)
                {
                    throw new InvalidOperationException("No se pueden pactar gallos pertenecientes a una galpon suspendida.");
                }

                if (MotorCotejoYRanking.EsMismoDuenioOGalpon(galloRojo, galloAzul))
                {
                    throw new InvalidOperationException(
                        "Restricción de compadres: no se permite pactar desafíos entre gallos de la misma galpon o propietario.");
                }

                var peleasEvento = await _context.PeleasCombate
                    .AsNoTracking()
                    .Where(p => p.EventoId == peticion.EventoId)
                    .ToListAsync();

                var evalRojo = ReglasElegibilidadGallo.EvaluarGallo(galloRojo, peleasEvento);
                if (!evalRojo.PuedeCrearNuevaPelea)
                {
                    throw new InvalidOperationException($"Gallo Rojo ({galloRojo.NumeroAnillo}): {evalRojo.Motivo}");
                }

                var evalAzul = ReglasElegibilidadGallo.EvaluarGallo(galloAzul, peleasEvento);
                if (!evalAzul.PuedeCrearNuevaPelea)
                {
                    throw new InvalidOperationException($"Gallo Azul ({galloAzul.NumeroAnillo}): {evalAzul.Motivo}");
                }

                var ultimoNumero = await _context.PeleasCombate
                    .Where(p => p.EventoId == peticion.EventoId)
                    .Select(p => (int?)p.NumeroPelea)
                    .MaxAsync() ?? 0;

                var diferencia = Math.Abs(galloRojo.PesoGramos - galloAzul.PesoGramos);
                var motivoLimpio = string.IsNullOrWhiteSpace(peticion.MotivoPactoLibre)
                    ? "Desafío libre acordado entre dueños"
                    : peticion.MotivoPactoLibre.Trim();
                var montoNormalizado = peticion.MontoApuestaPactadaSoles.HasValue && peticion.MontoApuestaPactadaSoles.Value > 0m
                    ? decimal.Round(peticion.MontoApuestaPactadaSoles.Value, 2)
                    : (decimal?)null;
                var textoApuesta = montoNormalizado.HasValue
                    ? $" Apuesta convenida: S/ {montoNormalizado.Value:F2}."
                    : string.Empty;

                var notasLibre = $"Desafío libre pactado fuera del campeonato oficial.{textoApuesta} Motivo: {motivoLimpio}";
                if (notasLibre.Length > 500)
                {
                    notasLibre = notasLibre[..500];
                }

                var peleaLibre = new PeleaCombate
                {
                    EventoId = peticion.EventoId,
                    NumeroPelea = ultimoNumero + 1,
                    GalloRojoId = galloRojo.Id,
                    GalloAzulId = galloAzul.Id,
                    DiferenciaPesoGramos = diferencia,
                    EsPactoManual = true,
                    TipoPelea = TipoPelea.PactadaLibre,
                    MotivoPactoLibre = motivoLimpio,
                    MontoApuestaPactadaSoles = montoNormalizado,
                    Estado = EstadoPelea.Programada,
                    Resultado = ResultadoPelea.Pendiente,
                    DuracionSegundos = 0,
                    MotivoFin = MotivoFinalizacionPelea.Pendiente,
                    NotasJuez = notasLibre
                };

                _context.PeleasCombate.Add(peleaLibre);
                await _context.SaveChangesAsync();

                // Conectar automaticamente la apuesta pactada entre duenios con el modulo de Apuestas
                // en estado PendienteCustodia hasta que el Operador de Apuestas reciba el dinero en caja.
                if (montoNormalizado.HasValue && montoNormalizado.Value > 0m)
                {
                    var notasPacto = $"Desafío entre dueños ({galloRojo.Galpon?.NombreDuenio} vs {galloAzul.Galpon?.NombreDuenio}). {motivoLimpio}";
                    if (notasPacto.Length > 500)
                    {
                        notasPacto = notasPacto[..500];
                    }

                    var pactoPendiente = new PactoApuesta
                    {
                        EventoId = peticion.EventoId,
                        PeleaId = peleaLibre.Id,
                        CodigoPacto = $"PD-{peleaLibre.Id:D5}",
                        Modalidad = ModalidadApuesta.PactoDirecto,
                        CategoriaApuesta = CategoriaApuesta.PactoDuenios,
                        GalponRojaId = galloRojo.GalponId,
                        GalponAzulId = galloAzul.GalponId,
                        GalloRojoId = galloRojo.Id,
                        GalloAzulId = galloAzul.Id,
                        EsGabela = false,
                        MontoTotalRojoSoles = montoNormalizado.Value,
                        MontoTotalAzulSoles = montoNormalizado.Value,
                        Estado = EstadoPactoApuesta.PendienteCustodia,
                        NombreUsuarioOperador = "Mesa de Emparejamientos",
                        FechaRegistro = DateTimeOffset.UtcNow,
                        Notas = notasPacto
                    };
                    _context.PactosApuesta.Add(pactoPendiente);
                    await _context.SaveChangesAsync();
                    pactoPendiente.CodigoPacto = $"PD-{pactoPendiente.Id:D6}";
                    await _context.SaveChangesAsync();
                }

                await transaccion.CommitAsync();

                LimpiarFotosParaRespuestaLigera(galloRojo, galloAzul);
                peleaLibre.GalloRojo = galloRojo;
                peleaLibre.GalloAzul = galloAzul;
                return peleaLibre;
            }
            catch
            {
                await transaccion.RollbackAsync();
                throw;
            }
        }

        public async Task<PeleaCombate> IntercambiarEsquinasAsync(int peleaId)
        {
            await using var transaccion = await _context.Database.BeginTransactionAsync();
            try
            {
                var pelea = await ObtenerPeleaParaActualizacionAsync(peleaId);

                if (pelea is null)
                {
                    throw new KeyNotFoundException("La pelea especificada no existe.");
                }

                var evento = await _context.EventosGallera
                    .AsNoTracking()
                    .FirstOrDefaultAsync(e => e.Id == pelea.EventoId);

                if (evento?.Estado == EstadoEvento.Finalizado)
                {
                    throw new InvalidOperationException("No se pueden modificar peleas de un evento finalizado.");
                }

                if (pelea.Estado != EstadoPelea.Programada)
                {
                    throw new InvalidOperationException("Solo se pueden intercambiar esquinas de peleas en estado Programada.");
                }

                var tieneApuestasVigentes = await _context.AportesApuestas
                    .AnyAsync(a => a.PeleaId == peleaId && a.Estado != EstadoAporteApuesta.Cancelado);

                var tienePactosVigentes = await _context.PactosApuesta
                    .AnyAsync(p => p.PeleaId == peleaId
                        && (p.Estado == EstadoPactoApuesta.PendienteCustodia || p.Estado == EstadoPactoApuesta.Vigente));

                if (tieneApuestasVigentes || tienePactosVigentes)
                {
                    throw new InvalidOperationException(
                        "No se pueden intercambiar esquinas porque la pelea ya registra apuestas o pactos activos.");
                }

                (pelea.GalloRojoId, pelea.GalloAzulId) = (pelea.GalloAzulId, pelea.GalloRojoId);
                pelea.VersionRegistro++;
                await _context.SaveChangesAsync();
                await transaccion.CommitAsync();

                var completa = await _context.PeleasCombate
                    .AsNoTracking()
                    .Include(p => p.GalloRojo)!.ThenInclude(g => g!.Galpon)
                    .Include(p => p.GalloAzul)!.ThenInclude(g => g!.Galpon)
                    .FirstAsync(p => p.Id == peleaId);

                LimpiarFotosParaRespuestaLigera(completa.GalloRojo, completa.GalloAzul);
                return completa;
            }
            catch
            {
                await transaccion.RollbackAsync();
                throw;
            }
        }

        public async Task<List<PeleaCombate>> ReordenarPeleasProgramadasAsync(int eventoId, List<int> ordenPeleaIds)
        {
            if (ordenPeleaIds is null || ordenPeleaIds.Count == 0)
            {
                throw new InvalidOperationException("Debe enviar el nuevo orden de peleas programadas.");
            }

            await using var transaccion = await _context.Database.BeginTransactionAsync();
            try
            {
                var evento = await ObtenerEventoParaActualizacionAsync(eventoId);

                if (evento is null)
                {
                    throw new KeyNotFoundException("El evento especificado no existe.");
                }

                if (evento.Estado == EstadoEvento.Finalizado)
                {
                    throw new InvalidOperationException("No se puede reordenar el programa de combates de un evento finalizado.");
                }

                var todasPeleas = await _context.PeleasCombate
                    .Where(p => p.EventoId == eventoId)
                    .OrderBy(p => p.NumeroPelea)
                    .ToListAsync();

                var programadas = todasPeleas.Where(p => p.Estado == EstadoPelea.Programada).ToList();
                var fijas = todasPeleas.Where(p => p.Estado != EstadoPelea.Programada).ToList();

                var setProgramadas = programadas.Select(p => p.Id).ToHashSet();
                var setSolicitado = ordenPeleaIds.ToHashSet();

                if (ordenPeleaIds.Count != programadas.Count ||
                    setSolicitado.Count != programadas.Count ||
                    !setProgramadas.SetEquals(setSolicitado))
                {
                    throw new InvalidOperationException(
                        "La lista de reordenamiento no coincide con las peleas programadas vigentes del evento.");
                }

                var ocupadosPorFijas = fijas.Select(p => p.NumeroPelea).ToHashSet();
                var cuposDisponibles = new List<int>(programadas.Count);
                var candidatoNumero = 1;
                while (cuposDisponibles.Count < programadas.Count)
                {
                    if (!ocupadosPorFijas.Contains(candidatoNumero))
                    {
                        cuposDisponibles.Add(candidatoNumero);
                    }
                    candidatoNumero++;
                }

                // Paso 1: desplazar temporalmente para evitar colisiones con índices únicos en (EventoId, NumeroPelea).
                var porId = programadas.ToDictionary(p => p.Id);
                for (var i = 0; i < ordenPeleaIds.Count; i++)
                {
                    var pelea = porId[ordenPeleaIds[i]];
                    pelea.NumeroPelea = -(i + 10000);
                }
                await _context.SaveChangesAsync();

                // Paso 2: asignar numeración definitiva.
                for (var i = 0; i < ordenPeleaIds.Count; i++)
                {
                    var pelea = porId[ordenPeleaIds[i]];
                    pelea.NumeroPelea = cuposDisponibles[i];
                    pelea.VersionRegistro++;
                }
                await _context.SaveChangesAsync();
                await transaccion.CommitAsync();

                var actualizadas = await _context.PeleasCombate
                    .AsNoTracking()
                    .Include(p => p.GalloRojo)!.ThenInclude(g => g!.Galpon)
                    .Include(p => p.GalloAzul)!.ThenInclude(g => g!.Galpon)
                    .Where(p => p.EventoId == eventoId)
                    .OrderBy(p => p.NumeroPelea)
                    .ToListAsync();

                foreach (var pelea in actualizadas)
                {
                    LimpiarFotosParaRespuestaLigera(pelea.GalloRojo, pelea.GalloAzul);
                }
                return actualizadas;
            }
            catch
            {
                await transaccion.RollbackAsync();
                throw;
            }
        }

        public async Task<int> AnularPeleaProgramadaAsync(int peleaId)
        {
            var eventoIdRef = await _context.PeleasCombate
                .AsNoTracking()
                .Where(p => p.Id == peleaId)
                .Select(p => (int?)p.EventoId)
                .FirstOrDefaultAsync();

            if (!eventoIdRef.HasValue)
            {
                throw new KeyNotFoundException("La pelea especificada no existe.");
            }

            await using var transaccion = await _context.Database.BeginTransactionAsync();
            try
            {
                // Orden consistente de bloqueos (EventosGallera -> PeleasCombate) para evitar deadlocks con Reordenar.
                var evento = await ObtenerEventoParaActualizacionAsync(eventoIdRef.Value);
                var pelea = await ObtenerPeleaParaActualizacionAsync(peleaId);

                if (pelea is null)
                {
                    throw new KeyNotFoundException("La pelea especificada no existe.");
                }

                if (evento?.Estado == EstadoEvento.Finalizado)
                {
                    throw new InvalidOperationException("No se pueden anular peleas de un evento finalizado.");
                }

                if (pelea.Estado != EstadoPelea.Programada)
                {
                    throw new InvalidOperationException("Solo se pueden anular peleas que aún están en estado Programada.");
                }

                var tieneApuestasVigentes = await _context.AportesApuestas
                    .AnyAsync(a => a.PeleaId == peleaId && a.Estado != EstadoAporteApuesta.Cancelado);

                var tienePactosVigentes = await _context.PactosApuesta
                    .AnyAsync(p => p.PeleaId == peleaId
                        && (p.Estado == EstadoPactoApuesta.PendienteCustodia || p.Estado == EstadoPactoApuesta.Vigente));

                if (tieneApuestasVigentes || tienePactosVigentes)
                {
                    throw new InvalidOperationException(
                        "No se puede anular la pelea porque ya registra apuestas o pactos vigentes.");
                }

                var eventoId = pelea.EventoId;
                _context.PeleasCombate.Remove(pelea);
                await _context.SaveChangesAsync();

                // Renumerar peleas programadas restantes para mantener secuencia limpia.
                var restantes = await _context.PeleasCombate
                    .Where(p => p.EventoId == eventoId)
                    .OrderBy(p => p.NumeroPelea)
                    .ToListAsync();

                var ocupados = restantes
                    .Where(p => p.Estado != EstadoPelea.Programada)
                    .Select(p => p.NumeroPelea)
                    .ToHashSet();

                var programadas = restantes
                    .Where(p => p.Estado == EstadoPelea.Programada)
                    .ToList();

                if (programadas.Count > 0)
                {
                    for (var i = 0; i < programadas.Count; i++)
                    {
                        programadas[i].NumeroPelea = -(i + 10000);
                    }
                    await _context.SaveChangesAsync();

                    var numero = 1;
                    foreach (var prog in programadas)
                    {
                        while (ocupados.Contains(numero))
                        {
                            numero++;
                        }
                        prog.NumeroPelea = numero++;
                        prog.VersionRegistro++;
                    }
                    await _context.SaveChangesAsync();
                }

                await transaccion.CommitAsync();
                return eventoId;
            }
            catch
            {
                await transaccion.RollbackAsync();
                throw;
            }
        }

        public async Task<List<ElementoLeaderboardDto>> ObtenerLeaderboardAsync(int eventoId)
        {
            var evento = await _context.EventosGallera
                .IgnoreQueryFilters()
                .AsNoTracking()
                .FirstOrDefaultAsync(elemento => elemento.Id == eventoId);
            if (evento is null)
            {
                return new List<ElementoLeaderboardDto>();
            }

            var galpones = await _context.Galpones
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(t => t.EventoId == eventoId)
                .Select(t => new Galpon
                {
                    Id = t.Id,
                    EventoId = t.EventoId,
                    NombreGalpon = t.NombreGalpon,
                    NombreDuenio = t.NombreDuenio,
                    Ciudad = t.Ciudad,
                    Pais = t.Pais,
                    FotoUrl = t.FotoUrl
                })
                .ToListAsync();

            var peleas = await _context.PeleasCombate
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Include(p => p.GalloRojo)
                .Include(p => p.GalloAzul)
                .Where(p => p.EventoId == eventoId &&
                            p.Estado == EstadoPelea.Finalizada &&
                            p.TipoPelea == TipoPelea.TorneoOficial)
                .ToListAsync();

            var clasificacion = MotorCotejoYRanking.CalcularLeaderboard(
                evento,
                galpones,
                peleas,
                galpon => UtilidadesFotos.ResolverUrlFotoLigera(galpon.Id, galpon.FotoUrl));

            return clasificacion.Select(c => new ElementoLeaderboardDto
            {
                Posicion = c.Posicion,
                GalponId = c.GalponId,
                NombreGalpon = c.NombreGalpon,
                NombreDuenio = c.NombreDuenio,
                Ciudad = c.Ciudad,
                Pais = c.Pais,
                FotoUrl = c.FotoUrl,
                PeleasDisputadas = c.PeleasDisputadas,
                PeleasGanadas = c.PeleasGanadas,
                PeleasEmpatadas = c.PeleasEmpatadas,
                PeleasPerdidas = c.PeleasPerdidas,
                PuntosTotales = c.PuntosTotales,
                TiempoTotalVictoriaSegundos = c.TiempoTotalVictoriaSegundos,
                TiempoTotalVictoriaFormateado = c.TiempoTotalVictoriaFormateado,
                EmpateTecnico = c.EmpateTecnico
            }).ToList();
        }

        public async Task<PremioEspecialDto?> ObtenerPeleaMasRapidaAsync(int eventoId)
        {
            var peleasCandidatas = await _context.PeleasCombate
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Include(p => p.GalloRojo)!.ThenInclude(g => g!.Galpon)
                .Include(p => p.GalloAzul)!.ThenInclude(g => g!.Galpon)
                .Where(p => p.EventoId == eventoId &&
                            p.Estado == EstadoPelea.Finalizada &&
                            p.TipoPelea == TipoPelea.TorneoOficial &&
                            p.DuracionSegundos > 0 &&
                            (p.Resultado == ResultadoPelea.VictoriaRoja || p.Resultado == ResultadoPelea.VictoriaAzul) &&
                            (p.MotivoFin == MotivoFinalizacionPelea.Nocaut || p.MotivoFin == MotivoFinalizacionPelea.Abandono))
                .OrderBy(p => p.DuracionSegundos)
                .ThenBy(p => p.NumeroPelea)
                .Take(5)
                .ToListAsync();

            var peleaMasRapida = MotorCotejoYRanking.SeleccionarPeleaMasRapida(peleasCandidatas);
            if (peleaMasRapida is null)
            {
                return null;
            }

            var galponGanadora = peleaMasRapida.Resultado == ResultadoPelea.VictoriaRoja
                ? peleaMasRapida.GalloRojo?.Galpon
                : peleaMasRapida.GalloAzul?.Galpon;

            var minutos = peleaMasRapida.DuracionSegundos / 60;
            var segundos = peleaMasRapida.DuracionSegundos % 60;

            return new PremioEspecialDto
            {
                Titulo = "Trofeo a la Pelea Más Rápida",
                Descripcion = "Reconocimiento de honor a la victoria cronometrada en el menor tiempo del campeonato oficial.",
                PeleaId = peleaMasRapida.Id,
                NumeroPelea = peleaMasRapida.NumeroPelea,
                NombreGalponGanadora = galponGanadora?.NombreGalpon ?? "Galpon Ganadora",
                NombreDuenio = galponGanadora?.NombreDuenio ?? "Propietario",
                FotoUrl = galponGanadora is null
                    ? null
                    : UtilidadesFotos.ResolverUrlFotoLigera(galponGanadora.Id, galponGanadora.FotoUrl),
                DuracionSegundos = peleaMasRapida.DuracionSegundos,
                DuracionFormateada = $"{minutos:D2}:{segundos:D2}",
                MotivoFin = peleaMasRapida.MotivoFin.ToString(),
                MotivoFinEtiqueta = MotorCotejoYRanking.FormatearMotivoFin(peleaMasRapida.MotivoFin)
            };
        }

        public async Task<ResumenLiquidacionFinancieraDto> ObtenerLiquidacionFinancieraAsync(int eventoId)
        {
            var evento = await _context.EventosGallera.FindAsync(eventoId);
            if (evento is null)
            {
                throw new InvalidOperationException("El evento especificado no existe.");
            }

            var totalGallos = await _context.GallosCombate
                .Where(g => g.EventoId == eventoId)
                .CountAsync();

            // Total de boletos y recaudacion real desde VentasTaquilla si existen registros
            var ventasTaquilla = await _context.VentasTaquilla
                .Where(v => v.EventoId == eventoId)
                .ToListAsync();

            var totalBoletosAdultoTaquilla = ventasTaquilla.Count > 0
                ? ventasTaquilla.Sum(v => v.CantidadBoletos)
                : evento.CantidadEntradasVendidas;
            var totalNinosTaquilla = ventasTaquilla.Sum(v => v.CantidadNinos);
            var totalEntradasTaquilla = totalBoletosAdultoTaquilla + totalNinosTaquilla;
            var recaudacionAdultosTaquilla = ventasTaquilla.Count > 0
                ? ventasTaquilla.Sum(v => v.CantidadBoletos * v.PrecioUnitarioSoles)
                : evento.CantidadEntradasVendidas * evento.PrecioEntradaTaquillaSoles;
            var recaudacionNinosTaquilla = ventasTaquilla
                .Sum(v => v.CantidadNinos * v.PrecioUnitarioNinoSoles);

            var recaudacionTaquilla = ventasTaquilla.Count > 0
                ? ventasTaquilla.Sum(v => v.TotalSoles)
                : (evento.CantidadEntradasVendidas * evento.PrecioEntradaTaquillaSoles);

            var pagosInscripcion = await _context.PagosInscripcion
                .AsNoTracking()
                .Where(p => p.EventoId == eventoId)
                .Select(p => p.TotalSoles)
                .ToListAsync();

            var recaudacionInscripciones = pagosInscripcion.Count > 0
                ? decimal.Round(pagosInscripcion.Sum(), 2)
                : decimal.Round(totalGallos * evento.TarifaInscripcionSoles, 2);
            var totalGeneral = recaudacionInscripciones + recaudacionTaquilla;

            var porcentajePozo = evento.PorcentajePozoPremios is > 0m and <= 100m
                ? evento.PorcentajePozoPremios
                : 50m;

            // Pozo de premios configurable por evento sobre las inscripciones
            var pozoPremios = Math.Round(recaudacionInscripciones * porcentajePozo / 100m, 2);
            var balanceNeto = totalGeneral - pozoPremios;

            var movimientosTesoreria = await _context.MovimientosTesoreria
                .AsNoTracking()
                .Where(movimiento => movimiento.EventoId == eventoId)
                .ToListAsync();

            var analisisTesoreria = MotorCalculoTesoreria.AnalizarMovimientos(movimientosTesoreria);
            var egresosTesoreria = analisisTesoreria.TotalEgresosVigentesSoles;
            var comisionesApuestas = analisisTesoreria.TotalComisionApuestasConciliadaSoles;

            return new ResumenLiquidacionFinancieraDto
            {
                TotalGallosRegistrados = totalGallos,
                TarifaInscripcionSoles = evento.TarifaInscripcionSoles,
                TotalRecaudadoInscripcionesSoles = recaudacionInscripciones,
                TotalEntradasTaquillaVendidas = totalEntradasTaquilla,
                TotalBoletosAdultoTaquilla = totalBoletosAdultoTaquilla,
                TotalNinosTaquilla = totalNinosTaquilla,
                PrecioEntradaTaquillaSoles = evento.PrecioEntradaTaquillaSoles,
                PrecioEntradaNinoSoles = evento.PrecioEntradaNinoSoles,
                TotalRecaudadoAdultosSoles = recaudacionAdultosTaquilla,
                TotalRecaudadoNinosSoles = recaudacionNinosTaquilla,
                TotalRecaudadoTaquillaSoles = recaudacionTaquilla,
                TotalGeneralRecaudadoSoles = totalGeneral,
                PorcentajePozoPremios = porcentajePozo,
                PozoPremiosSoles = pozoPremios,
                BalanceNetoOrganizacionSoles = balanceNeto,
                TotalComisionApuestasSoles = comisionesApuestas,
                TotalEgresosTesoreriaSoles = egresosTesoreria,
                ResultadoNetoTesoreriaSoles = balanceNeto + comisionesApuestas - egresosTesoreria
            };
        }

        public async Task<ActaFinalEventoDto> GenerarActaFinalAsync(int eventoId)
        {
            var evento = await _context.EventosGallera.FindAsync(eventoId);
            if (evento is null)
            {
                throw new InvalidOperationException("El evento especificado no existe.");
            }

            var leaderboard = await ObtenerLeaderboardAsync(eventoId);
            var cuadroHonor = leaderboard.Take(3).ToList();
            var peleaMasRapida = await ObtenerPeleaMasRapidaAsync(eventoId);
            var liquidacion = await ObtenerLiquidacionFinancieraAsync(eventoId);

            var todasPeleas = await _context.PeleasCombate
                .Include(p => p.GalloRojo)!.ThenInclude(g => g!.Galpon)
                .Include(p => p.GalloAzul)!.ThenInclude(g => g!.Galpon)
                .Where(p => p.EventoId == eventoId)
                .OrderBy(p => p.NumeroPelea)
                .ToListAsync();

            var historialOficial = todasPeleas
                .Where(p => p.TipoPelea == TipoPelea.TorneoOficial)
                .ToList();

            var historialPactadasLibres = todasPeleas
                .Where(p => p.TipoPelea == TipoPelea.PactadaLibre)
                .ToList();

            return new ActaFinalEventoDto
            {
                Evento = evento,
                CuadroHonor = cuadroHonor,
                PeleaMasRapida = peleaMasRapida,
                HistorialPeleas = historialOficial,
                PeleasPactadasLibres = historialPactadasLibres,
                Liquidacion = liquidacion,
                FechaEmision = DateTimeOffset.UtcNow
            };
        }

        public async Task<DatosTvEnVivoDto> ObtenerDatosTvEnVivoAsync(int eventoId)
        {
            var evento = await _context.EventosGallera
                .IgnoreQueryFilters()
                .AsNoTracking()
                .FirstOrDefaultAsync(elemento => elemento.Id == eventoId);
            if (evento is null)
            {
                throw new InvalidOperationException("El evento especificado no existe.");
            }

            var consultaPeleas = _context.PeleasCombate
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(p => p.EventoId == eventoId);

            var peleaActual = await consultaPeleas
                .Where(p => p.Estado == EstadoPelea.EnRuedo || p.Estado == EstadoPelea.Pausada)
                .OrderBy(p => p.NumeroPelea)
                .Include(p => p.GalloRojo)!.ThenInclude(g => g!.Galpon)
                .Include(p => p.GalloAzul)!.ThenInclude(g => g!.Galpon)
                .FirstOrDefaultAsync();

            peleaActual ??= await consultaPeleas
                .Where(p => p.Estado == EstadoPelea.Programada)
                .OrderBy(p => p.NumeroPelea)
                .Include(p => p.GalloRojo)!.ThenInclude(g => g!.Galpon)
                .Include(p => p.GalloAzul)!.ThenInclude(g => g!.Galpon)
                .FirstOrDefaultAsync();

            if (peleaActual?.Estado == EstadoPelea.EnRuedo && peleaActual.FechaInicioReloj.HasValue)
            {
                peleaActual.Evento ??= evento;
                peleaActual.DuracionSegundos = ReglasRuedo.ObtenerDuracionActual(
                    peleaActual,
                    ReglasRuedo.ObtenerLimiteEfectivoSegundos(peleaActual));
            }

            var consultaSiguientes = consultaPeleas
                .Where(p => p.Estado == EstadoPelea.Programada);
            if (peleaActual is not null)
            {
                consultaSiguientes = consultaSiguientes.Where(p => p.Id != peleaActual.Id);
            }

            var siguientes = await consultaSiguientes
                .OrderBy(p => p.NumeroPelea)
                .Include(p => p.GalloRojo)!.ThenInclude(g => g!.Galpon)
                .Include(p => p.GalloAzul)!.ThenInclude(g => g!.Galpon)
                .Take(2)
                .ToListAsync();

            var peleaSiguiente = siguientes.FirstOrDefault();
            var peleaEnPreparacion = siguientes.Skip(1).FirstOrDefault();

            var ultimaPeleaFinalizada = await consultaPeleas
                .Where(p => p.Estado == EstadoPelea.Finalizada || p.Estado == EstadoPelea.Descalificada)
                .OrderByDescending(p => p.FechaFinalizacion ?? DateTimeOffset.MinValue)
                .ThenByDescending(p => p.Id)
                .Include(p => p.GalloRojo)!.ThenInclude(g => g!.Galpon)
                .Include(p => p.GalloAzul)!.ThenInclude(g => g!.Galpon)
                .FirstOrDefaultAsync();

            ConvertirFotosPeleaAUrlLigera(peleaActual);
            ConvertirFotosPeleaAUrlLigera(peleaSiguiente);
            ConvertirFotosPeleaAUrlLigera(peleaEnPreparacion);
            ConvertirFotosPeleaAUrlLigera(ultimaPeleaFinalizada);

            var totales = await consultaPeleas
                .GroupBy(_ => 1)
                .Select(grupo => new
                {
                    TotalTorneo = grupo.Count(p => p.TipoPelea == TipoPelea.TorneoOficial),
                    TotalFinalizadas = grupo.Count(p =>
                        p.TipoPelea == TipoPelea.TorneoOficial &&
                        (p.Estado == EstadoPelea.Finalizada || p.Estado == EstadoPelea.Descalificada)),
                    TotalPactadas = grupo.Count(p => p.TipoPelea == TipoPelea.PactadaLibre)
                })
                .FirstOrDefaultAsync();

            var leaderboard = await ObtenerLeaderboardAsync(eventoId);
            var topLeaderboard = leaderboard.ToList();

            var candidatasRapidas = await consultaPeleas
                .Where(p =>
                    p.Estado == EstadoPelea.Finalizada &&
                    p.TipoPelea == TipoPelea.TorneoOficial &&
                    p.DuracionSegundos > 0 &&
                    (p.Resultado == ResultadoPelea.VictoriaRoja || p.Resultado == ResultadoPelea.VictoriaAzul) &&
                    (p.MotivoFin == MotivoFinalizacionPelea.Nocaut || p.MotivoFin == MotivoFinalizacionPelea.Abandono))
                .OrderBy(p => p.DuracionSegundos)
                .ThenBy(p => p.NumeroPelea)
                .Include(p => p.GalloRojo)!.ThenInclude(g => g!.Galpon)
                .Include(p => p.GalloAzul)!.ThenInclude(g => g!.Galpon)
                .Take(10)
                .ToListAsync();

            PeleaMasRapidaTvDto? peleaMasRapidaTv = null;
            if (candidatasRapidas.Count > 0)
            {
                var masRapida = candidatasRapidas[0];
                var galponGanadora = masRapida.Resultado == ResultadoPelea.VictoriaRoja
                    ? masRapida.GalloRojo?.Galpon
                    : masRapida.GalloAzul?.Galpon;
                var minRapida = masRapida.DuracionSegundos / 60;
                var segRapida = masRapida.DuracionSegundos % 60;
                var empatesAdicionales = candidatasRapidas
                    .Skip(1)
                    .Where(p => p.DuracionSegundos == masRapida.DuracionSegundos)
                    .Select(p => p.NumeroPelea)
                    .ToList();

                peleaMasRapidaTv = new PeleaMasRapidaTvDto
                {
                    NumeroPelea = masRapida.NumeroPelea,
                    NombreGalpon = galponGanadora?.NombreGalpon ?? "Galpon Ganadora",
                    NombreDuenio = galponGanadora?.NombreDuenio ?? "Propietario",
                    FotoUrl = galponGanadora is null
                        ? null
                        : UtilidadesFotos.ResolverUrlFotoLigera(galponGanadora.Id, galponGanadora.FotoUrl),
                    DuracionSegundos = masRapida.DuracionSegundos,
                    DuracionFormateada = $"{minRapida:D2}:{segRapida:D2}",
                    MotivoFinEtiqueta = MotorCotejoYRanking.FormatearMotivoFin(masRapida.MotivoFin),
                    EmpatesAdicionales = empatesAdicionales
                };
            }

            VentanaApuestasEstadoDto? ventanaDto = null;
            if (peleaActual is not null)
            {
                var ahoraUtc = DateTimeOffset.UtcNow;
                var enCombate = peleaActual.Estado == EstadoPelea.EnRuedo || peleaActual.Estado == EstadoPelea.Pausada;

                if (enCombate)
                {
                    ventanaDto = new VentanaApuestasEstadoDto
                    {
                        Id = peleaActual.Id,
                        EventoId = eventoId,
                        PeleaId = peleaActual.Id,
                        NumeroPelea = peleaActual.NumeroPelea,
                        NombreGalponRoja = peleaActual.GalloRojo?.Galpon?.NombreGalpon,
                        NombreGalponAzul = peleaActual.GalloAzul?.Galpon?.NombreGalpon,
                        Estado = EstadoVentanaApuestas.CerradaPorInicioPelea,
                        DuracionSegundos = 0,
                        FechaInicioUtc = peleaActual.FechaInicio ?? ahoraUtc,
                        FechaFinProgramadaUtc = null,
                        FechaCierreRealUtc = peleaActual.FechaInicio ?? ahoraUtc,
                        SegundosRestantes = 0,
                        EstaAbiertaVigente = false,
                        EnCuentaRegresiva = false,
                        SinLimiteTiempo = false,
                        PagosBloqueados = false,
                        MotivoCierre = "Combate en curso en el ruedo."
                    };
                }
                else if (peleaActual.Estado == EstadoPelea.Programada)
                {
                    var ventanaReal = await _context.VentanasApuestasPelea
                        .IgnoreQueryFilters()
                        .AsNoTracking()
                        .Where(v => v.EventoId == eventoId && v.PeleaId == peleaActual.Id)
                        .OrderByDescending(v => v.Id)
                        .FirstOrDefaultAsync();

                    if (ventanaReal is not null)
                    {
                        var eval = ReglasElegibilidadGallo.EvaluarVentana(ventanaReal, ahoraUtc);
                        ventanaDto = new VentanaApuestasEstadoDto
                        {
                            Id = ventanaReal.Id,
                            EventoId = eventoId,
                            PeleaId = peleaActual.Id,
                            NumeroPelea = peleaActual.NumeroPelea,
                            NombreGalponRoja = peleaActual.GalloRojo?.Galpon?.NombreGalpon,
                            NombreGalponAzul = peleaActual.GalloAzul?.Galpon?.NombreGalpon,
                            Estado = eval.EstadoEfectivo,
                            DuracionSegundos = ventanaReal.DuracionSegundos,
                            FechaInicioUtc = ventanaReal.FechaInicioUtc,
                            FechaFinProgramadaUtc = ventanaReal.FechaFinProgramadaUtc,
                            FechaCierreRealUtc = ventanaReal.FechaCierreRealUtc,
                            SegundosRestantes = eval.SegundosRestantes,
                            EstaAbiertaVigente = eval.EstaAbiertaVigente,
                            EnCuentaRegresiva = eval.EnCuentaRegresiva,
                            SinLimiteTiempo = eval.SinLimiteTiempo,
                            PagosBloqueados = false,
                            NombreUsuarioApertura = ventanaReal.NombreUsuarioApertura,
                            NombreUsuarioCuentaRegresiva = ventanaReal.NombreUsuarioCuentaRegresiva,
                            NombreUsuarioCierre = ventanaReal.NombreUsuarioCierre,
                            MotivoCierre = ventanaReal.MotivoCierre
                        };
                    }
                    else
                    {
                        ventanaDto = new VentanaApuestasEstadoDto
                        {
                            Id = null,
                            EventoId = eventoId,
                            PeleaId = peleaActual.Id,
                            NumeroPelea = peleaActual.NumeroPelea,
                            NombreGalponRoja = peleaActual.GalloRojo?.Galpon?.NombreGalpon,
                            NombreGalponAzul = peleaActual.GalloAzul?.Galpon?.NombreGalpon,
                            Estado = EstadoVentanaApuestas.Abierta,
                            DuracionSegundos = 0,
                            FechaInicioUtc = ahoraUtc,
                            FechaFinProgramadaUtc = null,
                            FechaCierreRealUtc = null,
                            SegundosRestantes = 0,
                            EstaAbiertaVigente = true,
                            EnCuentaRegresiva = false,
                            SinLimiteTiempo = true,
                            PagosBloqueados = false
                        };
                    }
                }
            }

            return new DatosTvEnVivoDto
            {
                Evento = evento,
                PeleaActual = peleaActual,
                PeleaSiguiente = peleaSiguiente,
                PeleaEnPreparacion = peleaEnPreparacion,
                UltimaPeleaFinalizada = ultimaPeleaFinalizada,
                VentanaApuestas = ventanaDto,
                TopLeaderboard = topLeaderboard,
                PeleaMasRapida = peleaMasRapidaTv,
                TotalPeleasTorneo = totales?.TotalTorneo ?? 0,
                TotalPeleasFinalizadas = totales?.TotalFinalizadas ?? 0,
                TotalPeleasPactadasLibres = totales?.TotalPactadas ?? 0
            };
        }

        public async Task<(int EventoId, bool FinalizadoORevocado)?> ObtenerEstadoEventoPorCodigoPublicoAsync(string codigoPublico)
        {
            if (!CodigoPublicoEvento.EsValido(codigoPublico))
            {
                return null;
            }

            var evento = await _context.EventosGallera
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(e => e.CodigoPublico == codigoPublico)
                .Select(e => new
                {
                    e.Id,
                    FinalizadoORevocado = e.TvPublicaRevocada
                })
                .FirstOrDefaultAsync();

            return evento is null ? null : (evento.Id, evento.FinalizadoORevocado);
        }

        public async Task<(int EventoId, string CodigoPublico, bool FinalizadoORevocado)?> ObtenerEventoActivoParaTvAsync()
        {
            // 1. Prioridad maxima: evento no finalizado con pelea activa en ruedo o pausada
            var peleaActiva = await _context.PeleasCombate
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(p => p.Estado == EstadoPelea.EnRuedo || p.Estado == EstadoPelea.Pausada)
                .OrderByDescending(p => p.Id)
                .Select(p => new { p.EventoId })
                .FirstOrDefaultAsync();

            if (peleaActiva is not null)
            {
                var eventoConPelea = await _context.EventosGallera
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Where(e => e.Id == peleaActiva.EventoId && e.Estado != EstadoEvento.Finalizado && !e.TvPublicaRevocada)
                    .Select(e => new { e.Id, e.CodigoPublico, FinalizadoORevocado = false })
                    .FirstOrDefaultAsync();

                if (eventoConPelea is not null)
                {
                    return (eventoConPelea.Id, eventoConPelea.CodigoPublico, false);
                }
            }

            // 2. Prioridad alta: evento con peleas registradas
            var peleaRegistrada = await _context.PeleasCombate
                .IgnoreQueryFilters()
                .AsNoTracking()
                .OrderByDescending(p => p.Id)
                .Select(p => new { p.EventoId })
                .FirstOrDefaultAsync();

            if (peleaRegistrada is not null)
            {
                var eventoConPeleas = await _context.EventosGallera
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Where(e => e.Id == peleaRegistrada.EventoId && e.Estado != EstadoEvento.Finalizado && !e.TvPublicaRevocada)
                    .Select(e => new { e.Id, e.CodigoPublico, FinalizadoORevocado = false })
                    .FirstOrDefaultAsync();

                if (eventoConPeleas is not null)
                {
                    return (eventoConPeleas.Id, eventoConPeleas.CodigoPublico, false);
                }
            }

            // 3. Prioridad general: cualquier evento vigente no finalizado
            var evento = await _context.EventosGallera
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(e => e.Estado != EstadoEvento.Finalizado && !e.TvPublicaRevocada)
                .OrderByDescending(e => e.Fecha)
                .ThenByDescending(e => e.Id)
                .Select(e => new
                {
                    e.Id,
                    e.CodigoPublico,
                    FinalizadoORevocado = false
                })
                .FirstOrDefaultAsync();

            if (evento is not null)
            {
                return (evento.Id, evento.CodigoPublico, evento.FinalizadoORevocado);
            }

            var ultimo = await _context.EventosGallera
                .IgnoreQueryFilters()
                .AsNoTracking()
                .OrderByDescending(e => e.Fecha)
                .ThenByDescending(e => e.Id)
                .Select(e => new
                {
                    e.Id,
                    e.CodigoPublico,
                    FinalizadoORevocado = e.TvPublicaRevocada
                })
                .FirstOrDefaultAsync();

            return ultimo is null ? null : (ultimo.Id, ultimo.CodigoPublico, ultimo.FinalizadoORevocado);
        }

        public async Task InicializarDatosEjemploAsync()
        {
            // Solo inicializar si no hay eventos galleros
            if (await _context.EventosGallera.AnyAsync())
            {
                return;
            }

            var evento = new EventoGallera
            {
                NumeroEvento = 1,
                CodigoPublico = CodigoPublicoEvento.Generar(),
                Nombre = "Gran Derbi de Noviembre 2026",
                Fecha = DateTimeOffset.UtcNow,
                Ubicacion = "Coliseo Monumental El Rosedal, Lima - Perú",
                PuntosVictoria = 3,
                PuntosEmpate = 1,
                PuntosDerrota = 0,
                TiempoLimiteSegundos = 600, // 10 minutos
                ToleranciaPesoGramos = 20m, // 20 gramos
                TarifaInscripcionSoles = 150m,
                PrecioEntradaTaquillaSoles = 30m,
                CantidadEntradasVendidas = 145,
                Estado = EstadoEvento.EnProgreso,
                Observaciones = "Torneo oficial apertura con sistema digital de pesaje y cotejo."
            };

            _context.EventosGallera.Add(evento);
            await _context.SaveChangesAsync();

            var galpon1 = new Galpon
            {
                EventoId = evento.Id,
                NombreGalpon = "Galpón El Relámpago",
                NombreDuenio = "Carlos Mendoza",
                DocumentoIdentidad = "45879632",
                Telefono = "987456321",
                Ciudad = "Lima",
                Pais = "Perú"
            };

            var galpon2 = new Galpon
            {
                EventoId = evento.Id,
                NombreGalpon = "Galpon San Martín",
                NombreDuenio = "José Luis Torres",
                DocumentoIdentidad = "10254789",
                Telefono = "954123654",
                Ciudad = "Ica",
                Pais = "Perú"
            };

            var galpon3 = new Galpon
            {
                EventoId = evento.Id,
                NombreGalpon = "Criadero Los Laureles",
                NombreDuenio = "Martín Quispe",
                DocumentoIdentidad = "71258963",
                Telefono = "963258741",
                Ciudad = "Trujillo",
                Pais = "Perú"
            };

            var galpon4 = new Galpon
            {
                EventoId = evento.Id,
                NombreGalpon = "Galpon El Diamante",
                NombreDuenio = "Andrés Carranza",
                DocumentoIdentidad = "40258741",
                Telefono = "912345678",
                Ciudad = "Chiclayo",
                Pais = "Perú"
            };

            _context.Galpones.AddRange(galpon1, galpon2, galpon3, galpon4);
            await _context.SaveChangesAsync();

            var gallo1 = new GalloCombate
            {
                EventoId = evento.Id,
                GalponId = galpon1.Id,
                NumeroAnillo = "PE-2026-0101",
                PesoGramos = 2150m,
                ColorPluma = "Giro Real",
                TipoArma = "Carey",
                EstadoSanitario = EstadoSanitarioGallo.Aprobado,
                CasillaJaula = "0001"
            };

            var gallo2 = new GalloCombate
            {
                EventoId = evento.Id,
                GalponId = galpon2.Id,
                NumeroAnillo = "PE-2026-0202",
                PesoGramos = 2162m,
                ColorPluma = "Cenizo",
                TipoArma = "Carey",
                EstadoSanitario = EstadoSanitarioGallo.Aprobado,
                CasillaJaula = "0002"
            };

            var gallo3 = new GalloCombate
            {
                EventoId = evento.Id,
                GalponId = galpon3.Id,
                NumeroAnillo = "PE-2026-0303",
                PesoGramos = 2210m,
                ColorPluma = "Carmelo Fino",
                TipoArma = "Fibra",
                EstadoSanitario = EstadoSanitarioGallo.Aprobado,
                CasillaJaula = "0003"
            };

            var gallo4 = new GalloCombate
            {
                EventoId = evento.Id,
                GalponId = galpon4.Id,
                NumeroAnillo = "PE-2026-0404",
                PesoGramos = 2225m,
                ColorPluma = "Marañón",
                TipoArma = "Fibra",
                EstadoSanitario = EstadoSanitarioGallo.Aprobado,
                CasillaJaula = "0004"
            };

            _context.GallosCombate.AddRange(gallo1, gallo2, gallo3, gallo4);
            await _context.SaveChangesAsync();

            var pelea1 = new PeleaCombate
            {
                EventoId = evento.Id,
                NumeroPelea = 1,
                GalloRojoId = gallo1.Id,
                GalloAzulId = gallo2.Id,
                DiferenciaPesoGramos = 12m,
                EsPactoManual = false,
                TipoPelea = TipoPelea.TorneoOficial,
                Estado = EstadoPelea.Finalizada,
                Resultado = ResultadoPelea.VictoriaRoja,
                GalloGanadorId = gallo1.Id,
                GalponGanadoraId = galpon1.Id,
                DuracionSegundos = 185,
                MotivoFin = MotivoFinalizacionPelea.Nocaut,
                NotasJuez = "Victoria fulminante por nocaut en el ruedo."
            };

            var pelea2 = new PeleaCombate
            {
                EventoId = evento.Id,
                NumeroPelea = 2,
                GalloRojoId = gallo3.Id,
                GalloAzulId = gallo4.Id,
                DiferenciaPesoGramos = 15m,
                EsPactoManual = false,
                TipoPelea = TipoPelea.TorneoOficial,
                Estado = EstadoPelea.Programada,
                Resultado = ResultadoPelea.Pendiente,
                DuracionSegundos = 0,
                MotivoFin = MotivoFinalizacionPelea.Pendiente
            };

            _context.PeleasCombate.AddRange(pelea1, pelea2);
            await _context.SaveChangesAsync();

            var venta1 = new VentaTaquilla
            {
                EventoId = evento.Id,
                TipoEntrada = "General",
                CantidadBoletos = 2,
                PrecioUnitarioSoles = 30m,
                TotalSoles = 60m,
                MetodoPago = "Efectivo",
                NombreUsuarioTaquillero = "taquilla",
                FechaVenta = DateTime.UtcNow.AddHours(-2)
            };

            var venta2 = new VentaTaquilla
            {
                EventoId = evento.Id,
                TipoEntrada = "Palco",
                CantidadBoletos = 1,
                PrecioUnitarioSoles = 80m,
                TotalSoles = 80m,
                MetodoPago = "Yape",
                NumeroComprobante = "YAPE-984512",
                NombreUsuarioTaquillero = "taquilla",
                FechaVenta = DateTime.UtcNow.AddHours(-1)
            };

            _context.VentasTaquilla.AddRange(venta1, venta2);
            await _context.SaveChangesAsync();
        }

        private async Task<(List<GalloCombate> Candidatos, int UltimoNumeroPelea)> ObtenerCandidatosCotejoAsync(int eventoId)
        {
            var gallosDisponibles = await _context.GallosCombate
                .AsNoTracking()
                .Include(g => g.Galpon)
                .Where(g => g.EventoId == eventoId
                    && g.EstadoSanitario == EstadoSanitarioGallo.Aprobado
                    && g.Galpon != null
                    && !g.Galpon.Suspendida)
                .OrderBy(g => g.PesoGramos)
                .ThenBy(g => g.Id)
                .ToListAsync();

            var peleasEvento = await _context.PeleasCombate
                .AsNoTracking()
                .Where(p => p.EventoId == eventoId)
                .ToListAsync();

            var candidatos = gallosDisponibles
                .Where(g => ReglasElegibilidadGallo.EvaluarGallo(g, peleasEvento).PuedeCrearNuevaPelea)
                .ToList();

            var ultimoNumeroPelea = peleasEvento.Count > 0
                ? peleasEvento.Max(p => p.NumeroPelea)
                : 0;

            return (candidatos, ultimoNumeroPelea);
        }

        private async Task<EventoGallera?> ObtenerEventoParaActualizacionAsync(int eventoId)
        {
            if (_context.EmpresaActualId is int empresaId)
            {
                return await _context.EventosGallera
                    .FromSqlInterpolated($@"
                        SELECT * FROM ""EventosGallera""
                        WHERE ""Id"" = {eventoId} AND ""EmpresaId"" = {empresaId}
                        FOR UPDATE")
                    .IgnoreQueryFilters()
                    .FirstOrDefaultAsync();
            }

            return await _context.EventosGallera
                .FromSqlInterpolated($@"
                    SELECT * FROM ""EventosGallera""
                    WHERE ""Id"" = {eventoId}
                    FOR UPDATE")
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync();
        }

        private async Task<PeleaCombate?> ObtenerPeleaParaActualizacionAsync(int peleaId)
        {
            if (_context.EmpresaActualId is int empresaId)
            {
                return await _context.PeleasCombate
                    .FromSqlInterpolated($@"
                        SELECT * FROM ""PeleasCombate""
                        WHERE ""Id"" = {peleaId} AND ""EmpresaId"" = {empresaId}
                        FOR UPDATE")
                    .IgnoreQueryFilters()
                    .FirstOrDefaultAsync();
            }

            return await _context.PeleasCombate
                .FromSqlInterpolated($@"
                    SELECT * FROM ""PeleasCombate""
                    WHERE ""Id"" = {peleaId}
                    FOR UPDATE")
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync();
        }

        private static void LimpiarFotosParaRespuestaLigera(GalloCombate? rojo, GalloCombate? azul)
        {
            if (rojo?.Galpon is not null)
            {
                rojo.Galpon.FotoUrl = UtilidadesFotos.ResolverUrlFotoLigera(rojo.Galpon.Id, rojo.Galpon.FotoUrl);
                rojo.Galpon.DocumentoIdentidad = null;
                rojo.Galpon.Telefono = null;
            }
            if (azul?.Galpon is not null)
            {
                azul.Galpon.FotoUrl = UtilidadesFotos.ResolverUrlFotoLigera(azul.Galpon.Id, azul.Galpon.FotoUrl);
                azul.Galpon.DocumentoIdentidad = null;
                azul.Galpon.Telefono = null;
            }
        }

        private static void ConvertirFotosPeleaAUrlLigera(PeleaCombate? pelea)
        {
            if (pelea is null)
            {
                return;
            }

            pelea.NotasJuez = null;
            LimpiarFotosParaRespuestaLigera(pelea.GalloRojo, pelea.GalloAzul);
        }
    }
}
