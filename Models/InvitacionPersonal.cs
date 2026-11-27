using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SilogisApi.Models
{
    /// <summary>
    /// Estado de ciclo de vida de una invitación de galponjador.
    /// </summary>
    public enum EstadoInvitacion
    {
        Pendiente,
        Enviada,
        Aceptada,
        Expirada,
        Fallida,
        Revocada
    }

    /// <summary>
    /// Registro de invitación enviada a un galponjador para que active su cuenta
    /// mediante un enlace seguro (token HMAC-SHA512 con TTL de 48 horas).
    /// El token nunca se guarda en texto plano; solo se persisten TokenHash y TokenSalt.
    /// </summary>
    public class InvitacionPersonal : IEntidadPorEmpresa
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int Id { get; set; }

        [Required]
        public int EmpresaId { get; set; }

        public int? EventoId { get; set; }

        [Required]
        public int UsuarioSistemaId { get; set; }

        [Required]
        [MaxLength(150)]
        public string CorreoDestino { get; set; } = string.Empty;

        // Token verificador guardado como HMAC-SHA512(tokenBase64Url, TokenSalt)
        [Required]
        public string TokenHash { get; set; } = string.Empty;

        [Required]
        public string TokenSalt { get; set; } = string.Empty;

        /// <summary>
        /// Hash SHA-256 indexado para búsqueda en O(1) sin ejecutar PBKDF2 sobre invitaciones ajenas.
        /// </summary>
        [StringLength(64)]
        public string? TokenIndiceSha256 { get; set; }

        [Required]
        [MaxLength(20)]
        public string Estado { get; set; } = EstadoInvitacion.Pendiente.ToString();

        public int IntentosEnvio { get; set; } = 0;

        public string? UltimoErrorEnvio { get; set; }

        public DateTimeOffset FechaCreacion { get; set; } = DateTimeOffset.UtcNow;

        public DateTimeOffset? FechaEnvio { get; set; }

        public DateTimeOffset FechaExpiracion { get; set; }

        public DateTimeOffset? FechaAceptacion { get; set; }

        [Required]
        public int EnviadoPorUsuarioId { get; set; }

        // Propiedades de navegación
        [ForeignKey(nameof(EmpresaId))]
        public EmpresaColiseo? Empresa { get; set; }

        [ForeignKey(nameof(EventoId))]
        public EventoGallera? Evento { get; set; }

        [ForeignKey(nameof(UsuarioSistemaId))]
        public UsuarioSistema? UsuarioSistema { get; set; }

        [ForeignKey(nameof(EnviadoPorUsuarioId))]
        public UsuarioSistema? EnviadoPorUsuario { get; set; }
    }
}
