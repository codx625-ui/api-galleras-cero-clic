using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SilogisApi.Models
{
    /// <summary>
    /// Credencial segura de acceso rápido vinculada a un navegador/dispositivo concreto.
    /// Almacena únicamente el hash SHA-256 del token criptográfico; nunca guarda contraseñas.
    /// </summary>
    public class AccesoRapidoDispositivo
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int Id { get; set; }

        public int? UsuarioSistemaId { get; set; }

        public int? PropietarioPlataformaId { get; set; }

        public int? EmpresaId { get; set; }

        [Required]
        [StringLength(64)]
        public string DispositivoId { get; set; } = string.Empty;

        [Required]
        [StringLength(128)]
        public string TokenAccesoHash { get; set; } = string.Empty;

        [StringLength(120)]
        public string? EtiquetaDispositivo { get; set; }

        public DateTimeOffset FechaCreacionUtc { get; set; } = DateTimeOffset.UtcNow;

        public DateTimeOffset? FechaUltimoUsoUtc { get; set; }

        public DateTimeOffset FechaExpiracionUtc { get; set; }

        public bool Revocado { get; set; }

        public UsuarioSistema? UsuarioSistema { get; set; }

        public PropietarioPlataforma? PropietarioPlataforma { get; set; }
    }
}
