using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace SilogisApi.Models
{
    public class GalloCombate : IEntidadPorEmpresa
    {
        public int Id { get; set; }

        public int EmpresaId { get; set; } = 1;

        public int EventoId { get; set; }

        public int GalponId { get; set; }

        [Required]
        [StringLength(40)]
        public string NumeroAnillo { get; set; } = string.Empty;

        [Range(100, 10000)]
        public decimal PesoGramos { get; set; }

        [Required]
        [StringLength(60)]
        public string ColorPluma { get; set; } = "Giro"; // Giro, Cenizo, Carmelo, Marañón, etc.

        [Required]
        [StringLength(60)]
        public string TipoArma { get; set; } = "Carey"; // Carey, Plástico, Fibra, Espuela Natural

        public EstadoSanitarioGallo EstadoSanitario { get; set; } = EstadoSanitarioGallo.Aprobado;

        [StringLength(200)]
        public string? MotivoObservacion { get; set; }

        [Required]
        [StringLength(30)]
        public string CasillaJaula { get; set; } = string.Empty; // Número de orden asignado al registrar.

        public DateTimeOffset FechaPesaje { get; set; } = DateTimeOffset.UtcNow;

        [Range(1, 20)]
        public int ParticipacionesPermitidas { get; set; } = 1;

        [JsonIgnore]
        public EmpresaColiseo? Empresa { get; set; }

        [JsonIgnore]
        public EventoGallera? Evento { get; set; }

        public Galpon? Galpon { get; set; }
    }
}
