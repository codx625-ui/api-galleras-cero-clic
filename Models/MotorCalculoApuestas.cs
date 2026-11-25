using System.Globalization;
using System.Text;

namespace SilogisApi.Models
{
    public sealed class ResultadoLiquidacionCalculada
    {
        public string MensajeResultado { get; init; } = string.Empty;
        public decimal TotalEmparejadoSoles { get; init; }
        public decimal PozoCasadoTotalSoles { get; init; }
        public decimal ComisionRetenidaSoles { get; init; }
        public decimal TotalPremiosSoles { get; init; }
        public decimal TotalDevolucionesSoles { get; init; }
        public List<AporteApuesta> AportesLiquidados { get; init; } = new();
    }

    public sealed class TotalesPeleaCalculados
    {
        public decimal TotalAportadoRojoSoles { get; init; }
        public decimal TotalAportadoAzulSoles { get; init; }
        public decimal TotalEmparejadoSoles { get; init; }
        public decimal PozoCasadoTotalSoles { get; init; }
        public decimal PendienteRojoSoles { get; init; }
        public decimal PendienteAzulSoles { get; init; }
        public decimal ComisionEstimadaSoles { get; init; }
        public decimal ComisionRetenidaSoles { get; init; }
        public decimal TotalPremiosPagadosSoles { get; init; }
        public decimal TotalDevolucionesSoles { get; init; }
        public int CantidadAportesVigentes { get; init; }
        public int CantidadAportesAnulados { get; init; }
        public int CantidadPendientesEntrega { get; init; }
        public bool EstaFinalizada { get; init; }
        public bool EstaLiquidada { get; init; }
        public bool EsPeleaSinSuelta { get; init; }
    }

    public static class MotorCalculoApuestas
    {
        private static readonly TimeZoneInfo ZonaLima = ObtenerZonaLima();

