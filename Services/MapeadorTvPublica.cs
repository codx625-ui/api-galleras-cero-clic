using System.Text;
using System.Text.RegularExpressions;
using SilogisApi.Models;

namespace SilogisApi.Services
{
    /// <summary>
    /// Convierte la instantánea interna de la TV en el contrato público de la pantalla por evento.
    /// Solo copia campos permitidos (lista blanca) y sanea cada texto antes de exponerlo.
    /// </summary>
    public static partial class MapeadorTvPublica
    {
        private const int LongitudMaximaNombre = 150;
        private const int LongitudMaximaCorta = 80;

        // Única forma de foto admitida: la URL ligera interna generada por UtilidadesFotos.
        [GeneratedRegex("^/api/galpones/[0-9]{1,10}/foto\\?v=[0-9a-f]{12}\\z", RegexOptions.CultureInvariant)]
        private static partial Regex PatronFotoSegura();

        public static bool EstaFinalizadoORevocado(DatosTvEnVivoDto interno)
        {
            return interno.Evento.TvPublicaRevocada;
        }

        public static DatosTvPublicoDto CrearVacio()
        {
            return new DatosTvPublicoDto
            {
                Evento = new EventoTvPublicoDto
                {
                    Id = 0,
                    Nombre = "Coliseo Gallero",
                    CodigoPublico = string.Empty,
                    Estado = EstadoEvento.Configuracion,
                    TiempoLimiteSegundos = 600
                },
                EstadoEvento = EstadoEvento.Configuracion,
                HayPeleaEnEjecucion = false,
                PeleaActual = null,
                PeleaSiguiente = null,
                PeleaEnPreparacion = null,
                UltimaPeleaFinalizada = null,
                VentanaApuestas = null,
                TopLeaderboard = new List<ElementoRankingTvPublicoDto>(),
                PeleaMasRapida = null,
                TotalPeleasTorneo = 0,
                TotalPeleasFinalizadas = 0,
                TotalPeleasOficiales = 0,
                PeleasOficialesConcluidas = 0
            };
        }

        public static DatosTvPublicoDto Convertir(DatosTvEnVivoDto interno)
        {
            // Solo se considera pelea iniciada la que está en ruedo o pausada; si no hay,
            // la pantalla muestra el QR del evento y la primera programada pasa a "Próximos".
            var actualInterna = interno.PeleaActual;
            var hayPeleaEnEjecucion = actualInterna is not null
                && (actualInterna.Estado == EstadoPelea.EnRuedo || actualInterna.Estado == EstadoPelea.Pausada);

            PeleaCombate? siguiente;
            PeleaCombate? enPreparacion;
            if (hayPeleaEnEjecucion || actualInterna is null)
            {
                siguiente = interno.PeleaSiguiente;
                enPreparacion = interno.PeleaEnPreparacion;
            }
            else
            {
                siguiente = actualInterna;
                enPreparacion = interno.PeleaSiguiente;
            }

            var totalOficiales = Math.Max(0, interno.TotalPeleasTorneo);
            var oficialesConcluidas = Math.Max(0, interno.TotalPeleasFinalizadas);

            PeleaMasRapidaTvDto? peleaMasRapidaSaneada = null;
            if (interno.PeleaMasRapida is not null)
            {
                peleaMasRapidaSaneada = new PeleaMasRapidaTvDto
                {
                    NumeroPelea = interno.PeleaMasRapida.NumeroPelea,
                    NombreGalpon = SanearTexto(interno.PeleaMasRapida.NombreGalpon, LongitudMaximaNombre),
                    NombreDuenio = SanearTexto(interno.PeleaMasRapida.NombreDuenio, LongitudMaximaNombre),
                    FotoUrl = SanearFoto(interno.PeleaMasRapida.FotoUrl),
                    DuracionSegundos = Math.Max(0, interno.PeleaMasRapida.DuracionSegundos),
                    DuracionFormateada = SanearTexto(interno.PeleaMasRapida.DuracionFormateada, 12),
                    MotivoFinEtiqueta = SanearTexto(interno.PeleaMasRapida.MotivoFinEtiqueta, LongitudMaximaCorta),
                    EmpatesAdicionales = interno.PeleaMasRapida.EmpatesAdicionales ?? new List<int>()
                };
            }

            return new DatosTvPublicoDto
            {
                Evento = new EventoTvPublicoDto
                {
                    Id = interno.Evento.Id,
                    Nombre = SanearTexto(interno.Evento.Nombre, LongitudMaximaNombre),
                    CodigoPublico = CodigoPublicoEvento.EsValido(interno.Evento.CodigoPublico)
                        ? interno.Evento.CodigoPublico
                        : string.Empty,
                    Estado = interno.Evento.Estado,
                    TiempoLimiteSegundos = Math.Clamp(interno.Evento.TiempoLimiteSegundos, 60, 7200)
                },
                EstadoEvento = interno.Evento.Estado,
                HayPeleaEnEjecucion = hayPeleaEnEjecucion,
                PeleaActual = hayPeleaEnEjecucion ? ConvertirPelea(actualInterna) : null,
                PeleaSiguiente = ConvertirPelea(siguiente),
                PeleaEnPreparacion = ConvertirPelea(enPreparacion),
                UltimaPeleaFinalizada = ConvertirPelea(interno.UltimaPeleaFinalizada),
                VentanaApuestas = ConvertirVentanaApuestas(interno.VentanaApuestas),
                TopLeaderboard = interno.TopLeaderboard
                    .Take(200)
                    .Select(elemento => new ElementoRankingTvPublicoDto
                    {
                        Posicion = elemento.Posicion,
                        GalponId = elemento.GalponId,
                        NombreGalpon = SanearTexto(elemento.NombreGalpon, LongitudMaximaNombre),
                        NombreDuenio = SanearTexto(elemento.NombreDuenio, LongitudMaximaNombre),
                        Ciudad = SanearTexto(elemento.Ciudad, LongitudMaximaCorta),
                        Pais = SanearTexto(elemento.Pais, LongitudMaximaCorta),
                        FotoUrl = SanearFoto(elemento.FotoUrl),
                        PeleasDisputadas = Math.Max(0, elemento.PeleasDisputadas),
                        PeleasGanadas = Math.Max(0, elemento.PeleasGanadas),
                        PeleasEmpatadas = Math.Max(0, elemento.PeleasEmpatadas),
                        PeleasPerdidas = Math.Max(0, elemento.PeleasPerdidas),
                        PuntosTotales = elemento.PuntosTotales,
                        TiempoTotalVictoriaSegundos = Math.Max(0, elemento.TiempoTotalVictoriaSegundos),
                        TiempoTotalVictoriaFormateado = SanearTexto(elemento.TiempoTotalVictoriaFormateado, 12),
                        EsEmpateTecnico = elemento.EmpateTecnico
                    })
                    .ToList(),
                PeleaMasRapida = peleaMasRapidaSaneada,
                TotalPeleasTorneo = totalOficiales,
                TotalPeleasFinalizadas = oficialesConcluidas,
                TotalPeleasOficiales = totalOficiales,
                PeleasOficialesConcluidas = oficialesConcluidas
            };
        }

