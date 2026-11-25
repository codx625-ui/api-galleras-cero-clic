using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace SilogisApi.Models
{
    /// <summary>
    /// Registro dedicado de dueños de empresa en una arquitectura multiempresa.
    /// Cada registro vincula al usuario dueño autenticado (vía Clerk o local)
    /// con su empresa o coliseo correspondiente.
    /// </summary>
    public class DuenioEmpresa : IEntidadPorEmpresa
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int Id { get; set; }

        [Required]
        public int EmpresaId { get; set; }

        [Required]
        public int UsuarioSistemaId { get; set; }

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
        public string ProveedorAutenticacion { get; set; } = "Clerk";

        [StringLength(500)]
        public string? FotoPerfilUrl { get; set; }

        public bool Activo { get; set; } = true;

        public DateTimeOffset FechaRegistro { get; set; } = DateTimeOffset.UtcNow;

        public DateTimeOffset? UltimoAcceso { get; set; }

        [JsonIgnore]
        [ForeignKey(nameof(EmpresaId))]
        public EmpresaColiseo? Empresa { get; set; }

        [JsonIgnore]
        [ForeignKey(nameof(UsuarioSistemaId))]
        public UsuarioSistema? UsuarioSistema { get; set; }
    }
}
