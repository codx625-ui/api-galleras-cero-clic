using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace SilogisApi.Models
{
    public class ResumenPersonasPlataformaDto
    {
        public int TotalPersonasRegistradas { get; set; }
        public int TotalTitularesRegistrados { get; set; }
        public int TotalPersonalOperativo { get; set; }
        public int TotalUsuariosComunes { get; set; }
        public int TotalPersonasActivas { get; set; }
        public int TotalSuspendidasPorPlataforma { get; set; }
        public int TotalInactivas { get; set; }
        public int TotalAutenticacionClerk { get; set; }
        public int TotalAutenticacionLocal { get; set; }
        public int TotalInvitacionesPendientes { get; set; }
        public int TotalActivasUltimas24Horas { get; set; }
        public int TotalNuevasUltimos30Dias { get; set; }
        public string? WhatsappSoporte { get; set; }
        public string? CorreoSoporte { get; set; }
        public DateTimeOffset FechaConsulta { get; set; } = DateTimeOffset.UtcNow;
    }

    /// <summary>
    /// Resumen simple por dueño registrado: muestra sus datos básicos, estado y cuántas
    /// personas están registradas dentro de su empresa sin acceder a eventos ni finanzas.
    /// </summary>
    public class DuenioResumenPlataformaDto
    {
        public int UsuarioId { get; set; }

        [JsonIgnore]
        public int EmpresaId { get; set; }
        public string NombreCompleto { get; set; } = string.Empty;
        public string NombreUsuario { get; set; } = string.Empty;
        public string? CorreoElectronico { get; set; }
        public string? Telefono { get; set; }
        public string NombreColiseo { get; set; } = string.Empty;
        public string CodigoAccesoEmpresa { get; set; } = string.Empty;
        public string Ciudad { get; set; } = "Lima";
        public int CantidadPersonasEmpresa { get; set; }
        public int CantidadOperadoresEmpresa { get; set; }
        public bool Activo { get; set; }
        public bool SuspendidoPorPlataforma { get; set; }
        public string? MotivoSuspensionPlataforma { get; set; }
        public DateTimeOffset? FechaSuspensionPlataforma { get; set; }
        public DateTimeOffset FechaRegistro { get; set; }
        public DateTimeOffset? UltimoAcceso { get; set; }
    }

    public class ListadoDueniosPlataformaDto
    {
        public int TotalDuenios { get; set; }
        public int TotalPersonasEnEmpresas { get; set; }
        public int TotalDueniosSuspendidos { get; set; }
        public string? WhatsappSoporte { get; set; }
        public string? CorreoSoporte { get; set; }
        public List<DuenioResumenPlataformaDto> Duenios { get; set; } = new();
    }

    /// <summary>
    /// Ficha de una persona registrada en la plataforma, diseñada bajo principio de
    /// privacidad estricta: omite cualquier dato empresarial, RUC, coliseo o evento.
    /// </summary>
    public class PersonaRegistradaPlataformaDto
    {
        public int Id { get; set; }
        public string NombreUsuario { get; set; } = string.Empty;
        public string NombreCompleto { get; set; } = string.Empty;
        public string? DocumentoIdentidad { get; set; }
        public string? Telefono { get; set; }
        public string? CorreoElectronico { get; set; }
        public string? FotoPerfilUrl { get; set; }
        public string ProveedorAutenticacion { get; set; } = "Local";
        public bool TieneVinculoClerk { get; set; }
        public string CategoriaPersona { get; set; } = "Titular"; // "Titular" | "Operador"
        public RolUsuario Rol { get; set; }
        public string RolEtiqueta { get; set; } = string.Empty;
        public int NivelJerarquico { get; set; }
        public string OrigenRegistro { get; set; } = "Manual";
        public bool Activo { get; set; }
        public bool SuspendidoPorPlataforma { get; set; }
        public string? MotivoSuspensionPlataforma { get; set; }
        public DateTimeOffset? FechaSuspensionPlataforma { get; set; }
        public bool TieneCodigoRecuperacionVigente { get; set; }
        public string? EstadoInvitacion { get; set; }
        public bool InvitacionPendiente { get; set; }
        public DateTimeOffset? FechaUltimoEnvioInvitacion { get; set; }
        public DateTimeOffset FechaRegistro { get; set; }
        public DateTimeOffset? UltimoAcceso { get; set; }
        public int VersionSesion { get; set; } = 1;
    }

    public class ListadoPersonasPlataformaPaginadoDto
    {
        public int Pagina { get; set; }
        public int TamanoPagina { get; set; }
        public int TotalRegistros { get; set; }
        public int TotalPaginas { get; set; }
        public List<PersonaRegistradaPlataformaDto> Personas { get; set; } = new();
    }

    public class PeticionActualizarPersonaPlataformaDto
    {
        [Required]
        [StringLength(120, MinimumLength = 2)]
        public string NombreCompleto { get; set; } = string.Empty;

        [StringLength(20)]
        public string? DocumentoIdentidad { get; set; }

        [StringLength(25)]
        public string? Telefono { get; set; }

        [StringLength(150)]
        public string? CorreoElectronico { get; set; }

        [StringLength(300)]
        public string? Motivo { get; set; }
    }

    public class PeticionSuspenderPersonaPlataformaDto
    {
        public bool Suspendido { get; set; }

        [Required]
        [StringLength(300, MinimumLength = 5)]
        public string Motivo { get; set; } = string.Empty;
    }

    public class PeticionCambiarEstadoActivoPersonaDto
    {
        public bool Activo { get; set; }

        [Required]
        [StringLength(300, MinimumLength = 5)]
        public string Motivo { get; set; } = string.Empty;
    }

    public class PeticionRestablecerClavePersonaPlataformaDto
    {
        [Required]
        [StringLength(100, MinimumLength = 6)]
        public string NuevaClave { get; set; } = string.Empty;

        [StringLength(300)]
        public string? Motivo { get; set; }
    }

    public class BitacoraPlataformaDto
    {
        public long Id { get; set; }
        public int PropietarioId { get; set; }
        public string NombreUsuarioPropietario { get; set; } = string.Empty;
        public string NombreCompletoPropietario { get; set; } = string.Empty;
        public int? UsuarioAfectadoId { get; set; }
        public string NombreUsuarioAfectado { get; set; } = string.Empty;
        public string NombrePersonaAfectada { get; set; } = string.Empty;
        public string TipoAccion { get; set; } = string.Empty;
        public string Motivo { get; set; } = string.Empty;
        public string? Detalle { get; set; }
        public DateTimeOffset FechaRegistro { get; set; }
    }

    public class HistorialBitacoraPlataformaPaginadoDto
    {
        public int Pagina { get; set; }
        public int TamanoPagina { get; set; }
        public int TotalRegistros { get; set; }
        public int TotalPaginas { get; set; }
        public List<BitacoraPlataformaDto> Registros { get; set; } = new();
    }

    /// <summary>
    /// Resumen de un usuario registrado sin coliseo asignado (UsuarioComun).
    /// </summary>
    public class UsuarioComunResumenDto
    {
        public int Id { get; set; }
        public string NombreUsuario { get; set; } = string.Empty;
        public string NombreCompleto { get; set; } = string.Empty;
        public string? CorreoElectronico { get; set; }
        public string? Telefono { get; set; }
        public string? FotoPerfilUrl { get; set; }
        public string ProveedorAutenticacion { get; set; } = "Clerk";
        public bool QuiereSerDuenio { get; set; }
        public string? NotaSolicitudDuenio { get; set; }
        public DateTimeOffset? FechaSolicitudDuenioUtc { get; set; }
        public string? NombreComercialSolicitudDuenio { get; set; }
        public string? CiudadSolicitudDuenio { get; set; }
        public string? RucSolicitudDuenio { get; set; }
        public string? TelefonoEmpresaSolicitudDuenio { get; set; }
        public string? MotivoRechazoSolicitudDuenio { get; set; }
        public string? DocumentoIdentidad { get; set; }
        public bool Activo { get; set; }
        public bool SuspendidoPorPlataforma { get; set; }
        public DateTimeOffset FechaRegistro { get; set; }
        public DateTimeOffset? UltimoAcceso { get; set; }
    }

    /// <summary>
    /// Lista paginada de usuarios comunes con totales para el panel del propietario.
    /// </summary>
    public class ListadoUsuariosComunesDto
    {
        public int TotalUsuariosComunes { get; set; }
        public int TotalSolicitantes { get; set; }
        public int Pagina { get; set; }
        public int TamanoPagina { get; set; }
        public int TotalPaginas { get; set; }
        public string? WhatsappSoporte { get; set; }
        public string? CorreoSoporte { get; set; }
        public List<UsuarioComunResumenDto> Usuarios { get; set; } = new();
    }

    public class ConfiguracionContactoPlataformaDto
    {
        public string? TelefonoWhatsapp { get; set; }
        public string? CorreoSoporte { get; set; }
        public DateTimeOffset? ActualizadoUtc { get; set; }
    }

    public class PeticionActualizarContactoPlataformaDto
    {
        [StringLength(25)]
        public string? TelefonoWhatsapp { get; set; }

        [EmailAddress]
        [StringLength(254)]
        public string? CorreoSoporte { get; set; }
    }

    /// <summary>
    /// Datos para convertir un UsuarioComun en Dueño de coliseo.
    /// </summary>
    public class PeticionAsignarDuenioPlataformaDto
    {
        [Required]
        [StringLength(150, MinimumLength = 2)]
        public string NombreComercial { get; set; } = string.Empty;

        [StringLength(100)]
        public string Ciudad { get; set; } = "Lima";

        [StringLength(11)]
        public string? Ruc { get; set; }

        [StringLength(15)]
        public string? TelefonoEmpresa { get; set; }
    }

    public class PeticionRechazarSolicitudDuenioDto
    {
        [Required]
        [StringLength(300, MinimumLength = 5)]
        public string Motivo { get; set; } = string.Empty;
    }
}