        private static VentanaApuestasTvPublicaDto? ConvertirVentanaApuestas(VentanaApuestasEstadoDto? ventana)
        {
            if (ventana is null)
            {
                return null;
            }

            var segundosRestantes = 0;
            var estadoEfectivo = ventana.Estado;
            var enCuentaRegresiva = false;
            var sinLimiteTiempo = false;

            if (ventana.Estado == EstadoVentanaApuestas.CuentaRegresivaCierre
                || (ventana.Estado == EstadoVentanaApuestas.Abierta && ventana.FechaFinProgramadaUtc.HasValue))
            {
                if (ventana.FechaFinProgramadaUtc.HasValue)
                {
                    var diff = (int)Math.Ceiling((ventana.FechaFinProgramadaUtc.Value - DateTimeOffset.UtcNow).TotalSeconds);
                    if (diff <= 0)
                    {
                        estadoEfectivo = EstadoVentanaApuestas.CerradaPorTiempo;
                        segundosRestantes = 0;
                    }
                    else
                    {
                        segundosRestantes = diff;
                        enCuentaRegresiva = true;
                    }
                }
                else
                {
                    estadoEfectivo = EstadoVentanaApuestas.CerradaPorTiempo;
                }
            }
            else if (ventana.Estado == EstadoVentanaApuestas.Abierta)
            {
                sinLimiteTiempo = true;
            }

            var abierta = estadoEfectivo == EstadoVentanaApuestas.Abierta
                || estadoEfectivo == EstadoVentanaApuestas.CuentaRegresivaCierre;
            var etiquetaPelea = ventana.NumeroPelea.HasValue
                ? $"Pelea #{ventana.NumeroPelea.Value}"
                : "Próxima pelea";

            var mensaje = enCuentaRegresiva
                ? $"Cierre de apuestas en curso para {etiquetaPelea}"
                : abierta
                    ? $"Apuestas abiertas para {etiquetaPelea} · Sin límite hasta llamado del juez"
                    : $"Apuestas cerradas para {etiquetaPelea}";

            return new VentanaApuestasTvPublicaDto
            {
                Estado = estadoEfectivo,
                EstadoEtiqueta = ReglasElegibilidadGallo.ObtenerEtiquetaEstadoVentana(estadoEfectivo),
                PeleaId = ventana.PeleaId,
                NumeroPelea = ventana.NumeroPelea,
                NombreGalponRoja = string.IsNullOrWhiteSpace(ventana.NombreGalponRoja)
                    ? null
                    : SanearTexto(ventana.NombreGalponRoja, LongitudMaximaNombre),
                NombreGalponAzul = string.IsNullOrWhiteSpace(ventana.NombreGalponAzul)
                    ? null
                    : SanearTexto(ventana.NombreGalponAzul, LongitudMaximaNombre),
                DuracionSegundos = Math.Clamp(ventana.DuracionSegundos, 0, 3600),
                FechaInicioUtc = ventana.FechaInicioUtc,
                FechaFinProgramadaUtc = ventana.FechaFinProgramadaUtc,
                SegundosRestantes = Math.Max(0, segundosRestantes),
                EnCuentaRegresiva = enCuentaRegresiva,
                SinLimiteTiempo = sinLimiteTiempo,
                PagosBloqueados = abierta && enCuentaRegresiva,
                MensajeEstado = SanearTexto(mensaje, 220)
            };
        }

