using System;
using System.Net;
using System.Net.Sockets;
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

            if (limpia.Length > 500
                || !Uri.TryCreate(limpia, UriKind.Absolute, out var uri)
                || uri.Scheme != Uri.UriSchemeHttps
                || EsHostInternoORestringido(uri.Host))
            {
                return "La URL de la fotografía debe usar HTTPS público y no puede apuntar a redes internas.";
            }

            return null;
        }

        private static bool EsHostInternoORestringido(string host)
        {
            if (string.IsNullOrWhiteSpace(host))
            {
                return true;
            }

            var limpio = host.Trim().Trim('[', ']').ToLowerInvariant();
            if (limpio == "localhost"
                || limpio.EndsWith(".localhost", StringComparison.Ordinal)
                || limpio.EndsWith(".local", StringComparison.Ordinal)
                || limpio.EndsWith(".internal", StringComparison.Ordinal))
            {
                return true;
            }

            if (!IPAddress.TryParse(limpio, out var ip))
            {
                return false;
            }

            if (IPAddress.IsLoopback(ip))
            {
                return true;
            }

            if (ip.IsIPv4MappedToIPv6)
            {
                ip = ip.MapToIPv4();
            }

            if (ip.AddressFamily == AddressFamily.InterNetwork)
            {
                var bytes = ip.GetAddressBytes();
                return bytes[0] == 0
                    || bytes[0] == 10
                    || bytes[0] == 127
                    || (bytes[0] == 169 && bytes[1] == 254)
                    || (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31)
                    || (bytes[0] == 192 && bytes[1] == 168)
                    || (bytes[0] == 100 && bytes[1] >= 64 && bytes[1] <= 127);
            }

            if (ip.AddressFamily == AddressFamily.InterNetworkV6)
            {
                return ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast
                    || (ip.GetAddressBytes()[0] & 0xFE) == 0xFC;
            }

            return false;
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
                if (!CoincideFirmaBinariaImagen(datos, mimeNormalizado))
                {
                    return null;
                }

                return (datos, mimeNormalizado);
            }
            catch (FormatException)
            {
                return null;
            }
        }

        private static bool CoincideFirmaBinariaImagen(byte[] datos, string mimeNormalizado)
        {
            return mimeNormalizado switch
            {
                "image/jpeg" => datos.Length >= 3
                    && datos[0] == 0xFF
                    && datos[1] == 0xD8
                    && datos[2] == 0xFF,
                "image/png" => datos.Length >= 8
                    && datos[0] == 0x89
                    && datos[1] == 0x50
                    && datos[2] == 0x4E
                    && datos[3] == 0x47
                    && datos[4] == 0x0D
                    && datos[5] == 0x0A
                    && datos[6] == 0x1A
                    && datos[7] == 0x0A,
                "image/webp" => datos.Length >= 12
                    && datos[0] == 0x52 // 'R'
                    && datos[1] == 0x49 // 'I'
                    && datos[2] == 0x46 // 'F'
                    && datos[3] == 0x46 // 'F'
                    && datos[8] == 0x57 // 'W'
                    && datos[9] == 0x45 // 'E'
                    && datos[10] == 0x42 // 'B'
                    && datos[11] == 0x50, // 'P'
                _ => false
            };
        }
    }
}
