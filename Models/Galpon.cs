using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace SilogisApi.Models
{
    public class Galpon : IEntidadPorEmpresa
    {
        public int Id { get; set; }

        public int EmpresaId { get; set; } = 1;

        public int EventoId { get; set; }

        [Required]
        [StringLength(120)]
        public string NombreGalpon { get; set; } = string.Empty;

        [Required]
        [StringLength(120)]
        public string NombreDuenio { get; set; } = string.Empty;

        [StringLength(20)]
        public string? DocumentoIdentidad { get; set; }

        [StringLength(25)]
        public string? Telefono { get; set; }

        [Required]
        [StringLength(80)]
        public string Ciudad { get; set; } = "Lima";

        [Required]
        [StringLength(80)]
        public string Pais { get; set; } = "Perú";

        public string? FotoUrl { get; set; } // Foto rostro estilo MMA en formato base64 o ruta

        public bool Suspendida { get; set; } = false;

        [StringLength(300)]
        public string? MotivoSuspension { get; set; }

        public DateTimeOffset? FechaSuspension { get; set; }

        public DateTimeOffset FechaRegistro { get; set; } = DateTimeOffset.UtcNow;

        [JsonIgnore]
        public EmpresaColiseo? Empresa { get; set; }

        [JsonIgnore]
        public EventoGallera? Evento { get; set; }

        [JsonIgnore]
        public ICollection<GalloCombate> Gallos { get; set; } = new List<GalloCombate>();
    }
}
