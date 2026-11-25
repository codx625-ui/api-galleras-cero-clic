using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace SilogisApi.Models
{
    public class EmparejamientoApuesta : IEntidadPorEmpresa
    {
        public int Id { get; set; }

        public int EmpresaId { get; set; } = 1;

        public int EventoId { get; set; }

        public int PeleaId { get; set; }

        public int? PactoApuestaId { get; set; }

        public ModalidadApuesta Modalidad { get; set; } = ModalidadApuesta.BolsaFifo;

        public int AporteRojoId { get; set; }

        public int AporteAzulId { get; set; }

        [Range(1, 1000000)]
        public decimal MontoEmparejadoSoles { get; set; }

        [Range(0, 1000000)]
        public decimal MontoRojoSoles { get; set; } = 0m;

        [Range(0, 1000000)]
        public decimal MontoAzulSoles { get; set; } = 0m;

        public DateTimeOffset FechaEmparejamiento { get; set; } = DateTimeOffset.UtcNow;

        public EstadoEmparejamientoApuesta Estado { get; set; } = EstadoEmparejamientoApuesta.Vigente;

        public decimal MontoComisionSoles { get; set; } = 0m;

        public DateTimeOffset? FechaLiquidacion { get; set; }

        [JsonIgnore]
        public EmpresaColiseo? Empresa { get; set; }

        [JsonIgnore]
        public EventoGallera? Evento { get; set; }

        [JsonIgnore]
        public PeleaCombate? Pelea { get; set; }

        [JsonIgnore]
        public PactoApuesta? PactoApuesta { get; set; }

        public AporteApuesta? AporteRojo { get; set; }

        public AporteApuesta? AporteAzul { get; set; }
    }
}
