using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace SilogisApi.Models
{
    public class PactoApuesta : IEntidadPorEmpresa
    {
        public int Id { get; set; }

        public int EmpresaId { get; set; } = 1;

        public int EventoId { get; set; }

        public int PeleaId { get; set; }

        public int? VentanaApuestasId { get; set; }

        [Required]
        [StringLength(24)]
        public string CodigoPacto { get; set; } = string.Empty;

        public ModalidadApuesta Modalidad { get; set; } = ModalidadApuesta.PactoDirecto;

        public CategoriaApuesta CategoriaApuesta { get; set; } = CategoriaApuesta.VentanaPublica;

        public int? GalponRojaId { get; set; }

        public int? GalponAzulId { get; set; }

        public int? GalloRojoId { get; set; }

        public int? GalloAzulId { get; set; }

        public bool EsGabela { get; set; } = false;

        [Range(1, 10000000)]
        public decimal MontoTotalRojoSoles { get; set; }

        [Range(1, 10000000)]
        public decimal MontoTotalAzulSoles { get; set; }

        public EstadoPactoApuesta Estado { get; set; } = EstadoPactoApuesta.Vigente;

        [StringLength(64)]
        public string? ClaveIdempotencia { get; set; }

        public int? UsuarioOperadorId { get; set; }

        [Required]
        [StringLength(100)]
        public string NombreUsuarioOperador { get; set; } = string.Empty;

        public DateTimeOffset FechaRegistro { get; set; } = DateTimeOffset.UtcNow;

        public DateTimeOffset? FechaAnulacion { get; set; }

        public int? UsuarioAnulacionId { get; set; }

        [StringLength(100)]
        public string? UsuarioAnulacion { get; set; }

        [StringLength(300)]
        public string? MotivoAnulacion { get; set; }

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
        public Galpon? GalponRoja { get; set; }

        [JsonIgnore]
        public Galpon? GalponAzul { get; set; }

        [JsonIgnore]
        public GalloCombate? GalloRojo { get; set; }

        [JsonIgnore]
        public GalloCombate? GalloAzul { get; set; }

        [JsonIgnore]
        public UsuarioSistema? UsuarioOperador { get; set; }

        [JsonIgnore]
        public UsuarioSistema? UsuarioAnulacionNav { get; set; }
    }
}
