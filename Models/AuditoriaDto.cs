namespace SilogisApi.Models
{
    public class ResumenAuditoriaRolDto
    {
        public RolUsuario Rol { get; set; }
        public int CantidadAcciones { get; set; }
        public int CantidadPorAdministrador { get; set; }
        public int CantidadPorDuenio { get; set; }
        public decimal MontoTotalOperacionesSoles { get; set; }
        public DateTimeOffset? UltimaActividad { get; set; }
    }

    public class RegistroAuditoriaDto
    {
        public long Id { get; set; }
        public int UsuarioSistemaId { get; set; }
        public string NombreUsuario { get; set; } = string.Empty;
        public string NombreCompleto { get; set; } = string.Empty;
        public RolUsuario Rol { get; set; }
        public bool HechoPorAdministrador { get; set; }
        public bool HechoPorDuenio { get; set; }
        public int? EventoId { get; set; }
        public string Modulo { get; set; } = string.Empty;
        public string Accion { get; set; } = string.Empty;
        public string MetodoHttp { get; set; } = string.Empty;
        public string Ruta { get; set; } = string.Empty;
        public int? RegistroId { get; set; }
        public decimal MontoRegistradoSoles { get; set; }
        public int CodigoRespuesta { get; set; }
        public DateTimeOffset FechaRegistro { get; set; }
    }

    public class AuditoriaEventoDto
    {
        public int EventoId { get; set; }
        public int Pagina { get; set; }
        public int TamanoPagina { get; set; }
        public int CantidadTotalRegistros { get; set; }
        public IReadOnlyList<ResumenAuditoriaRolDto> ResumenPorRol { get; set; }
            = Array.Empty<ResumenAuditoriaRolDto>();
        public IReadOnlyList<RegistroAuditoriaDto> Registros { get; set; }
            = Array.Empty<RegistroAuditoriaDto>();
    }
}
