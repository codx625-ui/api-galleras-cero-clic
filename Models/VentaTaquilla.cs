using System;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace SilogisApi.Models
{
    public class VentaTaquilla : IEntidadPorEmpresa
    {
        public int Id { get; set; }
        public int EmpresaId { get; set; } = 1;
        public int EventoId { get; set; }

        [Required]
        [StringLength(30)]
        public string TipoEntrada { get; set; } = "Adulto";

        public int CantidadBoletos { get; set; }
        public int CantidadNinos { get; set; }
        public decimal PrecioUnitarioSoles { get; set; }
        public decimal PrecioUnitarioNinoSoles { get; set; }
        public decimal TotalSoles { get; set; }

        [Required]
        [StringLength(50)]
        public string MetodoPago { get; set; } = "Efectivo"; // Efectivo, Yape, Plin, Tarjeta

        [StringLength(80)]
        public string? NumeroComprobante { get; set; }

        [Required]
        [StringLength(500)]
        public string NombreComprador { get; set; } = string.Empty;

        [StringLength(80)]
        [JsonIgnore]
        public string? ClaveIdempotencia { get; set; }

        public DateTime FechaVenta { get; set; } = DateTime.UtcNow;
        public int? UsuarioTaquilleroId { get; set; }

        [Required]
        [StringLength(100)]
        public string NombreUsuarioTaquillero { get; set; } = string.Empty;

        [JsonIgnore]
        public EmpresaColiseo? Empresa { get; set; }

        [JsonIgnore]
        public EventoGallera? Evento { get; set; }

        [JsonIgnore]
        public UsuarioSistema? UsuarioTaquillero { get; set; }
    }
}
