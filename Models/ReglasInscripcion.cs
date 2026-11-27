using System;
using System.Collections.Generic;
using System.Linq;

namespace SilogisApi.Models
{
    /// <summary>
    /// Reglas de dominio centralizadas para inscripción de dueños/galpones y cupo máximo de gallos.
    /// </summary>
    public static class ReglasInscripcion
    {
        public const int MaximoGallosPorPersona = 8;

        public static readonly IReadOnlyList<string> MetodosPagoPermitidos = new[]
        {
            "Efectivo",
            "Yape",
            "Plin",
            "Tarjeta"
        };

        public static string? NormalizarMetodoPagoInscripcion(string? metodoPago)
        {
            if (string.IsNullOrWhiteSpace(metodoPago))
            {
                return null;
            }

            return MetodosPagoPermitidos.FirstOrDefault(item =>
                string.Equals(item, metodoPago.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        public static string? ValidarPagoInscripcion(
            int cantidadGallos,
            int cantidadPagadaActualGalpon,
            int cantidadPagadaActualPersona,
            string? metodoPago,
            string? numeroComprobante,
            string? observaciones,
            int cantidadMinimaRequerida = 1,
            string? documentoIdentidad = null)
        {
            var minimo = Math.Max(1, cantidadMinimaRequerida);
            if (cantidadGallos < minimo)
            {
                return minimo == 1
                    ? "Debe indicar al menos 1 gallo para cobrar la inscripción."
                    : $"Debe cobrar al menos {minimo} gallo(s) para completar el registro.";
            }

            if (cantidadGallos > MaximoGallosPorPersona)
            {
                return $"No se pueden cobrar más de {MaximoGallosPorPersona} gallos por persona.";
            }

            if (cantidadPagadaActualGalpon + cantidadGallos > MaximoGallosPorPersona)
            {
                var restantesGalpon = Math.Max(0, MaximoGallosPorPersona - cantidadPagadaActualGalpon);
                return restantesGalpon == 0
                    ? $"Este galpón ya tiene pagado el máximo de {MaximoGallosPorPersona} gallos."
                    : $"Solo puede pagar {restantesGalpon} gallo(s) adicional(es) para este galpón (máximo {MaximoGallosPorPersona}).";
            }

            if (cantidadPagadaActualPersona + cantidadGallos > MaximoGallosPorPersona)
            {
                var restantesPersona = Math.Max(0, MaximoGallosPorPersona - cantidadPagadaActualPersona);
                var etiquetaDni = string.IsNullOrWhiteSpace(documentoIdentidad)
                    ? "este dueño"
                    : $"el dueño con DNI {documentoIdentidad.Trim()}";
                return restantesPersona == 0
                    ? $"No se pueden registrar más pagos: {etiquetaDni} ya completó el pago máximo de {MaximoGallosPorPersona} gallos."
                    : $"Solo quedan {restantesPersona} gallo(s) disponibles por pagar para {etiquetaDni}.";
            }

            if (NormalizarMetodoPagoInscripcion(metodoPago) is null)
            {
                return "Seleccione un método de pago válido (Efectivo, Yape, Plin o Tarjeta).";
            }

            if (!string.IsNullOrWhiteSpace(numeroComprobante) && numeroComprobante.Trim().Length > 80)
            {
                return "El número de comprobante u operación no puede superar los 80 caracteres.";
            }

            if (!string.IsNullOrWhiteSpace(observaciones) && observaciones.Trim().Length > 300)
            {
                return "Las observaciones del pago no pueden superar los 300 caracteres.";
            }

            return null;
        }

        public static string? ValidarDatosCompletosDuenio(
            string? nombreGalpon,
            string? nombreDuenio,
            string? documentoIdentidad,
            string? telefono,
            string? ciudad)
        {
            if (string.IsNullOrWhiteSpace(nombreGalpon))
            {
                return "El nombre de la galpon o galpón es obligatorio.";
            }

            if (string.IsNullOrWhiteSpace(nombreDuenio))
            {
                return "El nombre completo del dueño es obligatorio.";
            }

            var dni = documentoIdentidad?.Trim();
            if (string.IsNullOrEmpty(dni) || dni.Length != 8 || !dni.All(char.IsAsciiDigit))
            {
                return "El DNI peruano es obligatorio y debe tener exactamente 8 dígitos.";
            }

            var celular = telefono?.Trim();
            if (string.IsNullOrEmpty(celular) || celular.Length != 9 || celular[0] != '9' || !celular.All(char.IsAsciiDigit))
            {
                return "El celular peruano es obligatorio, debe tener 9 dígitos y empezar con 9.";
            }

            if (string.IsNullOrWhiteSpace(ciudad))
            {
                return "La ciudad del dueño es obligatoria.";
            }

            return null;
        }

        public static string? ValidarContactoOpcionalPeruano(string? documento, string? telefono)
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

        public static string? ValidarCupoGallosPersona(
            int cantidadActualGalpon,
            int cantidadActualPersonaEvento,
            int cantidadNueva,
            string? documentoIdentidad = null)
        {
            if (cantidadNueva <= 0)
            {
                return "Debe registrar al menos un gallo.";
            }

            if (cantidadActualGalpon + cantidadNueva > MaximoGallosPorPersona)
            {
                var disponibles = Math.Max(0, MaximoGallosPorPersona - cantidadActualGalpon);
                return disponibles == 0
                    ? $"Esta galpon ya alcanzó el límite máximo de {MaximoGallosPorPersona} gallos."
                    : $"Solo puede registrar {disponibles} gallo(s) adicional(es) para esta galpon (máximo {MaximoGallosPorPersona} por persona).";
            }

            if (cantidadActualPersonaEvento + cantidadNueva > MaximoGallosPorPersona)
            {
                var disponibles = Math.Max(0, MaximoGallosPorPersona - cantidadActualPersonaEvento);
                var etiquetaDni = string.IsNullOrWhiteSpace(documentoIdentidad)
                    ? "este dueño"
                    : $"el dueño con DNI {documentoIdentidad.Trim()}";
                return disponibles == 0
                    ? $"No se pueden registrar más gallos: {etiquetaDni} ya alcanzó el límite máximo de {MaximoGallosPorPersona} gallos en este evento."
                    : $"Solo quedan {disponibles} cupo(s) disponible(s) para {etiquetaDni} (máximo {MaximoGallosPorPersona} gallos por persona).";
            }

            return null;
        }

        public static string? ValidarListaGallosIniciales(IReadOnlyList<PeticionGalloInicialDto>? gallosIniciales)
        {
            if (gallosIniciales is null || gallosIniciales.Count == 0)
            {
                return "Debe registrar los datos completos del dueño y al menos un gallo para inscribir la galpon.";
            }

            if (gallosIniciales.Count > MaximoGallosPorPersona)
            {
                return $"Solo se permite registrar un máximo de {MaximoGallosPorPersona} gallos por persona.";
            }

            var anillosVistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var indice = 0; indice < gallosIniciales.Count; indice++)
            {
                var gallo = gallosIniciales[indice];
                var numeroAnillo = gallo.NumeroAnillo?.Trim().ToUpperInvariant() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(numeroAnillo))
                {
                    return $"El número de anillo es obligatorio en el gallo #{indice + 1}.";
                }

                if (numeroAnillo.Length > 40)
                {
                    return $"El número de anillo '{numeroAnillo}' supera el máximo de 40 caracteres.";
                }

                if (!anillosVistos.Add(numeroAnillo))
                {
                    return $"El número de anillo '{numeroAnillo}' está repetido en la inscripción.";
                }

                if (gallo.PesoGramos <= 0m || gallo.PesoGramos > 10000m)
                {
                    return $"El peso del gallo '{numeroAnillo}' debe ser mayor a 0 y no superar 10,000 gramos.";
                }
            }

            return null;
        }

        public static bool PuedeEliminarInscripcion(RolUsuario rol)
        {
            return rol == RolUsuario.Duenio;
        }
    }
}
