using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace SilogisApi.Models
{
    public class AporteApuesta : IEntidadPorEmpresa
    {
        public int Id { get; set; }

        public int EmpresaId { get; set; } = 1;

        public int EventoId { get; set; }

        public int PeleaId { get; set; }

        public int? VentanaApuestasId { get; set; }

        public int? PactoApuestaId { get; set; }

        public ModalidadApuesta ModalidadRegistro { get; set; } = ModalidadApuesta.BolsaFifo;

        public CategoriaApuesta CategoriaApuesta { get; set; } = CategoriaApuesta.VentanaPublica;

        public int? GalponId { get; set; }

        public int? VentaTaquillaId { get; set; }

        public LadoApuesta Lado { get; set; }

        [Required]
        [StringLength(120)]
        public string NombreApostador { get; set; } = string.Empty;

        [StringLength(20)]
        public string? DocumentoIdentidad { get; set; }

        [StringLength(25)]
        public string? Telefono { get; set; }

        [Range(1, 1000000)]
        public decimal MontoAportadoSoles { get; set; }

        [Range(0, 1000000)]
        public decimal MontoEmparejadoSoles { get; set; } = 0m;

        [Range(0, 1000000)]
        public decimal MontoReembolsadoSoles { get; set; } = 0m;

        [Range(0, 1000000)]
        public decimal MontoReembolsoAnticipadoEntregadoSoles { get; set; } = 0m;

        [Range(0, 2000000)]
        public decimal MontoPremioPagadoSoles { get; set; } = 0m;

        [Range(0, 1000000)]
        public decimal MontoComisionCobradaSoles { get; set; } = 0m;

        public EstadoAporteApuesta Estado { get; set; } = EstadoAporteApuesta.Pendiente;

        [Required]
        [StringLength(50)]
        public string MetodoPago { get; set; } = "Efectivo";

        [StringLength(80)]
        public string? NumeroComprobante { get; set; }

        [StringLength(64)]
        public string? ClaveIdempotencia { get; set; }

        public int? UsuarioOperadorId { get; set; }

        [Required]
        [StringLength(100)]
        public string NombreUsuarioOperador { get; set; } = string.Empty;

        public DateTimeOffset FechaRegistro { get; set; } = DateTimeOffset.UtcNow;

        public DateTimeOffset? FechaLiquidacion { get; set; }

        public DateTimeOffset? FechaReembolsoAnticipado { get; set; }

        public int? UsuarioReembolsoAnticipadoId { get; set; }

        [StringLength(100)]
        public string? UsuarioReembolsoAnticipado { get; set; }

        public bool Entregado { get; set; } = false;

        public DateTimeOffset? FechaEntrega { get; set; }

        public int? UsuarioEntregaId { get; set; }

        [StringLength(100)]
        public string? UsuarioEntrega { get; set; }

        [StringLength(500)]
        public string? Notas { get; set; }

        [JsonIgnore]
        public EmpresaColiseo? Empresa { get; set; }

        [JsonIgnore]
        public EventoGallera? Evento { get; set; }

        [JsonIgnore]
        public PeleaCombate? Pelea { get; set; }

        [JsonIgnore]
        public VentanaApuestasPelea? VentanaApuestas { get; set; }

        [JsonIgnore]
        public PactoApuesta? PactoApuesta { get; set; }

        [JsonIgnore]
        public Galpon? Galpon { get; set; }

        [JsonIgnore]
        public VentaTaquilla? VentaTaquilla { get; set; }

        [JsonIgnore]
        public UsuarioSistema? UsuarioOperador { get; set; }

        [JsonIgnore]
        public UsuarioSistema? UsuarioEntregaNav { get; set; }

        [JsonIgnore]
        public UsuarioSistema? UsuarioReembolsoAnticipadoNav { get; set; }
    }
}
