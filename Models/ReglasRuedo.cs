namespace SilogisApi.Models
{
    /// <summary>
    /// Reglas puras del ruedo para cálculo de cronómetro, concurrencia y validación de dictámenes del juez.
    /// </summary>
    public static class ReglasRuedo
    {
        public readonly record struct ResultadoValidacionDictamen(
            bool EsValido,
            int CodigoHttp,
            string? MensajeError,
            int DuracionFinalSegundos
        );

        public const int TopeTecnicoSegundos = 7200;

        public static int ObtenerLimiteSegundos(EventoGallera? evento)
        {
            return Math.Clamp(evento?.TiempoLimiteSegundos ?? TopeTecnicoSegundos, 1, TopeTecnicoSegundos);
        }

        public static int? ObtenerLimiteEfectivoSegundos(PeleaCombate pelea)
        {
            if (pelea.SinLimiteTiempo)
            {
                return null;
            }

            if (pelea.TiempoLimitePersonalizadoSegundos.HasValue)
            {
                return Math.Clamp(pelea.TiempoLimitePersonalizadoSegundos.Value, 60, TopeTecnicoSegundos);
            }

            return ObtenerLimiteSegundos(pelea.Evento);
        }

        public static int ObtenerDuracionActual(
            PeleaCombate pelea,
            int? limiteSegundos,
            DateTimeOffset? fechaActual = null)
        {
            var duracion = (double)pelea.DuracionSegundos;
            if (pelea.Estado == EstadoPelea.EnRuedo && pelea.FechaInicioReloj.HasValue)
            {
                var ahora = fechaActual ?? DateTimeOffset.UtcNow;
                var segundosActivos = Math.Max(0d, (ahora - pelea.FechaInicioReloj.Value).TotalSeconds);
                // Redondeo simétrico para absorber latencias sub-segundo al pausar o declarar tablas al límite.
                duracion += segundosActivos;
            }

            var topeMaximo = limiteSegundos.HasValue
                ? Math.Clamp(limiteSegundos.Value, 1, TopeTecnicoSegundos)
                : TopeTecnicoSegundos;
            var segundosEnteros = (int)Math.Round(duracion, MidpointRounding.AwayFromZero);
            return Math.Clamp(segundosEnteros, 0, topeMaximo);
        }

        public static bool TieneConflictoDeVersion(PeleaCombate pelea, int? versionEsperada)
        {
            return versionEsperada.HasValue && pelea.VersionRegistro != versionEsperada.Value;
        }

        public static bool EsResultadoFinalValido(ResultadoPelea resultado)
        {
            return resultado == ResultadoPelea.VictoriaRoja
                || resultado == ResultadoPelea.VictoriaAzul
                || resultado == ResultadoPelea.Tablas
                || resultado == ResultadoPelea.DescalificacionRoja
                || resultado == ResultadoPelea.DescalificacionAzul
                || resultado == ResultadoPelea.DobleDescalificacion;
        }

        public static bool EsMotivoCompatible(
            ResultadoPelea resultado,
            MotivoFinalizacionPelea motivo)
        {
            if (resultado == ResultadoPelea.Tablas)
            {
                return motivo == MotivoFinalizacionPelea.LimiteTiempo;
            }

            if (resultado == ResultadoPelea.DescalificacionRoja
                || resultado == ResultadoPelea.DescalificacionAzul
                || resultado == ResultadoPelea.DobleDescalificacion)
            {
                return motivo == MotivoFinalizacionPelea.Descalificacion;
            }

            return motivo == MotivoFinalizacionPelea.Nocaut
                || motivo == MotivoFinalizacionPelea.Abandono;
        }

        public static ResultadoValidacionDictamen ValidarSolicitudDictamen(
            PeleaCombate pelea,
            ResultadoPelea resultado,
            MotivoFinalizacionPelea motivoFin,
            int? versionEsperada,
            int? limiteSegundos,
            DateTimeOffset? fechaActual = null)
        {
            if (!EsResultadoFinalValido(resultado)
                || !Enum.IsDefined(motivoFin)
                || !EsMotivoCompatible(resultado, motivoFin))
            {
                return new ResultadoValidacionDictamen(
                    false,
                    400,
                    "El resultado y el motivo de finalización no son válidos o no corresponden entre sí.",
                    0);
            }

            if (pelea.Estado == EstadoPelea.Finalizada
                || pelea.Estado == EstadoPelea.Descalificada)
            {
                return new ResultadoValidacionDictamen(
                    false,
                    409,
                    "La pelea ya tiene un dictamen final registrado.",
                    0);
            }

            if (TieneConflictoDeVersion(pelea, versionEsperada))
            {
                return new ResultadoValidacionDictamen(
                    false,
                    409,
                    "Otro usuario modificó el estado o cronómetro de la pelea. Se actualizaron los datos vigentes.",
                    0);
            }

            if (pelea.Evento is null)
            {
                return new ResultadoValidacionDictamen(
                    false,
                    404,
                    "No se encontró el evento de la pelea.",
                    0);
            }

            if (pelea.Evento.Estado == EstadoEvento.Finalizado)
            {
                return new ResultadoValidacionDictamen(
                    false,
                    409,
                    "El evento ya fue finalizado; no se admiten nuevos dictámenes.",
                    0);
            }

            var limiteEfectivo = pelea.SinLimiteTiempo ? null : limiteSegundos;
            var duracionFinal = ObtenerDuracionActual(pelea, limiteEfectivo, fechaActual);

            if (resultado == ResultadoPelea.Tablas)
            {
                if (!limiteEfectivo.HasValue)
                {
                    return new ResultadoValidacionDictamen(
                        false,
                        400,
                        "En modo tiempo libre no se puede declarar tablas por límite de tiempo; debe definirse un ganador o descalificación.",
                        duracionFinal);
                }

                if (duracionFinal < limiteEfectivo.Value)
                {
                    return new ResultadoValidacionDictamen(
                        false,
                        400,
                        "Solo se puede declarar tablas después de alcanzar el límite de tiempo.",
                        duracionFinal);
                }
            }

            if (motivoFin == MotivoFinalizacionPelea.Nocaut
                && pelea.Estado == EstadoPelea.Programada
                && duracionFinal == 0)
            {
                return new ResultadoValidacionDictamen(
                    false,
                    400,
                    "No se puede registrar nocaut antes de iniciar el cronómetro del combate. Inicie el reloj o registre abandono o descalificación.",
                    duracionFinal);
            }

            return new ResultadoValidacionDictamen(true, 200, null, duracionFinal);
        }

        public static (int? GalloId, int? GalponId) ObtenerGanador(PeleaCombate pelea)
        {
            if (pelea.Resultado == ResultadoPelea.VictoriaRoja
                || pelea.Resultado == ResultadoPelea.DescalificacionAzul)
            {
                return (pelea.GalloRojoId, pelea.GalloRojo?.GalponId);
            }

            if (pelea.Resultado == ResultadoPelea.VictoriaAzul
                || pelea.Resultado == ResultadoPelea.DescalificacionRoja)
            {
                return (pelea.GalloAzulId, pelea.GalloAzul?.GalponId);
            }

            return (null, null);
        }
    }
}
