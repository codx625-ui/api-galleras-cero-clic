using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace SilogisApi.Models
{
    /// <summary>
    /// Valores estandarizados del origen de alta de un galponjador subordinado.
    /// </summary>
    public static class OrigenesPersonalEvento
    {
        public const string InvitacionClerk = "InvitacionClerk";
        public const string InvitacionCorreo = "InvitacionCorreo";
        public const string Manual = "Manual";
    }

    /// <summary>
    /// Registro dedicado del personal operativo (invitado por Clerk, invitado por correo
    /// o inscrito manualmente) detallando la empresa y el evento al que pertenece.
    /// </summary>
    public class PersonalEvento : IEntidadPorEmpresa
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int Id { get; set; }

        [Required]
        public int EmpresaId { get; set; }

        public int? EventoId { get; set; }

        [Required]
        public int UsuarioSistemaId { get; set; }

        public int? InvitacionPersonalId { get; set; }

        [Required]
        [StringLength(30)]
        public string OrigenRegistro { get; set; } = OrigenesPersonalEvento.Manual;

        [Required]
        public RolUsuario Rol { get; set; }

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

        public bool Activo { get; set; } = true;

        public int? RegistradoPorUsuarioId { get; set; }

        public DateTimeOffset FechaRegistro { get; set; } = DateTimeOffset.UtcNow;

        public DateTimeOffset? FechaVinculacionClerk { get; set; }

        public DateTimeOffset? UltimoAcceso { get; set; }

        [JsonIgnore]
        [ForeignKey(nameof(EmpresaId))]
        public EmpresaColiseo? Empresa { get; set; }

        [JsonIgnore]
        [ForeignKey(nameof(EventoId))]
        public EventoGallera? Evento { get; set; }

        [JsonIgnore]
        [ForeignKey(nameof(UsuarioSistemaId))]
        public UsuarioSistema? UsuarioSistema { get; set; }

        [JsonIgnore]
        [ForeignKey(nameof(InvitacionPersonalId))]
        public InvitacionPersonal? InvitacionPersonal { get; set; }

        [JsonIgnore]
        [ForeignKey(nameof(RegistradoPorUsuarioId))]
        public UsuarioSistema? RegistradoPorUsuario { get; set; }
    }
}
