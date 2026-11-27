using System;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace SilogisApi.Models
{
    public class PagoInscripcion : IEntidadPorEmpresa
    {
        public int Id { get; set; }

        public int EmpresaId { get; set; } = 1;

        public int EventoId { get; set; }

        public int GalponId { get; set; }

        [Required]
        [StringLength(30)]
        public string CodigoTicket { get; set; } = string.Empty;

        [Range(1, 8)]
        public int CantidadGallos { get; set; } = 1;

        [Range(0, 100000)]
        public decimal TarifaUnitariaSoles { get; set; }

        [Range(0, 1000000)]
        public decimal TotalSoles { get; set; }

        [Required]
        [StringLength(50)]
        public string MetodoPago { get; set; } = "Efectivo";

        [StringLength(80)]
        public string? NumeroComprobante { get; set; }

        [StringLength(120)]
        public string NombrePagador { get; set; } = string.Empty;

        [StringLength(300)]
        public string? Observaciones { get; set; }

        [StringLength(80)]
        public string? ClaveIdempotencia { get; set; }

        public DateTimeOffset FechaPago { get; set; } = DateTimeOffset.UtcNow;

        public int? UsuarioCobradorId { get; set; }

        [StringLength(100)]
        public string NombreUsuarioCobrador { get; set; } = string.Empty;

        [JsonIgnore]
        public EmpresaColiseo? Empresa { get; set; }

        [JsonIgnore]
        public EventoGallera? Evento { get; set; }

        public Galpon? Galpon { get; set; }

        [JsonIgnore]
        public UsuarioSistema? UsuarioCobrador { get; set; }
    }
}
