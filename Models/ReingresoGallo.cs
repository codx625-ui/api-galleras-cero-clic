using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace SilogisApi.Models
{
    /// <summary>
    /// Registro auditado de re-habilitacion sanitaria para que un gallo que ya participo
    /// en un combate pueda volver a participar en una nueva pelea o pacto entre duenios.
    /// </summary>
    public class ReingresoGallo : IEntidadPorEmpresa
    {
        public int Id { get; set; }

        public int EmpresaId { get; set; } = 1;

        public int EventoId { get; set; }

        public int GalloId { get; set; }

        public int GalponId { get; set; }

        [Range(2, 20)]
        public int NumeroParticipacionAutorizada { get; set; } = 2;

        [Range(100, 10000)]
        public decimal PesoVerificadoGramos { get; set; }

        public EstadoSanitarioGallo EstadoSanitarioVerificado { get; set; } = EstadoSanitarioGallo.Aprobado;

        [Required]
        [StringLength(300)]
        public string Motivo { get; set; } = string.Empty;

        public int? UsuarioAutorizadorId { get; set; }

        [Required]
        [StringLength(100)]
        public string NombreUsuarioAutorizador { get; set; } = string.Empty;

        public DateTimeOffset FechaAutorizacionUtc { get; set; } = DateTimeOffset.UtcNow;

        [JsonIgnore]
        public EmpresaColiseo? Empresa { get; set; }

        [JsonIgnore]
        public EventoGallera? Evento { get; set; }

        [JsonIgnore]
        public GalloCombate? Gallo { get; set; }

        [JsonIgnore]
        public Galpon? Galpon { get; set; }

        [JsonIgnore]
        public UsuarioSistema? UsuarioAutorizador { get; set; }
    }
}
