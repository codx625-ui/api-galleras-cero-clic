namespace SilogisApi.Models
{
    public sealed class ResultadoElegibilidadGallo
    {
        public int GalloId { get; init; }
        public int GalponId { get; init; }
        public string NumeroAnillo { get; init; } = string.Empty;
        public string CasillaJaula { get; init; } = string.Empty;
        public decimal PesoGramos { get; init; }
        public string ColorPluma { get; init; } = string.Empty;
        public string TipoArma { get; init; } = string.Empty;
        public string NombreGalpon { get; init; } = string.Empty;
        public string NombreDuenio { get; init; } = string.Empty;
        public string? DocumentoIdentidadDuenio { get; init; }
        public string? TelefonoDuenio { get; init; }
        public EstadoElegibilidadGallo Estado { get; init; }
        public string EstadoEtiqueta { get; init; } = string.Empty;
        public bool PuedeCrearNuevaPelea { get; init; }
        public bool PuedePactarEnPeleaProgramada { get; init; }
        public bool PuedeReingresar { get; init; }
        public int CantidadParticipacionesCompletadas { get; init; }
        public int ParticipacionesPermitidas { get; init; }
        public int? PeleaProgramadaId { get; init; }
        public int? PeleaProgramadaNumero { get; init; }
        public int? PeleaEnCursoId { get; init; }
        public int? PeleaEnCursoNumero { get; init; }
        public int? UltimaPeleaFinalizadaNumero { get; init; }
        public string Motivo { get; init; } = string.Empty;
    }

    public sealed class EstadoVentanaEvaluado
    {
        public EstadoVentanaApuestas EstadoEfectivo { get; init; }
        public string EstadoEtiqueta { get; init; } = string.Empty;
        public bool EstaAbiertaVigente { get; init; }
        public bool EnCuentaRegresiva { get; init; }
        public bool SinLimiteTiempo { get; init; }
        public bool ExpiroPorTiempo { get; init; }
        public int SegundosRestantes { get; init; }
        public bool PagosBloqueados => EstaAbiertaVigente;
        public bool RegistrosPublicosHabilitados => EstaAbiertaVigente;
    }

    /// <summary>
    /// Reglas puras y compartidas para la elegibilidad de gallos (cotejo, reingresos
    /// y pactos entre duenios) y la evaluacion cronometrada de ventanas de apuestas (5 a 10 min).
    /// </summary>
    public static class ReglasElegibilidadGallo
    {
        public const int DuracionMinimaVentanaSegundos = 300; // 5 minutos
        public const int DuracionMaximaVentanaSegundos = 600; // 10 minutos
        public const int DuracionDefectoVentanaSegundos = 300; // 5 minutos

        public static string? ValidarDuracionVentana(int duracionSegundos)
        {
            if (duracionSegundos < DuracionMinimaVentanaSegundos
                || duracionSegundos > DuracionMaximaVentanaSegundos)
            {
                return "La ventana de apuestas debe durar entre 5 y 10 minutos (300 a 600 segundos).";
            }

            return null;
        }

        public static string ObtenerEtiquetaEstadoVentana(EstadoVentanaApuestas estado)
            => estado switch
            {
                EstadoVentanaApuestas.SinAbrir => "Sin abrir",
                EstadoVentanaApuestas.Abierta => "Apuestas abiertas",
                EstadoVentanaApuestas.CuentaRegresivaCierre => "Cerrando apuestas",
                EstadoVentanaApuestas.CerradaPorTiempo => "Cerrada por tiempo",
                EstadoVentanaApuestas.CerradaManual => "Cerrada manualmente",
                EstadoVentanaApuestas.CerradaPorInicioPelea => "Cerrada por inicio de pelea",
                _ => estado.ToString()
            };

        public static string ObtenerEtiquetaElegibilidad(EstadoElegibilidadGallo estado)
            => estado switch
            {
                EstadoElegibilidadGallo.Disponible => "Disponible",
                EstadoElegibilidadGallo.Programado => "Programado",
                EstadoElegibilidadGallo.EnPelea => "En pelea",
                EstadoElegibilidadGallo.YaParticipo => "Ya participó",
                EstadoElegibilidadGallo.HabilitadoReingreso => "Habilitado (reingreso)",
                EstadoElegibilidadGallo.NoApto => "No apto",
                _ => estado.ToString()
            };

        public static string ObtenerEtiquetaEstadoPacto(EstadoPactoApuesta estado)
            => estado switch
            {
                EstadoPactoApuesta.PendienteCustodia => "Pendiente de custodia",
                EstadoPactoApuesta.Vigente => "Vigente",
                EstadoPactoApuesta.Liquidado => "Liquidado",
                EstadoPactoApuesta.Anulado => "Anulado",
                _ => estado.ToString()
            };

        public static EstadoVentanaEvaluado EvaluarVentana(
            VentanaApuestasPelea? ventana,
            DateTimeOffset ahoraUtc)
        {
            if (ventana is null)
            {
                return new EstadoVentanaEvaluado
                {
                    EstadoEfectivo = EstadoVentanaApuestas.SinAbrir,
                    EstadoEtiqueta = ObtenerEtiquetaEstadoVentana(EstadoVentanaApuestas.SinAbrir),
                    EstaAbiertaVigente = false,
                    ExpiroPorTiempo = false,
                    SegundosRestantes = 0
                };
            }

            if (ventana.Estado == EstadoVentanaApuestas.Abierta)
            {
                if (!ventana.FechaFinProgramadaUtc.HasValue)
                {
                    return new EstadoVentanaEvaluado
                    {
                        EstadoEfectivo = EstadoVentanaApuestas.Abierta,
                        EstadoEtiqueta = ObtenerEtiquetaEstadoVentana(EstadoVentanaApuestas.Abierta),
                        EstaAbiertaVigente = true,
                        EnCuentaRegresiva = false,
                        SinLimiteTiempo = true,
                        ExpiroPorTiempo = false,
                        SegundosRestantes = 0
                    };
                }

                var segundosRestantes = (int)Math.Ceiling((ventana.FechaFinProgramadaUtc.Value - ahoraUtc).TotalSeconds);
                if (segundosRestantes <= 0)
                {
                    return new EstadoVentanaEvaluado
                    {
                        EstadoEfectivo = EstadoVentanaApuestas.CerradaPorTiempo,
                        EstadoEtiqueta = ObtenerEtiquetaEstadoVentana(EstadoVentanaApuestas.CerradaPorTiempo),
                        EstaAbiertaVigente = false,
                        EnCuentaRegresiva = false,
                        SinLimiteTiempo = false,
                        ExpiroPorTiempo = true,
                        SegundosRestantes = 0
                    };
                }

                return new EstadoVentanaEvaluado
                {
                    EstadoEfectivo = EstadoVentanaApuestas.Abierta,
                    EstadoEtiqueta = ObtenerEtiquetaEstadoVentana(EstadoVentanaApuestas.Abierta),
                    EstaAbiertaVigente = true,
                    EnCuentaRegresiva = true,
                    SinLimiteTiempo = false,
                    ExpiroPorTiempo = false,
                    SegundosRestantes = segundosRestantes
                };
            }

            if (ventana.Estado == EstadoVentanaApuestas.CuentaRegresivaCierre)
            {
                if (!ventana.FechaFinProgramadaUtc.HasValue)
                {
                    return new EstadoVentanaEvaluado
                    {
                        EstadoEfectivo = EstadoVentanaApuestas.CerradaPorTiempo,
                        EstadoEtiqueta = ObtenerEtiquetaEstadoVentana(EstadoVentanaApuestas.CerradaPorTiempo),
                        EstaAbiertaVigente = false,
                        EnCuentaRegresiva = false,
                        SinLimiteTiempo = false,
                        ExpiroPorTiempo = true,
                        SegundosRestantes = 0
                    };
                }

                var segundosRestantes = (int)Math.Ceiling((ventana.FechaFinProgramadaUtc.Value - ahoraUtc).TotalSeconds);
                if (segundosRestantes <= 0)
                {
                    return new EstadoVentanaEvaluado
                    {
                        EstadoEfectivo = EstadoVentanaApuestas.CerradaPorTiempo,
                        EstadoEtiqueta = ObtenerEtiquetaEstadoVentana(EstadoVentanaApuestas.CerradaPorTiempo),
                        EstaAbiertaVigente = false,
                        EnCuentaRegresiva = false,
                        SinLimiteTiempo = false,
                        ExpiroPorTiempo = true,
                        SegundosRestantes = 0
                    };
                }

                return new EstadoVentanaEvaluado
                {
                    EstadoEfectivo = EstadoVentanaApuestas.CuentaRegresivaCierre,
                    EstadoEtiqueta = ObtenerEtiquetaEstadoVentana(EstadoVentanaApuestas.CuentaRegresivaCierre),
                    EstaAbiertaVigente = true,
                    EnCuentaRegresiva = true,
                    SinLimiteTiempo = false,
                    ExpiroPorTiempo = false,
                    SegundosRestantes = segundosRestantes
                };
            }

            return new EstadoVentanaEvaluado
            {
                EstadoEfectivo = ventana.Estado,
                EstadoEtiqueta = ObtenerEtiquetaEstadoVentana(ventana.Estado),
                EstaAbiertaVigente = false,
                ExpiroPorTiempo = false,
                SegundosRestantes = 0
            };
        }

        public static ResultadoElegibilidadGallo EvaluarGallo(
            GalloCombate gallo,
            IEnumerable<PeleaCombate> peleasEvento)
        {
            var peleasDelGallo = peleasEvento
                .Where(p => p.GalloRojoId == gallo.Id || p.GalloAzulId == gallo.Id)
                .OrderByDescending(p => p.NumeroPelea)
                .ToList();

            var peleaEnCurso = peleasDelGallo.FirstOrDefault(p =>
                p.Estado == EstadoPelea.EnRuedo || p.Estado == EstadoPelea.Pausada);

            var peleaProgramada = peleasDelGallo.FirstOrDefault(p =>
                p.Estado == EstadoPelea.Programada);

            var peleasFinalizadas = peleasDelGallo
                .Where(p => p.Estado == EstadoPelea.Finalizada || p.Estado == EstadoPelea.Descalificada)
                .ToList();

            var participacionesCompletadas = peleasFinalizadas.Count;
            var participacionesPermitidas = Math.Max(1, gallo.ParticipacionesPermitidas);
            var ultimaFinalizadaNumero = peleasFinalizadas.FirstOrDefault()?.NumeroPelea;

            EstadoElegibilidadGallo estado;
            bool puedeCrearNuevaPelea;
            bool puedePactarEnProgramada;
            bool puedeReingresar;
            string motivo;

            if (gallo.EstadoSanitario != EstadoSanitarioGallo.Aprobado || gallo.Galpon?.Suspendida == true)
            {
                estado = EstadoElegibilidadGallo.NoApto;
                puedeCrearNuevaPelea = false;
                puedePactarEnProgramada = false;
                puedeReingresar = false;
                motivo = gallo.Galpon?.Suspendida == true
                    ? "La galpon o galpón se encuentra suspendida."
                    : "El gallo no cuenta con estado sanitario aprobado.";
            }
            else if (peleaEnCurso is not null)
            {
                estado = EstadoElegibilidadGallo.EnPelea;
                puedeCrearNuevaPelea = false;
                puedePactarEnProgramada = false;
                puedeReingresar = false;
                motivo = $"Bloqueado: actualmente peleando en la Pelea #{peleaEnCurso.NumeroPelea}.";
            }
            else if (peleaProgramada is not null)
            {
                estado = EstadoElegibilidadGallo.Programado;
                puedeCrearNuevaPelea = false;
                puedePactarEnProgramada = true;
                puedeReingresar = false;
                motivo = $"Programado en la Pelea #{peleaProgramada.NumeroPelea} (habilitado para pacto entre dueños antes de iniciar).";
            }
            else if (participacionesCompletadas >= participacionesPermitidas)
            {
                estado = EstadoElegibilidadGallo.YaParticipo;
                puedeCrearNuevaPelea = false;
                puedePactarEnProgramada = false;
                puedeReingresar = true;
                motivo = ultimaFinalizadaNumero.HasValue
                    ? $"Bloqueado: ya participó en la Pelea #{ultimaFinalizadaNumero.Value}. Requiere re-habilitación para volver a participar."
                    : "Bloqueado: ya completó su participación autorizada. Requiere re-habilitación.";
            }
            else if (participacionesCompletadas > 0)
            {
                estado = EstadoElegibilidadGallo.HabilitadoReingreso;
                puedeCrearNuevaPelea = true;
                puedePactarEnProgramada = true;
                puedeReingresar = false;
                motivo = $"Habilitado por reingreso para su participación #{participacionesCompletadas + 1}.";
            }
            else
            {
                estado = EstadoElegibilidadGallo.Disponible;
                puedeCrearNuevaPelea = true;
                puedePactarEnProgramada = true;
                puedeReingresar = false;
                motivo = "Disponible para cotejo o pacto entre dueños.";
            }

            return new ResultadoElegibilidadGallo
            {
                GalloId = gallo.Id,
                GalponId = gallo.GalponId,
                NumeroAnillo = gallo.NumeroAnillo,
                CasillaJaula = gallo.CasillaJaula,
                PesoGramos = gallo.PesoGramos,
                ColorPluma = gallo.ColorPluma,
                TipoArma = gallo.TipoArma,
                NombreGalpon = gallo.Galpon?.NombreGalpon ?? "Sin galpón",
                NombreDuenio = gallo.Galpon?.NombreDuenio ?? "Sin dueño",
                DocumentoIdentidadDuenio = MotorCalculoApuestas.ExtraerDniValido(gallo.Galpon?.DocumentoIdentidad),
                TelefonoDuenio = MotorCalculoApuestas.ExtraerCelularPeruanoValido(gallo.Galpon?.Telefono),
                Estado = estado,
                EstadoEtiqueta = ObtenerEtiquetaElegibilidad(estado),
                PuedeCrearNuevaPelea = puedeCrearNuevaPelea,
                PuedePactarEnPeleaProgramada = puedePactarEnProgramada,
                PuedeReingresar = puedeReingresar,
                CantidadParticipacionesCompletadas = participacionesCompletadas,
                ParticipacionesPermitidas = participacionesPermitidas,
                PeleaProgramadaId = peleaProgramada?.Id,
                PeleaProgramadaNumero = peleaProgramada?.NumeroPelea,
                PeleaEnCursoId = peleaEnCurso?.Id,
                PeleaEnCursoNumero = peleaEnCurso?.NumeroPelea,
                UltimaPeleaFinalizadaNumero = ultimaFinalizadaNumero,
                Motivo = motivo
            };
        }
    }
}
