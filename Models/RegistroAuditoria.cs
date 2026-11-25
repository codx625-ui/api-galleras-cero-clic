using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace SilogisApi.Models
{
    public class RegistroAuditoria : IEntidadPorEmpresa
    {
        public long Id { get; set; }
        public int EmpresaId { get; set; } = 1;
        public int UsuarioSistemaId { get; set; }

        [Required]
        [StringLength(50)]
        public string NombreUsuario { get; set; } = string.Empty;

        [Required]
        [StringLength(120)]
        public string NombreCompleto { get; set; } = string.Empty;

        public RolUsuario Rol { get; set; }
        public int? EventoId { get; set; }

        [Required]
        [StringLength(80)]
        public string Modulo { get; set; } = string.Empty;

        [Required]
        [StringLength(100)]
        public string Accion { get; set; } = string.Empty;

        [Required]
        [StringLength(10)]
        public string MetodoHttp { get; set; } = string.Empty;

        [Required]
        [StringLength(300)]
        public string Ruta { get; set; } = string.Empty;

        public int? RegistroId { get; set; }
        public decimal MontoRegistradoSoles { get; set; }
        public int CodigoRespuesta { get; set; }
        public DateTimeOffset FechaRegistro { get; set; } = DateTimeOffset.UtcNow;

        [JsonIgnore]
        public EmpresaColiseo? Empresa { get; set; }

        [JsonIgnore]
        public UsuarioSistema? UsuarioSistema { get; set; }

        [JsonIgnore]
        public EventoGallera? Evento { get; set; }
    }
}
