using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace SilogisApi.Models
{
    /// <summary>
    /// Genera y valida el código público irrepetible de cada evento. Este código identifica
    /// la pantalla TV pública y su QR; nunca se reutiliza entre eventos ni empresas.
    /// </summary>
    public static partial class CodigoPublicoEvento
    {
        public const string Prefijo = "ev_";
        public const int CantidadBytesAleatorios = 8;
        public const int LongitudTotal = 19; // "ev_" + 16 caracteres hexadecimales

        // \z evita que un salto de línea final burle la validación (a diferencia de $).
        [GeneratedRegex("^ev_[0-9a-f]{16}\\z", RegexOptions.CultureInvariant)]
        private static partial Regex PatronCodigoValido();

        /// <summary>
        /// Genera un código con 64 bits de entropía criptográfica (no adivinable).
        /// </summary>
        public static string Generar()
        {
            var bytes = RandomNumberGenerator.GetBytes(CantidadBytesAleatorios);
            return Prefijo + Convert.ToHexString(bytes).ToLowerInvariant();
        }

        /// <summary>
        /// Lista blanca estricta: solo acepta el formato exacto ev_ + 16 hexadecimales en minúscula.
        /// </summary>
        public static bool EsValido(string? codigo)
        {
            return codigo is { Length: LongitudTotal } && PatronCodigoValido().IsMatch(codigo);
        }
    }

    /// <summary>
    /// Proyección mínima usada al regenerar códigos públicos con formato antiguo.
    /// </summary>
    public sealed class RegistroCodigoPublicoEvento
    {
        public int Id { get; set; }

        public string? CodigoPublico { get; set; }
    }
}
