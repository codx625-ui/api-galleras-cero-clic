using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace SilogisApi.Models
{
    public class UsuarioSistema : IEntidadPorEmpresa
    {
        public int Id { get; set; }
        public int EmpresaId { get; set; } = 1;
        public string NombreUsuario { get; set; } = string.Empty;
        public string NombreCompleto { get; set; } = string.Empty;

        [StringLength(20)]
        public string? DocumentoIdentidad { get; set; }

        [StringLength(25)]
        public string? Telefono { get; set; }

        [StringLength(150)]
        public string? CorreoElectronico { get; set; }

        [StringLength(120)]
        public string? ClerkUsuarioId { get; set; }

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

        public DateTime? CodigoRecuperacionExpira { get; set; }

        public RolUsuario Rol { get; set; }
        public bool Activo { get; set; } = true;
        public bool QuiereSerDuenio { get; set; }
        [StringLength(300)]
        public string? NotaSolicitudDuenio { get; set; }
        public DateTimeOffset? FechaSolicitudDuenioUtc { get; set; }
        [StringLength(150)]
        public string? NombreComercialSolicitudDuenio { get; set; }
        [StringLength(80)]
        public string? CiudadSolicitudDuenio { get; set; }
        [StringLength(11)]
        public string? RucSolicitudDuenio { get; set; }
        [StringLength(15)]
        public string? TelefonoEmpresaSolicitudDuenio { get; set; }
        [StringLength(300)]
        public string? MotivoRechazoSolicitudDuenio { get; set; }
        public bool SuspendidoPorPlataforma { get; set; }
        [StringLength(300)]
        public string? MotivoSuspensionPlataforma { get; set; }
        public DateTimeOffset? FechaSuspensionPlataforma { get; set; }
        public int VersionSesion { get; set; } = 1;
        [StringLength(64)]
        public string? DispositivoSesionActivaId { get; set; }
        [StringLength(120)]
        public string? EtiquetaDispositivoActivo { get; set; }
        public DateTimeOffset? UltimaActividadSesionUtc { get; set; }
        public DateTime FechaCreacion { get; set; } = DateTime.UtcNow;
        public DateTime? UltimoAcceso { get; set; }

        [JsonIgnore]
        public EmpresaColiseo? Empresa { get; set; }

        [NotMapped]
        public string NombreEmpresa { get; set; } = string.Empty;

        [NotMapped]
        public string CodigoAccesoEmpresa { get; set; } = string.Empty;

        [NotMapped]
        public int NivelJerarquico => JerarquiaRoles.ObtenerNivelJerarquico(Rol);
    }
}
