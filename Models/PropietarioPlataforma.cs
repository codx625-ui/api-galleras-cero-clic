using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace SilogisApi.Models
{
    /// <summary>
    /// Identidad maestra del Propietario de la Plataforma.
    /// Esta cuenta no pertenece a ninguna EmpresaColiseo y administra únicamente
    /// el padrón global de personas registradas sin acceso a datos empresariales.
    /// </summary>
    public class PropietarioPlataforma
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int Id { get; set; }

        [Required]
        [StringLength(50)]
        public string NombreUsuario { get; set; } = string.Empty;

        [Required]
        [StringLength(120)]
        public string NombreCompleto { get; set; } = string.Empty;

        [StringLength(150)]
        public string? CorreoElectronico { get; set; }

        [StringLength(20)]
        public string? DocumentoIdentidad { get; set; }

        [StringLength(25)]
        public string? Telefono { get; set; }

        [StringLength(120)]
        public string? ClerkUsuarioId { get; set; }

        [Required]
        [StringLength(30)]
        public string ProveedorAutenticacion { get; set; } = "Local";

        [StringLength(500)]
        public string? FotoPerfilUrl { get; set; }

        [JsonIgnore]
        public string ClaveHash { get; set; } = string.Empty;

        [JsonIgnore]
        public string ClaveSalt { get; set; } = string.Empty;

        [JsonIgnore]
        public string? CodigoRecuperacionHash { get; set; }

        [JsonIgnore]
        public string? CodigoRecuperacionSalt { get; set; }

        public DateTimeOffset? CodigoRecuperacionExpira { get; set; }

        public bool Activo { get; set; } = true;

        public int VersionSesion { get; set; } = 1;

        [StringLength(64)]
        public string? DispositivoSesionActivaId { get; set; }

        [StringLength(120)]
        public string? EtiquetaDispositivoActivo { get; set; }

        public DateTimeOffset? UltimaActividadSesionUtc { get; set; }

        public DateTimeOffset FechaCreacion { get; set; } = DateTimeOffset.UtcNow;

        public DateTimeOffset? UltimoAcceso { get; set; }
    }
}
