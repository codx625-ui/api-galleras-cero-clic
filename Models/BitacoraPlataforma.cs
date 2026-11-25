using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace SilogisApi.Models
{
    /// <summary>
    /// Registro inmutable de las acciones administrativas realizadas por el
    /// Propietario de la Plataforma sobre las personas registradas.
    /// </summary>
    public class BitacoraPlataforma
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public long Id { get; set; }

        public int PropietarioId { get; set; }

        [Required]
        [StringLength(50)]
        public string NombreUsuarioPropietario { get; set; } = string.Empty;

        [Required]
        [StringLength(120)]
        public string NombreCompletoPropietario { get; set; } = string.Empty;

        public int? UsuarioAfectadoId { get; set; }

        [Required]
        [StringLength(50)]
        public string NombreUsuarioAfectado { get; set; } = string.Empty;

        [Required]
        [StringLength(120)]
        public string NombrePersonaAfectada { get; set; } = string.Empty;

        [Required]
        [StringLength(60)]
        public string TipoAccion { get; set; } = string.Empty;

        [Required]
        [StringLength(300)]
        public string Motivo { get; set; } = string.Empty;

        [StringLength(600)]
        public string? Detalle { get; set; }

        public DateTimeOffset FechaRegistro { get; set; } = DateTimeOffset.UtcNow;

        [JsonIgnore]
        public PropietarioPlataforma? Propietario { get; set; }

        [JsonIgnore]
        public UsuarioSistema? UsuarioAfectado { get; set; }
    }
}
