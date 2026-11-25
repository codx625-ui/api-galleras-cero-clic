using System;
using System.Security.Cryptography;
using System.Text;

namespace SilogisApi.Models
{
    public static class UtilidadesFotos
    {
        public const int TamanioMaximoFotoBytes = 2 * 1024 * 1024; // 2 MB

        private static readonly HashSet<string> TiposMimePermitidos = new(StringComparer.OrdinalIgnoreCase)
        {
            "image/jpeg",
            "image/jpg",
            "image/png",
            "image/webp"
        };

        public static string? ValidarFotoUrlEntrada(string? fotoUrl)
        {
            if (string.IsNullOrWhiteSpace(fotoUrl))
            {
                return null;
            }

            var limpia = fotoUrl.Trim();
            if (limpia.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                var decodificada = DecodificarDataUrl(limpia);
                if (decodificada is null)
                {
                    return "La fotografía debe ser una imagen válida en formato JPEG, PNG o WEBP (máximo 2 MB).";
                }
                return null;
            }

            if (limpia.Length > 500 || !Uri.TryCreate(limpia, UriKind.Absolute, out var uri)
                || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            {
                return "La URL de la fotografía no es válida.";
            }

            return null;
        }

        public static string? ResolverUrlFotoLigera(int galponId, string? fotoUrlOriginal)
        {
            if (string.IsNullOrWhiteSpace(fotoUrlOriginal))
            {
                return null;
            }

            var limpia = fotoUrlOriginal.Trim();
            if (!limpia.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
            {
                return limpia;
            }

            // Solo redirigir al endpoint /foto si es una imagen binaria permitida y decodificable (evita 404 con SVG)
            if (DecodificarDataUrl(limpia) is null)
            {
                return null;
            }

            var version = CalcularHuellaCorta(limpia);
            return $"/api/galpones/{galponId}/foto?v={version}";
        }

        public static string CalcularHuellaCorta(string contenido)
        {
            var bytes = Encoding.UTF8.GetBytes(contenido);
            var hash = SHA256.HashData(bytes);
            return Convert.ToHexString(hash.AsSpan(0, 6)).ToLowerInvariant();
        }

        public static (byte[] Datos, string TipoContenido)? DecodificarDataUrl(string? dataUrl)
        {
            if (string.IsNullOrWhiteSpace(dataUrl))
            {
                return null;
            }

            var texto = dataUrl.Trim();
            if (!texto.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var comaIndice = texto.IndexOf(',');
            if (comaIndice <= 0)
            {
                return null;
            }

            var cabecera = texto[5..comaIndice];
            var base64Indice = cabecera.IndexOf(";base64", StringComparison.OrdinalIgnoreCase);
            if (base64Indice <= 0)
            {
                return null;
            }

            var tipoMime = cabecera[..base64Indice].Trim().ToLowerInvariant();
            if (!TiposMimePermitidos.Contains(tipoMime))
            {
                return null;
            }

            var base64 = texto[(comaIndice + 1)..];
            if (base64.Length > (TamanioMaximoFotoBytes * 4 / 3) + 16)
            {
                return null;
            }

            try
            {
                var datos = Convert.FromBase64String(base64);
                if (datos.Length == 0 || datos.Length > TamanioMaximoFotoBytes)
                {
                    return null;
                }

                var mimeNormalizado = tipoMime == "image/jpg" ? "image/jpeg" : tipoMime;
                return (datos, mimeNormalizado);
            }
            catch (FormatException)
            {
                return null;
            }
        }
    }
}