        private static TimeZoneInfo ObtenerZonaLima()
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById("America/Lima");
            }
            catch (TimeZoneNotFoundException)
            {
                try
                {
                    return TimeZoneInfo.FindSystemTimeZoneById("SA Pacific Standard Time");
                }
                catch
                {
                    return TimeZoneInfo.CreateCustomTimeZone(
                        "America/Lima",
                        TimeSpan.FromHours(-5),
                        "Hora estándar de Perú",
                        "Hora estándar de Perú");
                }
            }
        }

        public static string FormatearHoraLima(DateTimeOffset fecha)
        {
            var local = TimeZoneInfo.ConvertTime(fecha, ZonaLima);
            return local.ToString("dd/MM/yyyy HH:mm");
        }

        public static string ObtenerEtiquetaEstadoAporte(EstadoAporteApuesta estado)
            => estado switch
            {
                EstadoAporteApuesta.Pendiente => "En espera",
                EstadoAporteApuesta.EmparejadoParcial => "Calzado parcial",
                EstadoAporteApuesta.EmparejadoTotal => "Calzado total",
                EstadoAporteApuesta.Reembolsado => "Reembolsado",
                EstadoAporteApuesta.Liquidado => "Liquidado",
                EstadoAporteApuesta.Cancelado => "Cancelado",
                _ => estado.ToString()
            };

        public static string ObtenerEtiquetaEstadoEmparejamiento(EstadoEmparejamientoApuesta estado)
            => estado switch
            {
                EstadoEmparejamientoApuesta.Vigente => "Vigente",
                EstadoEmparejamientoApuesta.Liquidado => "Liquidado",
                EstadoEmparejamientoApuesta.Anulado => "Anulado",
                _ => estado.ToString()
            };

        public static string ObtenerEtiquetaModalidadApuesta(ModalidadApuesta modalidad)
            => modalidad switch
            {
                ModalidadApuesta.BolsaFifo => "Bolsa P2P",
                ModalidadApuesta.PactoDirecto => "Pacto 1 vs 1",
                ModalidadApuesta.PactoGrupal => "Pacto grupal",
                _ => modalidad.ToString()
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

        public static string ObtenerEtiquetaEstadoPelea(EstadoPelea estado)
            => estado switch
            {
                EstadoPelea.Programada => "Programada",
                EstadoPelea.EnRuedo => "En ruedo",
                EstadoPelea.Pausada => "Pausada",
                EstadoPelea.Finalizada => "Finalizada",
                EstadoPelea.Descalificada => "Descalificada",
                _ => estado.ToString()
            };

        public static string ObtenerEtiquetaResultadoPelea(ResultadoPelea resultado)
            => resultado switch
            {
                ResultadoPelea.Pendiente => "Pendiente",
                ResultadoPelea.VictoriaRoja => "Victoria Roja",
                ResultadoPelea.VictoriaAzul => "Victoria Azul",
                ResultadoPelea.Tablas => "Tablas (Empate)",
                ResultadoPelea.DescalificacionRoja => "Descalificación Roja",
                ResultadoPelea.DescalificacionAzul => "Descalificación Azul",
                ResultadoPelea.DobleDescalificacion => "Doble descalificación",
                _ => resultado.ToString()
            };

        public static string? ValidarContactoPeruano(string? documento, string? telefono)
        {
            if (!string.IsNullOrEmpty(documento) &&
                (documento.Length != 8 || !documento.All(char.IsAsciiDigit)))
            {
                return "El DNI peruano debe tener exactamente 8 dígitos.";
            }

            if (!string.IsNullOrEmpty(telefono) &&
                (telefono.Length != 9 || telefono[0] != '9' || !telefono.All(char.IsAsciiDigit)))
            {
                return "El celular peruano debe tener 9 dígitos y empezar con 9.";
            }

            return null;
        }

        public static string NormalizarIdentidadNombre(string? nombre)
        {
            if (string.IsNullOrWhiteSpace(nombre))
            {
                return string.Empty;
            }

            var descompuesto = nombre.Trim().Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(descompuesto.Length);
            var espacioPrevio = false;

            foreach (var caracter in descompuesto)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(caracter) == UnicodeCategory.NonSpacingMark)
                {
                    continue;
                }

                if (char.IsWhiteSpace(caracter))
                {
                    if (!espacioPrevio && sb.Length > 0)
                    {
                        sb.Append(' ');
                        espacioPrevio = true;
                    }
                }
                else
                {
                    sb.Append(char.ToLowerInvariant(caracter));
                    espacioPrevio = false;
                }
            }

            return sb.ToString().Trim().Normalize(NormalizationForm.FormC);
        }

        /// <summary>
        /// Determina si dos registros corresponden a la misma persona para prevenir autocalce.
        /// Si ambos informan DNI, prima el DNI (permite homónimos con DNI diferente).
        /// </summary>
        public static bool EsMismaPersona(
            string? nombreA,
            string? documentoA,
            string? nombreB,
            string? documentoB)
        {
            var dniA = string.IsNullOrWhiteSpace(documentoA) ? null : documentoA.Trim();
            var dniB = string.IsNullOrWhiteSpace(documentoB) ? null : documentoB.Trim();

            if (dniA is not null && dniB is not null)
            {
                return string.Equals(dniA, dniB, StringComparison.Ordinal);
            }

            var nomA = NormalizarIdentidadNombre(nombreA);
            var nomB = NormalizarIdentidadNombre(nombreB);

            return nomA.Length > 0 && string.Equals(nomA, nomB, StringComparison.Ordinal);
        }

        public static decimal ObtenerMontoRojoCalce(EmparejamientoApuesta emparejamiento)
            => emparejamiento.MontoRojoSoles > 0m
                ? emparejamiento.MontoRojoSoles
                : emparejamiento.MontoEmparejadoSoles;

        public static decimal ObtenerMontoAzulCalce(EmparejamientoApuesta emparejamiento)
            => emparejamiento.MontoAzulSoles > 0m
                ? emparejamiento.MontoAzulSoles
                : emparejamiento.MontoEmparejadoSoles;

        public static decimal ObtenerPozoCalce(EmparejamientoApuesta emparejamiento)
            => ObtenerMontoRojoCalce(emparejamiento) + ObtenerMontoAzulCalce(emparejamiento);

        /// <summary>
        /// Identifica si una pelea cerró antes de iniciar el reloj (W.O. o abandono previo en 00:00).
        /// En ese escenario las apuestas anticipadas se devuelven al 100% sin comisión.
        /// </summary>
        public static bool EsPeleaSinSuelta(PeleaCombate pelea)
        {
            return (pelea.Estado == EstadoPelea.Finalizada || pelea.Estado == EstadoPelea.Descalificada)
                && pelea.DuracionSegundos == 0
                && !pelea.FechaInicio.HasValue
                && (pelea.MotivoFin == MotivoFinalizacionPelea.Abandono
                    || pelea.MotivoFin == MotivoFinalizacionPelea.Descalificacion);
        }

        public static decimal CalcularRemanenteSinCalce(AporteApuesta aporte)
        {
            if (aporte.Estado != EstadoAporteApuesta.Pendiente
                && aporte.Estado != EstadoAporteApuesta.EmparejadoParcial)
            {
                return 0m;
            }

            return Math.Max(
                0m,
                (aporte.MontoAportadoSoles - aporte.MontoEmparejadoSoles)
                - aporte.MontoReembolsoAnticipadoEntregadoSoles);
        }

        public static decimal CalcularPendienteEntrega(AporteApuesta aporte)
        {
            if (aporte.Entregado)
            {
                return 0m;
            }

            if (aporte.Estado != EstadoAporteApuesta.Liquidado
                && aporte.Estado != EstadoAporteApuesta.Reembolsado)
            {
                return 0m;
            }

            return Math.Max(
                0m,
                (aporte.MontoPremioPagadoSoles + aporte.MontoReembolsadoSoles)
                - aporte.MontoReembolsoAnticipadoEntregadoSoles);
        }

        public static List<EmparejamientoApuesta> EjecutarCalceFifo(
            AporteApuesta nuevoAporte,
            IEnumerable<AporteApuesta> aportesContrariosOrdenados,
            DateTimeOffset ahora,
            int? aporteContrapartePreferidoId = null,
            bool soloContraAporteElegido = false)
        {
            var creados = new List<EmparejamientoApuesta>();
            var saldoPorEmparejar = nuevoAporte.MontoAportadoSoles - nuevoAporte.MontoEmparejadoSoles;

            IEnumerable<AporteApuesta> secuenciaContrarios = aportesContrariosOrdenados;
            if (aporteContrapartePreferidoId.HasValue)
            {
                var lista = aportesContrariosOrdenados.ToList();
                var preferido = lista.FirstOrDefault(a => a.Id == aporteContrapartePreferidoId.Value);
                if (soloContraAporteElegido)
                {
                    secuenciaContrarios = preferido is not null
                        ? new[] { preferido }
                        : Array.Empty<AporteApuesta>();
                }
                else if (preferido is not null)
                {
                    secuenciaContrarios = new[] { preferido }
                        .Concat(lista.Where(a => a.Id != preferido.Id));
                }
            }

            foreach (var contrario in secuenciaContrarios)
            {
                if (saldoPorEmparejar <= 0m)
                {
                    break;
                }

                if (contrario.Lado == nuevoAporte.Lado
                    || (contrario.Estado != EstadoAporteApuesta.Pendiente
                        && contrario.Estado != EstadoAporteApuesta.EmparejadoParcial))
                {
                    continue;
                }

                // Evita que una misma persona quede emparejada contra sí misma.
                if (EsMismaPersona(
                    nuevoAporte.NombreApostador,
                    nuevoAporte.DocumentoIdentidad,
                    contrario.NombreApostador,
                    contrario.DocumentoIdentidad))
                {
                    continue;
                }

                var disponibleContrario = contrario.MontoAportadoSoles - contrario.MontoEmparejadoSoles;
                if (disponibleContrario <= 0m)
                {
                    continue;
                }

                var montoCalce = decimal.Round(Math.Min(saldoPorEmparejar, disponibleContrario), 2);
                if (montoCalce <= 0m)
                {
                    continue;
                }

                var emparejamiento = new EmparejamientoApuesta
                {
                    EventoId = nuevoAporte.EventoId,
                    PeleaId = nuevoAporte.PeleaId,
                    Modalidad = ModalidadApuesta.BolsaFifo,
                    AporteRojoId = nuevoAporte.Lado == LadoApuesta.Rojo ? nuevoAporte.Id : contrario.Id,
                    AporteAzulId = nuevoAporte.Lado == LadoApuesta.Rojo ? contrario.Id : nuevoAporte.Id,
                    MontoEmparejadoSoles = montoCalce,
                    MontoRojoSoles = montoCalce,
                    MontoAzulSoles = montoCalce,
                    FechaEmparejamiento = ahora,
                    Estado = EstadoEmparejamientoApuesta.Vigente,
                    MontoComisionSoles = 0m
                };

                creados.Add(emparejamiento);

                nuevoAporte.MontoEmparejadoSoles += montoCalce;
                contrario.MontoEmparejadoSoles += montoCalce;

                contrario.Estado = contrario.MontoEmparejadoSoles >= contrario.MontoAportadoSoles
                    ? EstadoAporteApuesta.EmparejadoTotal
                    : EstadoAporteApuesta.EmparejadoParcial;

                saldoPorEmparejar -= montoCalce;
            }

            nuevoAporte.Estado = nuevoAporte.MontoEmparejadoSoles >= nuevoAporte.MontoAportadoSoles
                ? EstadoAporteApuesta.EmparejadoTotal
                : nuevoAporte.MontoEmparejadoSoles > 0m
                    ? EstadoAporteApuesta.EmparejadoParcial
                    : EstadoAporteApuesta.Pendiente;

            return creados;
        }

        public static EmparejamientoApuesta EjecutarCalcePactoDirecto(
            AporteApuesta aporteRojo,
            AporteApuesta aporteAzul,
            int pactoApuestaId,
            DateTimeOffset ahora)
        {
            if (aporteRojo.Lado != LadoApuesta.Rojo || aporteAzul.Lado != LadoApuesta.Azul)
            {
                throw new InvalidOperationException(
                    "Un pacto directo requiere un apostador en la esquina Roja y otro en la esquina Azul.");
            }

            if (EsMismaPersona(
                aporteRojo.NombreApostador,
                aporteRojo.DocumentoIdentidad,
                aporteAzul.NombreApostador,
                aporteAzul.DocumentoIdentidad))
            {
                throw new InvalidOperationException(
                    "Un mismo apostador no puede apostar contra sí mismo en la esquina Roja y Azul.");
            }

            var montoRojo = decimal.Round(aporteRojo.MontoAportadoSoles, 2);
            var montoAzul = decimal.Round(aporteAzul.MontoAportadoSoles, 2);
            if (montoRojo <= 0m || montoAzul <= 0m)
            {
                throw new InvalidOperationException("Los montos de ambas esquinas deben ser mayores a cero.");
            }

            var montoPromedio = decimal.Round((montoRojo + montoAzul) / 2m, 2);

            aporteRojo.PactoApuestaId = pactoApuestaId;
            aporteRojo.ModalidadRegistro = ModalidadApuesta.PactoDirecto;
            aporteRojo.MontoEmparejadoSoles = montoRojo;
            aporteRojo.Estado = EstadoAporteApuesta.EmparejadoTotal;

            aporteAzul.PactoApuestaId = pactoApuestaId;
            aporteAzul.ModalidadRegistro = ModalidadApuesta.PactoDirecto;
            aporteAzul.MontoEmparejadoSoles = montoAzul;
            aporteAzul.Estado = EstadoAporteApuesta.EmparejadoTotal;

            return new EmparejamientoApuesta
            {
                EventoId = aporteRojo.EventoId,
                PeleaId = aporteRojo.PeleaId,
                PactoApuestaId = pactoApuestaId,
                Modalidad = ModalidadApuesta.PactoDirecto,
                AporteRojoId = aporteRojo.Id,
                AporteAzulId = aporteAzul.Id,
                MontoEmparejadoSoles = montoPromedio,
                MontoRojoSoles = montoRojo,
                MontoAzulSoles = montoAzul,
                FechaEmparejamiento = ahora,
                Estado = EstadoEmparejamientoApuesta.Vigente,
                MontoComisionSoles = 0m
            };
        }

        public static List<EmparejamientoApuesta> EjecutarCalcePactoGrupal(
            IReadOnlyList<AporteApuesta> aportesRojos,
            IReadOnlyList<AporteApuesta> aportesAzules,
            int pactoApuestaId,
            DateTimeOffset ahora)
        {
            if (aportesRojos.Count == 0 || aportesAzules.Count == 0)
            {
                throw new InvalidOperationException(
                    "Un pacto grupal requiere al menos un apostador en la esquina Roja y al menos uno en la esquina Azul.");
            }

            foreach (var rojo in aportesRojos)
            {
                if (rojo.Lado != LadoApuesta.Rojo)
                {
                    throw new InvalidOperationException("Todos los participantes del bloque Rojo deben apostar al Rojo.");
                }

                foreach (var azul in aportesAzules)
                {
                    if (azul.Lado != LadoApuesta.Azul)
                    {
                        throw new InvalidOperationException("Todos los participantes del bloque Azul deben apostar al Azul.");
                    }

                    if (EsMismaPersona(
                        rojo.NombreApostador,
                        rojo.DocumentoIdentidad,
                        azul.NombreApostador,
                        azul.DocumentoIdentidad))
                    {
                        throw new InvalidOperationException(
                            $"El apostador '{rojo.NombreApostador}' no puede figurar simultáneamente en la esquina Roja y Azul del mismo pacto.");
                    }
                }
            }

            var totalRojo = decimal.Round(aportesRojos.Sum(a => a.MontoAportadoSoles), 2);
            var totalAzul = decimal.Round(aportesAzules.Sum(a => a.MontoAportadoSoles), 2);
            if (totalRojo <= 0m || totalRojo != totalAzul)
            {
                throw new InvalidOperationException(
                    $"El pacto grupal debe cuadrar exactamente entre esquinas (Rojo: S/ {totalRojo:0.00} vs Azul: S/ {totalAzul:0.00}).");
            }

            var saldosRojo = aportesRojos.Select(a => decimal.Round(a.MontoAportadoSoles, 2)).ToArray();
            var saldosAzul = aportesAzules.Select(a => decimal.Round(a.MontoAportadoSoles, 2)).ToArray();

            var creados = new List<EmparejamientoApuesta>();
            var i = 0;
            var j = 0;

            while (i < aportesRojos.Count && j < aportesAzules.Count)
            {
                var tramo = decimal.Round(Math.Min(saldosRojo[i], saldosAzul[j]), 2);
                if (tramo > 0m)
                {
                    var rojo = aportesRojos[i];
                    var azul = aportesAzules[j];

                    creados.Add(new EmparejamientoApuesta
                    {
                        EventoId = rojo.EventoId,
                        PeleaId = rojo.PeleaId,
                        PactoApuestaId = pactoApuestaId,
                        Modalidad = ModalidadApuesta.PactoGrupal,
                        AporteRojoId = rojo.Id,
                        AporteAzulId = azul.Id,
                        MontoEmparejadoSoles = tramo,
                        MontoRojoSoles = tramo,
                        MontoAzulSoles = tramo,
                        FechaEmparejamiento = ahora,
                        Estado = EstadoEmparejamientoApuesta.Vigente,
                        MontoComisionSoles = 0m
                    });

                    rojo.MontoEmparejadoSoles += tramo;
                    azul.MontoEmparejadoSoles += tramo;
                    saldosRojo[i] -= tramo;
                    saldosAzul[j] -= tramo;
                }

                if (saldosRojo[i] <= 0m) i++;
                if (saldosAzul[j] <= 0m) j++;
            }

            foreach (var aporte in aportesRojos.Concat(aportesAzules))
            {
                aporte.PactoApuestaId = pactoApuestaId;
                aporte.ModalidadRegistro = ModalidadApuesta.PactoGrupal;
                aporte.Estado = EstadoAporteApuesta.EmparejadoTotal;
            }

            return creados;
        }

        public static void AnularPacto(
            PactoApuesta pacto,
            PeleaCombate pelea,
            IReadOnlyCollection<AporteApuesta> aportesDelPacto,
            IReadOnlyCollection<EmparejamientoApuesta> emparejamientosDelPacto,
            string nombreUsuario,
            string motivo,
            DateTimeOffset ahora)
        {
            if (pelea.Estado != EstadoPelea.Programada)
            {
                throw new InvalidOperationException(
                    "Solo se puede anular un pacto mientras la pelea aún está Programada (antes de iniciar el reloj).");
            }

            if (pacto.Estado == EstadoPactoApuesta.Anulado)
            {
                throw new InvalidOperationException("El pacto ya se encuentra anulado.");
            }

            if (pacto.Estado != EstadoPactoApuesta.Vigente)
            {
                throw new InvalidOperationException("Solo se pueden anular pactos vigentes.");
            }

            var motivoLimpio = string.IsNullOrWhiteSpace(motivo)
                ? "Anulación por mutuo acuerdo antes de la suelta"
                : motivo.Trim();

            pacto.Estado = EstadoPactoApuesta.Anulado;
            pacto.FechaAnulacion = ahora;
            pacto.UsuarioAnulacion = nombreUsuario;
            pacto.MotivoAnulacion = motivoLimpio;

            foreach (var emp in emparejamientosDelPacto)
            {
                emp.Estado = EstadoEmparejamientoApuesta.Anulado;
                emp.MontoComisionSoles = 0m;
            }

            var marca = $"[PACTO {pacto.CodigoPacto} ANULADO POR: {nombreUsuario} - {FormatearHoraLima(ahora)}] Motivo: {motivoLimpio}";
            foreach (var aporte in aportesDelPacto)
            {
                aporte.Estado = EstadoAporteApuesta.Cancelado;
                aporte.MontoEmparejadoSoles = 0m;
                aporte.Notas = string.IsNullOrWhiteSpace(aporte.Notas) ? marca : $"{aporte.Notas} | {marca}";
            }
        }

        public static decimal AplicarReembolsoAnticipado(
            AporteApuesta aporte,
            PeleaCombate pelea,
            string nombreUsuario,
            DateTimeOffset ahora)
        {
            if (pelea.Estado != EstadoPelea.EnRuedo && pelea.Estado != EstadoPelea.Pausada)
            {
                throw new InvalidOperationException(
                    "El reembolso anticipado de saldos sin calce solo está habilitado mientras la pelea está en ruedo o pausada.");
            }

            if (aporte.Estado != EstadoAporteApuesta.Pendiente
                && aporte.Estado != EstadoAporteApuesta.EmparejadoParcial)
            {
                throw new InvalidOperationException(
                    "Este aporte no tiene un saldo en espera disponible para devolución anticipada.");
            }

            var remanente = CalcularRemanenteSinCalce(aporte);
            if (remanente <= 0m)
            {
                throw new InvalidOperationException(
                    "El aporte no presenta saldo sin calce pendiente de devolución.");
            }

            aporte.MontoReembolsoAnticipadoEntregadoSoles += remanente;
            aporte.MontoReembolsadoSoles += remanente;
            aporte.FechaReembolsoAnticipado = ahora;
            aporte.UsuarioReembolsoAnticipado = nombreUsuario;

            if (aporte.MontoEmparejadoSoles == 0m)
            {
                aporte.Estado = EstadoAporteApuesta.Reembolsado;
                aporte.FechaLiquidacion = ahora;
                aporte.Entregado = true;
                aporte.FechaEntrega = ahora;
                aporte.UsuarioEntrega = nombreUsuario;
            }

            var marca = $"[REEMBOLSO ANTICIPADO POR: {nombreUsuario} - {FormatearHoraLima(ahora)}] S/ {remanente:0.00}";
            aporte.Notas = string.IsNullOrWhiteSpace(aporte.Notas) ? marca : $"{aporte.Notas} | {marca}";

            return remanente;
        }

        public static bool EstaPeleaYaLiquidada(
            IReadOnlyCollection<AporteApuesta> aportes,
            IReadOnlyCollection<EmparejamientoApuesta> emparejamientos)
        {
            var aportesVigentes = aportes.Where(a => a.Estado != EstadoAporteApuesta.Cancelado).ToList();
            if (aportesVigentes.Count == 0)
            {
                return false;
            }

            return aportesVigentes.All(a =>
                    a.Estado == EstadoAporteApuesta.Liquidado
                    || a.Estado == EstadoAporteApuesta.Reembolsado)
                && emparejamientos.All(e => e.Estado != EstadoEmparejamientoApuesta.Vigente);
        }

        public static ResultadoLiquidacionCalculada LiquidarPelea(
            PeleaCombate pelea,
            EventoGallera evento,
            IReadOnlyCollection<AporteApuesta> aportes,
            IReadOnlyCollection<EmparejamientoApuesta> emparejamientos,
            string nombreUsuarioOperador,
            DateTimeOffset ahora)
        {
            if (pelea.Estado != EstadoPelea.Finalizada && pelea.Estado != EstadoPelea.Descalificada)
            {
                throw new InvalidOperationException(
                    "No se puede liquidar las apuestas: la pelea aún no ha finalizado.");
            }

            if (pelea.Resultado == ResultadoPelea.Pendiente)
            {
                throw new InvalidOperationException(
                    "No se puede liquidar las apuestas: el Juez de Ruedo aún no ha registrado el fallo oficial.");
            }

            var aportesLiquidables = aportes
                .Where(a => a.Estado != EstadoAporteApuesta.Cancelado)
                .ToList();

            if (aportesLiquidables.Count == 0)
            {
                throw new InvalidOperationException("Esta pelea no tiene aportes vigentes para liquidar.");
            }

            if (EstaPeleaYaLiquidada(aportes, emparejamientos))
            {
                throw new InvalidOperationException(
                    "Las apuestas de esta pelea ya han sido liquidadas previamente.");
            }

            var esSinSuelta = EsPeleaSinSuelta(pelea);
            var comisionNormalPct = evento.PorcentajeComisionApuesta;
            var comisionEmpatePct = evento.PorcentajeComisionEmpate;

            var esVictoriaRoja = pelea.Resultado == ResultadoPelea.VictoriaRoja
                || pelea.Resultado == ResultadoPelea.DescalificacionAzul;
            var esVictoriaAzul = pelea.Resultado == ResultadoPelea.VictoriaAzul
                || pelea.Resultado == ResultadoPelea.DescalificacionRoja;
            var esEmpateOAnulada = pelea.Resultado == ResultadoPelea.Tablas
                || pelea.Resultado == ResultadoPelea.DobleDescalificacion;

            if (!esSinSuelta && !esVictoriaRoja && !esVictoriaAzul && !esEmpateOAnulada)
            {
                throw new InvalidOperationException(
                    $"El resultado '{pelea.Resultado}' no es admitido para liquidación automática.");
            }

            var aportesPorId = aportesLiquidables.ToDictionary(a => a.Id);

            if (esSinSuelta)
            {
                foreach (var emp in emparejamientos.Where(e => e.Estado == EstadoEmparejamientoApuesta.Vigente))
                {
                    emp.MontoComisionSoles = 0m;
                    emp.Estado = EstadoEmparejamientoApuesta.Liquidado;
                    emp.FechaLiquidacion = ahora;
                }

                foreach (var aporte in aportesLiquidables)
                {
                    if (aporte.Estado == EstadoAporteApuesta.Reembolsado)
                    {
                        continue;
                    }

                    aporte.MontoComisionCobradaSoles = 0m;
                    aporte.MontoPremioPagadoSoles = 0m;
                    aporte.MontoReembolsadoSoles = aporte.MontoAportadoSoles;
                    aporte.Estado = EstadoAporteApuesta.Reembolsado;
                    aporte.FechaLiquidacion = ahora;

                    if (aporte.MontoReembolsoAnticipadoEntregadoSoles >= aporte.MontoReembolsadoSoles)
                    {
                        aporte.Entregado = true;
                        aporte.FechaEntrega ??= aporte.FechaReembolsoAnticipado ?? ahora;
                        aporte.UsuarioEntrega ??= aporte.UsuarioReembolsoAnticipado ?? nombreUsuarioOperador;
                    }
                }
            }
            else if (esVictoriaRoja || esVictoriaAzul)
            {
                foreach (var emp in emparejamientos.Where(e => e.Estado == EstadoEmparejamientoApuesta.Vigente))
                {
                    var pozoCalce = ObtenerPozoCalce(emp);
                    var comisionCalce = decimal.Round(pozoCalce * (comisionNormalPct / 100m), 2);
                    var premioGanador = pozoCalce - comisionCalce;

                    emp.MontoComisionSoles = comisionCalce;
                    emp.Estado = EstadoEmparejamientoApuesta.Liquidado;
                    emp.FechaLiquidacion = ahora;

                    var idAporteGanador = esVictoriaRoja ? emp.AporteRojoId : emp.AporteAzulId;
                    if (aportesPorId.TryGetValue(idAporteGanador, out var aporteGanador))
                    {
                        aporteGanador.MontoPremioPagadoSoles += premioGanador;
                        aporteGanador.MontoComisionCobradaSoles += comisionCalce;
                    }
                }

                foreach (var aporte in aportesLiquidables)
                {
                    if (aporte.Estado == EstadoAporteApuesta.Reembolsado)
                    {
                        continue;
                    }

                    var remanenteNoEmparejado = Math.Max(0m, aporte.MontoAportadoSoles - aporte.MontoEmparejadoSoles);
                    aporte.MontoReembolsadoSoles = remanenteNoEmparejado;
                    aporte.Estado = aporte.MontoEmparejadoSoles == 0m
                        ? EstadoAporteApuesta.Reembolsado
                        : EstadoAporteApuesta.Liquidado;
                    aporte.FechaLiquidacion = ahora;

                    if (aporte.MontoPremioPagadoSoles == 0m
                        && aporte.MontoReembolsadoSoles > 0m
                        && aporte.MontoReembolsoAnticipadoEntregadoSoles >= aporte.MontoReembolsadoSoles)
                    {
                        aporte.Entregado = true;
                        aporte.FechaEntrega ??= aporte.FechaReembolsoAnticipado ?? ahora;
                        aporte.UsuarioEntrega ??= aporte.UsuarioReembolsoAnticipado ?? nombreUsuarioOperador;
                    }
                }
            }
            else
            {
                var comisionPorAporte = aportesLiquidables.ToDictionary(a => a.Id, _ => 0m);

                foreach (var emp in emparejamientos.Where(e => e.Estado == EstadoEmparejamientoApuesta.Vigente))
                {
                    var comisionLadoRojo = decimal.Round(ObtenerMontoRojoCalce(emp) * (comisionEmpatePct / 100m), 2);
                    var comisionLadoAzul = decimal.Round(ObtenerMontoAzulCalce(emp) * (comisionEmpatePct / 100m), 2);

                    emp.MontoComisionSoles = comisionLadoRojo + comisionLadoAzul;
                    emp.Estado = EstadoEmparejamientoApuesta.Liquidado;
                    emp.FechaLiquidacion = ahora;

                    if (comisionPorAporte.ContainsKey(emp.AporteRojoId))
                    {
                        comisionPorAporte[emp.AporteRojoId] += comisionLadoRojo;
                    }

                    if (comisionPorAporte.ContainsKey(emp.AporteAzulId))
                    {
                        comisionPorAporte[emp.AporteAzulId] += comisionLadoAzul;
                    }
                }

                foreach (var aporte in aportesLiquidables)
                {
                    if (aporte.Estado == EstadoAporteApuesta.Reembolsado)
                    {
                        continue;
                    }

                    var comisionAporte = comisionPorAporte[aporte.Id];
                    var devolucionTotal = Math.Max(0m, aporte.MontoAportadoSoles - comisionAporte);

                    aporte.MontoComisionCobradaSoles = comisionAporte;
                    aporte.MontoReembolsadoSoles = devolucionTotal;
                    aporte.MontoPremioPagadoSoles = 0m;
                    aporte.Estado = aporte.MontoEmparejadoSoles == 0m
                        ? EstadoAporteApuesta.Reembolsado
                        : EstadoAporteApuesta.Liquidado;
                    aporte.FechaLiquidacion = ahora;

                    if (devolucionTotal > 0m
                        && aporte.MontoReembolsoAnticipadoEntregadoSoles >= devolucionTotal)
                    {
                        aporte.Entregado = true;
                        aporte.FechaEntrega ??= aporte.FechaReembolsoAnticipado ?? ahora;
                        aporte.UsuarioEntrega ??= aporte.UsuarioReembolsoAnticipado ?? nombreUsuarioOperador;
                    }
                }
            }

            var pozoCasadoTotal = emparejamientos
                .Where(e => e.Estado != EstadoEmparejamientoApuesta.Anulado)
                .Sum(ObtenerPozoCalce);
            var totalEmparejado = decimal.Round(pozoCasadoTotal / 2m, 2);
            var comisionTotalRetenida = aportesLiquidables.Sum(a => a.MontoComisionCobradaSoles);
            var totalPremiosPagados = aportesLiquidables.Sum(a => a.MontoPremioPagadoSoles);
            var totalDevoluciones = aportesLiquidables.Sum(a => a.MontoReembolsadoSoles);

            var mensajeLiquidacion = esSinSuelta
                ? "Pelea cerrada antes de iniciar la suelta (00:00). Se devolvió el 100% de las apuestas sin aplicar comisión."
                : esEmpateOAnulada
                    ? totalEmparejado > 0m
                        ? $"Pelea terminada en tablas o anulación oficial. Se aplicó la comisión de gestión del {comisionEmpatePct}% sobre cada aporte emparejado y se devolvió el resto, incluido el 100% de los saldos no emparejados."
                        : "Pelea terminada en tablas o anulación oficial. No hubo calces; se devolvió el 100% de los aportes sin aplicar comisión."
                    : totalEmparejado > 0m
                        ? $"Pelea ganada por esquina {(esVictoriaRoja ? "ROJA" : "AZUL")}. Se aplicó la comisión del {comisionNormalPct}% y se calcularon los premios oficiales."
                        : $"Pelea ganada por esquina {(esVictoriaRoja ? "ROJA" : "AZUL")}. No hubo calces; se devolvió el 100% de los aportes sin aplicar comisión.";

            return new ResultadoLiquidacionCalculada
            {
                MensajeResultado = mensajeLiquidacion,
                TotalEmparejadoSoles = totalEmparejado,
                PozoCasadoTotalSoles = pozoCasadoTotal,
                ComisionRetenidaSoles = comisionTotalRetenida,
                TotalPremiosSoles = totalPremiosPagados,
                TotalDevolucionesSoles = totalDevoluciones,
                AportesLiquidados = aportesLiquidables
            };
        }

        public static TotalesPeleaCalculados CalcularTotalesPelea(
            PeleaCombate pelea,
            EventoGallera evento,
            IReadOnlyCollection<AporteApuesta> aportes,
            IReadOnlyCollection<EmparejamientoApuesta> emparejamientos)
        {
            var aportesVigentes = aportes.Where(a => a.Estado != EstadoAporteApuesta.Cancelado).ToList();
            var cantidadAnulados = aportes.Count - aportesVigentes.Count;

            var rojosVigentes = aportesVigentes.Where(a => a.Lado == LadoApuesta.Rojo).ToList();
            var azulesVigentes = aportesVigentes.Where(a => a.Lado == LadoApuesta.Azul).ToList();

            var totalRojo = rojosVigentes.Sum(a => a.MontoAportadoSoles);
            var totalAzul = azulesVigentes.Sum(a => a.MontoAportadoSoles);
            var pozoCasadoTotal = emparejamientos
                .Where(e => e.Estado != EstadoEmparejamientoApuesta.Anulado)
                .Sum(ObtenerPozoCalce);
            var totalEmparejado = decimal.Round(pozoCasadoTotal / 2m, 2);

            var pendienteRojo = rojosVigentes.Sum(CalcularRemanenteSinCalce);
            var pendienteAzul = azulesVigentes.Sum(CalcularRemanenteSinCalce);

            var esSinSuelta = EsPeleaSinSuelta(pelea);
            var esEmpateOAnulada = pelea.Resultado == ResultadoPelea.Tablas
                || pelea.Resultado == ResultadoPelea.DobleDescalificacion;
            var porcentajeEstimado = esEmpateOAnulada
                ? evento.PorcentajeComisionEmpate
                : evento.PorcentajeComisionApuesta;
            var comisionEstimada = esSinSuelta
                ? 0m
                : decimal.Round(pozoCasadoTotal * (porcentajeEstimado / 100m), 2);
            var comisionRetenida = aportesVigentes.Sum(a => a.MontoComisionCobradaSoles);

            var estaFinalizada = pelea.Estado == EstadoPelea.Finalizada
                || pelea.Estado == EstadoPelea.Descalificada;

            var estaLiquidada = EstaPeleaYaLiquidada(aportes, emparejamientos);

            var pendientesEntrega = aportesVigentes.Count(a => CalcularPendienteEntrega(a) > 0m);

            return new TotalesPeleaCalculados
            {
                TotalAportadoRojoSoles = totalRojo,
                TotalAportadoAzulSoles = totalAzul,
                TotalEmparejadoSoles = totalEmparejado,
                PozoCasadoTotalSoles = pozoCasadoTotal,
                PendienteRojoSoles = pendienteRojo,
                PendienteAzulSoles = pendienteAzul,
                ComisionEstimadaSoles = comisionEstimada,
                ComisionRetenidaSoles = comisionRetenida,
                TotalPremiosPagadosSoles = aportesVigentes.Sum(a => a.MontoPremioPagadoSoles),
                TotalDevolucionesSoles = aportesVigentes.Sum(a => a.MontoReembolsadoSoles),
                CantidadAportesVigentes = aportesVigentes.Count,
                CantidadAportesAnulados = cantidadAnulados,
                CantidadPendientesEntrega = pendientesEntrega,
                EstaFinalizada = estaFinalizada,
                EstaLiquidada = estaLiquidada,
                EsPeleaSinSuelta = esSinSuelta
            };
        }

        private static readonly HashSet<string> NombresGenericosTaquilla = new(StringComparer.Ordinal)
        {
            "publico general",
            "publico en general",
            "sin nombre",
            "anonimo",
            "cliente",
            "cliente general",
            "varios",
            "asistente",
            "espectador",
            "taquilla",
            "na",
            "sn",
            "ninguno"
        };

        private static readonly char[] SeparadoresCompradoresTaquilla =
        {
            ',', ';', '/', '|', '\r', '\n'
        };

        public static string? ExtraerDniValido(string? documento)
        {
            if (string.IsNullOrWhiteSpace(documento))
            {
                return null;
            }

            var limpio = documento.Trim();
            return limpio.Length == 8 && limpio.All(char.IsAsciiDigit)
                ? limpio
                : null;
        }

        public static string? ExtraerCelularPeruanoValido(string? telefono)
        {
            if (string.IsNullOrWhiteSpace(telefono))
            {
                return null;
            }

            var digitos = new string(telefono.Where(char.IsAsciiDigit).ToArray());
            if (digitos.Length == 11 && digitos.StartsWith("51", StringComparison.Ordinal))
            {
                digitos = digitos[2..];
            }

            return digitos.Length == 9 && digitos[0] == '9'
                ? digitos
                : null;
        }

        public static List<string> ExtraerNombresCompradoresTaquilla(string? nombreComprador)
        {
            var resultado = new List<string>();
            if (string.IsNullOrWhiteSpace(nombreComprador))
            {
                return resultado;
            }

            var vistos = new HashSet<string>(StringComparer.Ordinal);
            var partes = nombreComprador.Split(
                SeparadoresCompradoresTaquilla,
                StringSplitOptions.RemoveEmptyEntries);

            foreach (var parte in partes)
            {
                var limpio = LimpiarNombrePersona(parte);
                if (string.IsNullOrEmpty(limpio))
                {
                    continue;
                }

                var cantidadLetras = limpio.Count(char.IsLetter);
                if (cantidadLetras < 2)
                {
                    continue;
                }

                var normalizado = NormalizarIdentidadNombre(limpio);
                if (normalizado.Length < 2 || NombresGenericosTaquilla.Contains(normalizado))
                {
                    continue;
                }

                if (vistos.Add(normalizado))
                {
                    resultado.Add(limpio);
                }
            }

            return resultado;
        }

        public static string FormatearZonaEntradaTaquilla(string? tipoEntrada)
        {
            if (string.IsNullOrWhiteSpace(tipoEntrada))
            {
                return "Entrada Taquilla";
            }

            return tipoEntrada.Trim().ToLowerInvariant() switch
            {
                "general" => "Entrada General",
                "estandar" or "estándar" => "Entrada Estándar",
                "balcon" or "balcón" => "Entrada Balcón",
                "adulto" => "Entrada Adulto",
                _ => $"Entrada {tipoEntrada.Trim()}"
            };
        }

        private static string LimpiarNombrePersona(string? texto)
        {
            if (string.IsNullOrWhiteSpace(texto))
            {
                return string.Empty;
            }

            var recortado = texto.Trim(' ', '\t', '-', '.', ',', ';', ':', '•', '*');
            if (string.IsNullOrWhiteSpace(recortado))
            {
                return string.Empty;
            }

            var sb = new StringBuilder(recortado.Length);
            var espacioPrevio = false;
            foreach (var c in recortado)
            {
                if (char.IsWhiteSpace(c))
                {
                    if (!espacioPrevio && sb.Length > 0)
                    {
                        sb.Append(' ');
                        espacioPrevio = true;
                    }
                }
                else
                {
                    sb.Append(c);
                    espacioPrevio = false;
                }
            }

            return sb.ToString().Trim();
        }

        private sealed class AcumuladorPersonaPadron
        {
            public string NombreApostador { get; set; } = string.Empty;
            public string NombreNormalizado { get; init; } = string.Empty;
            public string? DocumentoIdentidad { get; set; }
            public string? Telefono { get; set; }
            public int? GalponId { get; set; }
            public int? VentaTaquillaId { get; set; }
            public bool EsDelEventoActual { get; set; }
            public bool EsDuenioGalpon { get; set; }
            public string? NombreGalpon { get; set; }
            public bool EsTaquilla { get; set; }
            public string? DetalleTaquilla { get; set; }
            public bool EsApostador { get; set; }
            public int CantidadAportes { get; set; }
            public decimal TotalApostadoSoles { get; set; }
            public decimal TotalPendienteEntregaSoles { get; set; }
            public DateTimeOffset UltimoAporte { get; set; }
            public DateTimeOffset UltimaActividad { get; set; }
        }

        /// <summary>
        /// Consolida el padrón de personas sugeridas para apostar combinando apostadores del evento,
        /// dueños de galpones (galpones) y asistentes registrados en taquilla, evitando duplicados.
        /// </summary>
        public static List<ApostadorFrecuenteDto> ConsolidarPadronApostadores(
            IEnumerable<AporteApuesta> aportesEvento,
            IEnumerable<Galpon> galponesEvento,
            IEnumerable<VentaTaquilla> ventasTaquillaEvento,
            IEnumerable<Galpon>? galponesHistoricasEmpresa = null)
        {
            var personas = new List<AcumuladorPersonaPadron>();
            var porDni = new Dictionary<string, AcumuladorPersonaPadron>(StringComparer.Ordinal);
            var porNombre = new Dictionary<string, List<AcumuladorPersonaPadron>>(StringComparer.Ordinal);

            AcumuladorPersonaPadron? obtenerOCrear(
                string? nombreBruto,
                string? documentoBruto,
                string? telefonoBruto,
                DateTimeOffset fechaActividad,
                bool esEventoActual)
            {
                var nombreLimpio = LimpiarNombrePersona(nombreBruto);
                var nombreNorm = NormalizarIdentidadNombre(nombreLimpio);
                if (string.IsNullOrEmpty(nombreNorm))
                {
                    return null;
                }

                var dniValido = ExtraerDniValido(documentoBruto);
                var telefonoValido = ExtraerCelularPeruanoValido(telefonoBruto);
                AcumuladorPersonaPadron? existente = null;

                if (dniValido is not null && porDni.TryGetValue(dniValido, out var encontradoPorDni))
                {
                    existente = encontradoPorDni;
                }
                else if (porNombre.TryGetValue(nombreNorm, out var candidatosNombre))
                {
                    if (dniValido is not null)
                    {
                        existente = candidatosNombre.FirstOrDefault(p => p.DocumentoIdentidad is null);
                    }
                    else
                    {
                        existente = candidatosNombre
                            .OrderByDescending(p => p.EsDelEventoActual)
                            .ThenByDescending(p => p.CantidadAportes)
                            .FirstOrDefault();
                    }
                }

                if (existente is null)
                {
                    existente = new AcumuladorPersonaPadron
                    {
                        NombreApostador = nombreLimpio,
                        NombreNormalizado = nombreNorm,
                        DocumentoIdentidad = dniValido,
                        Telefono = telefonoValido,
                        EsDelEventoActual = esEventoActual,
                        UltimaActividad = fechaActividad
                    };

                    personas.Add(existente);
                    if (!porNombre.TryGetValue(nombreNorm, out var lista))
                    {
                        lista = new List<AcumuladorPersonaPadron>();
                        porNombre[nombreNorm] = lista;
                    }
                    lista.Add(existente);

                    if (dniValido is not null)
                    {
                        porDni[dniValido] = existente;
                    }

                    return existente;
                }

                if (esEventoActual)
                {
                    existente.EsDelEventoActual = true;
                }

                if (existente.DocumentoIdentidad is null && dniValido is not null)
                {
                    existente.DocumentoIdentidad = dniValido;
                    porDni[dniValido] = existente;
                }

                if (existente.Telefono is null && telefonoValido is not null)
                {
                    existente.Telefono = telefonoValido;
                }

                if (fechaActividad > existente.UltimaActividad)
                {
                    existente.UltimaActividad = fechaActividad;
                }

                return existente;
            }

            // 1. Apostadores que ya registraron aportes en el evento actual
            foreach (var aporte in aportesEvento
                .Where(a => a.Estado != EstadoAporteApuesta.Cancelado)
                .OrderByDescending(a => a.FechaRegistro))
            {
                var persona = obtenerOCrear(
                    aporte.NombreApostador,
                    aporte.DocumentoIdentidad,
                    aporte.Telefono,
                    aporte.FechaRegistro,
                    esEventoActual: true);

                if (persona is null)
                {
                    continue;
                }

                persona.EsApostador = true;
                persona.GalponId ??= aporte.GalponId;
                persona.VentaTaquillaId ??= aporte.VentaTaquillaId;
                persona.CantidadAportes += 1;
                persona.TotalApostadoSoles += aporte.MontoAportadoSoles;
                persona.TotalPendienteEntregaSoles += CalcularPendienteEntrega(aporte);
                if (aporte.FechaRegistro > persona.UltimoAporte)
                {
                    persona.UltimoAporte = aporte.FechaRegistro;
                }
            }

            // 2. Dueños de galpones / jugadores inscritos en el evento actual
            foreach (var galpon in galponesEvento.OrderByDescending(t => t.FechaRegistro))
            {
                var nombrePersona = !string.IsNullOrWhiteSpace(galpon.NombreDuenio)
                    ? galpon.NombreDuenio
                    : galpon.NombreGalpon;
                var persona = obtenerOCrear(
                    nombrePersona,
                    galpon.DocumentoIdentidad,
                    galpon.Telefono,
                    galpon.FechaRegistro,
                    esEventoActual: true);

                if (persona is null)
                {
                    continue;
                }

                persona.EsDuenioGalpon = true;
                persona.GalponId ??= galpon.Id > 0 ? galpon.Id : null;
                var galponLimpio = LimpiarNombrePersona(galpon.NombreGalpon);
                if (string.IsNullOrWhiteSpace(persona.NombreGalpon) && !string.IsNullOrEmpty(galponLimpio))
                {
                    persona.NombreGalpon = galponLimpio;
                }
            }

            // 3. Asistentes / espectadores registrados como compradores en taquilla del evento actual
            foreach (var venta in ventasTaquillaEvento.OrderByDescending(v => v.FechaVenta))
            {
                var fechaVentaUtc = new DateTimeOffset(
                    DateTime.SpecifyKind(venta.FechaVenta, DateTimeKind.Utc));
                var zona = FormatearZonaEntradaTaquilla(venta.TipoEntrada);
                var nombres = ExtraerNombresCompradoresTaquilla(venta.NombreComprador);

                foreach (var nombreComprador in nombres)
                {
                    var persona = obtenerOCrear(
                        nombreComprador,
                        documentoBruto: null,
                        telefonoBruto: null,
                        fechaActividad: fechaVentaUtc,
                        esEventoActual: true);

                    if (persona is null)
                    {
                        continue;
                    }

                    persona.EsTaquilla = true;
                    persona.VentaTaquillaId ??= venta.Id > 0 ? venta.Id : null;
                    if (string.IsNullOrWhiteSpace(persona.DetalleTaquilla))
                    {
                        persona.DetalleTaquilla = zona;
                    }
                }
            }

            // 4. Dueños de galpones de eventos anteriores del mismo coliseo (menor prioridad)
            if (galponesHistoricasEmpresa is not null)
            {
                foreach (var galpon in galponesHistoricasEmpresa.OrderByDescending(t => t.FechaRegistro))
                {
                    var nombrePersona = !string.IsNullOrWhiteSpace(galpon.NombreDuenio)
                        ? galpon.NombreDuenio
                        : galpon.NombreGalpon;
                    var persona = obtenerOCrear(
                        nombrePersona,
                        galpon.DocumentoIdentidad,
                        galpon.Telefono,
                        galpon.FechaRegistro,
                        esEventoActual: false);

                    if (persona is null)
                    {
                        continue;
                    }

                    persona.EsDuenioGalpon = true;
                    var galponLimpio = LimpiarNombrePersona(galpon.NombreGalpon);
                    if (string.IsNullOrWhiteSpace(persona.NombreGalpon) && !string.IsNullOrEmpty(galponLimpio))
                    {
                        persona.NombreGalpon = galponLimpio;
                    }
                }
            }

            return personas
                .OrderByDescending(p => p.TotalPendienteEntregaSoles > 0m)
                .ThenByDescending(p => p.CantidadAportes > 0)
                .ThenByDescending(p => p.CantidadAportes)
                .ThenByDescending(p => p.EsDelEventoActual)
                .ThenByDescending(p => p.EsDuenioGalpon)
                .ThenByDescending(p => p.UltimaActividad)
                .ThenBy(p => p.NombreApostador, StringComparer.OrdinalIgnoreCase)
                .Select(p =>
                {
                    var origenes = new List<string>(3);
                    if (p.EsDuenioGalpon) origenes.Add("Dueño de galpón");
                    if (p.EsTaquilla) origenes.Add("Taquilla");
                    if (p.EsApostador) origenes.Add("Apostador");

                    var origenPrincipal = p.EsDuenioGalpon
                        ? "Dueño de galpón"
                        : p.EsTaquilla
                            ? "Taquilla"
                            : "Apostador";

                    var detalleOrigen = !string.IsNullOrWhiteSpace(p.NombreGalpon)
                        ? p.NombreGalpon
                        : p.DetalleTaquilla;

                    return new ApostadorFrecuenteDto
                    {
                        NombreApostador = p.NombreApostador,
                        DocumentoIdentidad = p.DocumentoIdentidad,
                        Telefono = p.Telefono,
                        GalponId = p.GalponId,
                        VentaTaquillaId = p.VentaTaquillaId,
                        Origen = origenPrincipal,
                        Origenes = origenes,
                        DetalleOrigen = detalleOrigen,
                        CantidadAportes = p.CantidadAportes,
                        TotalApostadoSoles = p.TotalApostadoSoles,
                        TotalPendienteEntregaSoles = p.TotalPendienteEntregaSoles,
                        UltimoAporte = p.UltimoAporte != default ? p.UltimoAporte : p.UltimaActividad
                    };
                })
                .ToList();
        }
    }
}