        private static PeleaTvPublicaDto? ConvertirPelea(PeleaCombate? pelea)
        {
            if (pelea is null)
            {
                return null;
            }

            return new PeleaTvPublicaDto
            {
                Id = pelea.Id,
                NumeroPelea = pelea.NumeroPelea,
                Estado = pelea.Estado,
                TipoPelea = pelea.TipoPelea,
                Resultado = pelea.Resultado,
                MotivoFin = pelea.MotivoFin,
                DuracionSegundos = Math.Max(0, pelea.DuracionSegundos),
                SinLimiteTiempo = pelea.SinLimiteTiempo,
                TiempoLimitePersonalizadoSegundos = pelea.TiempoLimitePersonalizadoSegundos,
                FechaFinalizacion = pelea.FechaFinalizacion,
                MontoApuestaPactadaSoles = pelea.TipoPelea == TipoPelea.PactadaLibre
                    ? pelea.MontoApuestaPactadaSoles
                    : null,
                GalloRojo = ConvertirGallo(pelea.GalloRojo),
                GalloAzul = ConvertirGallo(pelea.GalloAzul)
            };
        }

        private static GalloTvPublicoDto? ConvertirGallo(GalloCombate? gallo)
        {
            if (gallo is null)
            {
                return null;
            }

            var galpon = gallo.Galpon;
            return new GalloTvPublicoDto
            {
                NumeroAnillo = SanearTexto(gallo.NumeroAnillo, LongitudMaximaCorta),
                CasillaJaula = SanearTexto(gallo.CasillaJaula, 20),
                PesoGramos = gallo.PesoGramos,
                ColorPluma = SanearTexto(gallo.ColorPluma, LongitudMaximaCorta),
                TipoArma = SanearTexto(gallo.TipoArma, LongitudMaximaCorta),
                Galpon = galpon is null
                    ? null
                    : new GalponTvPublicaDto
                    {
                        NombreGalpon = SanearTexto(galpon.NombreGalpon, LongitudMaximaNombre),
                        NombreDuenio = SanearTexto(galpon.NombreDuenio, LongitudMaximaNombre),
                        Ciudad = SanearTexto(galpon.Ciudad, LongitudMaximaCorta),
                        Pais = SanearTexto(galpon.Pais, LongitudMaximaCorta),
                        FotoUrl = SanearFoto(galpon.FotoUrl)
                    }
            };
        }

        private static string? SanearFoto(string? fotoUrl)
        {
            if (string.IsNullOrWhiteSpace(fotoUrl))
            {
                return null;
            }

            var limpia = fotoUrl.Trim();
            return PatronFotoSegura().IsMatch(limpia) ? limpia : null;
        }

        /// <summary>
        /// Elimina caracteres de control e invisibles de formato y limita la longitud.
        /// React escapa el resto al renderizar como texto.
        /// </summary>
        public static string SanearTexto(string? texto, int longitudMaxima)
        {
            if (string.IsNullOrWhiteSpace(texto))
            {
                return string.Empty;
            }

            var constructor = new StringBuilder(Math.Min(texto.Length, longitudMaxima));
            foreach (var caracter in texto.Normalize(NormalizationForm.FormC))
            {
                var categoria = char.GetUnicodeCategory(caracter);
                if (char.IsControl(caracter)
                    || categoria == System.Globalization.UnicodeCategory.Format
                    || categoria == System.Globalization.UnicodeCategory.LineSeparator
                    || categoria == System.Globalization.UnicodeCategory.ParagraphSeparator)
                {
                    continue;
                }

                constructor.Append(caracter);
                if (constructor.Length >= longitudMaxima)
                {
                    break;
                }
            }

            return constructor.ToString().Trim();
        }
    }
}
