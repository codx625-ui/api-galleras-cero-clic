using System;

namespace SilogisApi.Models
{
    public class ConfiguracionPlataforma
    {
        public short Id { get; set; } = 1;
        public string? TelefonoWhatsapp { get; set; }
        public string? CorreoSoporte { get; set; }
        public DateTimeOffset? ActualizadoUtc { get; set; }
        public int? ActualizadoPorPropietarioId { get; set; }
    }
}
