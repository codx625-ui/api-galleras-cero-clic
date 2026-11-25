using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace SilogisApi.Models
{
    /// <summary>
    /// Controla la ventana de tiempo (5 a 10 minutos) en la que se habilitan las apuestas
    /// publicas para una pelea y se bloquean automaticamente los pagos de premios.
    /// </summary>
    public class VentanaApuestasPelea : IEntidadPorEmpresa
    {
        public int Id { get; set; }

        public int EmpresaId { get; set; } = 1;

        public int EventoId { get; set; }

        public int PeleaId { get; set; }

        public EstadoVentanaApuestas Estado { get; set; } = EstadoVentanaApuestas.Abierta;

        [Range(0, 600)]
        public int DuracionSegundos { get; set; } = 0;

        public DateTimeOffset FechaInicioUtc { get; set; } = DateTimeOffset.UtcNow;

        public DateTimeOffset? FechaFinProgramadaUtc { get; set; }

        public DateTimeOffset? FechaInicioCuentaRegresivaUtc { get; set; }

        [StringLength(100)]
        public string? NombreUsuarioCuentaRegresiva { get; set; }

        public DateTimeOffset? FechaCierreRealUtc { get; set; }

        public int? UsuarioAperturaId { get; set; }

        [Required]
        [StringLength(100)]
        public string NombreUsuarioApertura { get; set; } = string.Empty;

        public int? UsuarioCierreId { get; set; }

        [StringLength(100)]
        public string? NombreUsuarioCierre { get; set; }

        [StringLength(250)]
        public string? MotivoCierre { get; set; }

        [JsonIgnore]
        public EmpresaColiseo? Empresa { get; set; }

        [JsonIgnore]
        public EventoGallera? Evento { get; set; }

        [JsonIgnore]
        public PeleaCombate? Pelea { get; set; }

        [JsonIgnore]
        public UsuarioSistema? UsuarioApertura { get; set; }

        [JsonIgnore]
        public UsuarioSistema? UsuarioCierre { get; set; }
    }
}
