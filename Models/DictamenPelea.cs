using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace SilogisApi.Models
{
    public class DictamenPelea : IEntidadPorEmpresa
    {
        public int Id { get; set; }

        public int EmpresaId { get; set; } = 1;

        public int PeleaId { get; set; }

        public int JuezUsuarioId { get; set; }

        public ResultadoPelea Resultado { get; set; }

        [Range(0, 7200)]
        public int DuracionSegundos { get; set; }

        public MotivoFinalizacionPelea MotivoFin { get; set; }

        [StringLength(500)]
        public string? NotasJuez { get; set; }

        public DateTimeOffset FechaRegistro { get; set; }

        [JsonIgnore]
        public EmpresaColiseo? Empresa { get; set; }

        [JsonIgnore]
        public PeleaCombate? Pelea { get; set; }

        [JsonIgnore]
        public UsuarioSistema? JuezUsuario { get; set; }
    }
}
