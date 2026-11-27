using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace SilogisApi.Models
{
    public class EventoGallera : IEntidadPorEmpresa
    {
        public int Id { get; set; }

        public int EmpresaId { get; set; } = 1;

        public int NumeroEvento { get; set; } = 1;

        [StringLength(24)]
        public string CodigoPublico { get; set; } = string.Empty;

        [JsonIgnore]
        public EmpresaColiseo? Empresa { get; set; }

        [Required]
        [StringLength(150)]
        public string Nombre { get; set; } = string.Empty;

        public DateTimeOffset Fecha { get; set; } = DateTimeOffset.UtcNow;

        [StringLength(200)]
        public string? Ubicacion { get; set; }

        [Range(1, 10)]
        public int PuntosVictoria { get; set; } = 3;

        [Range(0, 5)]
        public int PuntosEmpate { get; set; } = 1;

        [Range(0, 5)]
        public int PuntosDerrota { get; set; } = 0;

        [Range(60, 3600)]
        public int TiempoLimiteSegundos { get; set; } = 600; // 10 minutos por defecto

        [Range(1, 500)]
        public decimal ToleranciaPesoGramos { get; set; } = 20m; // Maxima diferencia 20 gramos

        [Range(0, 100000)]
        public decimal TarifaInscripcionSoles { get; set; } = 100m;

        [Range(0, 10000)]
        public decimal PrecioEntradaTaquillaSoles { get; set; } = 20m;

        [Range(0, 10000)]
        public decimal PrecioEntradaNinoSoles { get; set; }

        // Precios por zona: 0 = zona no disponible en el evento
        [Range(0, 10000)]
        public decimal PrecioEntradaEstandarSoles { get; set; } = 0m;

        [Range(0, 10000)]
        public decimal PrecioEntradaBalconSoles { get; set; } = 0m;

        [Range(0, 1000000)]
        public int CantidadEntradasVendidas { get; set; } = 0;

        [Range(0, 100)]
        public decimal PorcentajeComisionApuesta { get; set; } = 10m; // Comision normal configurable por evento (ej. 10%)

        [Range(0, 100)]
        public decimal PorcentajeComisionEmpate { get; set; } = 5m; // Comision en caso de empate o anulacion (5%)

        [Range(1, 100)]
        public decimal PorcentajePozoPremios { get; set; } = 50m; // Porcentaje de inscripciones destinado al premio del torneo

        [Range(300, 600)]
        public int DuracionVentanaApuestasSegundos { get; set; } = 300; // Plazo de 5 a 10 minutos para registro de apuestas por pelea

        public bool AbrirVentanaApuestasAlIniciar { get; set; } = true;

        public EstadoEvento Estado { get; set; } = EstadoEvento.Configuracion;

        public bool BlindadoPorDuenio { get; set; } = false;

        public DateTimeOffset? FechaCierre { get; set; }

        // Revocación permanente de la pantalla TV pública y su QR: una vez en true jamás vuelve a false.
        public bool TvPublicaRevocada { get; set; } = false;

        public DateTimeOffset? FechaRevocacionTv { get; set; }

        /// <summary>
        /// Indica si el coliseo autoriza listar el evento en la portada anónima pública.
        /// </summary>
        public bool VisibleEnPortada { get; set; } = false;

        /// <summary>
        /// Indica si el código público de TV puede enlazarse desde la portada pública (opt-in explícito).
        /// </summary>
        public bool CompartirTvEnPortada { get; set; } = false;

        [StringLength(500)]
        public string? Observaciones { get; set; }

        [JsonIgnore]
        public ICollection<Galpon> Galpones { get; set; } = new List<Galpon>();

        [JsonIgnore]
        public ICollection<GalloCombate> Gallos { get; set; } = new List<GalloCombate>();

        [JsonIgnore]
        public ICollection<PeleaCombate> Peleas { get; set; } = new List<PeleaCombate>();
    }
}
