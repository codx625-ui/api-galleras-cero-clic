using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace SilogisApi.Models
{
    public class MovimientoTesoreria : IEntidadPorEmpresa
    {
        public int Id { get; set; }

        public int EmpresaId { get; set; } = 1;

        public int EventoId { get; set; }

        public TipoMovimientoTesoreria Tipo { get; set; }

        /// <summary>
        /// Naturaleza inmutable del asiento: registro original, anulación o corrección.
        /// </summary>
        public NaturalezaMovimientoTesoreria Naturaleza { get; set; } = NaturalezaMovimientoTesoreria.RegistroOriginal;

        /// <summary>
        /// Referencia al movimiento previo cuando este registro es una anulación o corrección.
        /// </summary>
        public int? MovimientoOrigenId { get; set; }

        /// <summary>
        /// Apertura de caja en la que se registró el movimiento (nulo en registros históricos previos o de sistema).
        /// </summary>
        public int? AperturaCajaId { get; set; }

        /// <summary>
        /// Pelea asociada cuando el movimiento corresponde a conciliación de comisiones de apuestas.
        /// </summary>
        public int? PeleaId { get; set; }

        [Required]
        [StringLength(80)]
        public string Categoria { get; set; } = string.Empty;

        [Required]
        [StringLength(200)]
        public string Concepto { get; set; } = string.Empty;

        public decimal MontoSoles { get; set; }

        [Required]
        [StringLength(50)]
        public string MetodoPago { get; set; } = string.Empty;

        [StringLength(80)]
        public string? NumeroComprobante { get; set; }

        public int? UsuarioResponsableId { get; set; }

        [Required]
        [StringLength(100)]
        public string NombreUsuarioResponsable { get; set; } = string.Empty;

        [StringLength(40)]
        public string? RolResponsable { get; set; }

        public DateTimeOffset FechaRegistro { get; set; } = DateTimeOffset.UtcNow;

        [StringLength(64)]
        public string? ClaveIdempotencia { get; set; }

        [StringLength(300)]
        public string? MotivoAjuste { get; set; }

        // Columnas heredadas conservadas para compatibilidad de lectura con registros históricos previos.
        public bool Anulado { get; set; }

        public DateTimeOffset? FechaAnulacion { get; set; }

        [StringLength(100)]
        public string? UsuarioAnulacion { get; set; }

        [StringLength(300)]
        public string? MotivoAnulacion { get; set; }

        [JsonIgnore]
        public EmpresaColiseo? Empresa { get; set; }

        [JsonIgnore]
        public EventoGallera? Evento { get; set; }

        [JsonIgnore]
        public MovimientoTesoreria? MovimientoOrigen { get; set; }

        [JsonIgnore]
        public AperturaCajaTesoreria? AperturaCaja { get; set; }

        [JsonIgnore]
        public PeleaCombate? Pelea { get; set; }

        [JsonIgnore]
        public UsuarioSistema? UsuarioResponsable { get; set; }
    }

    public enum TipoMovimientoTesoreria
    {
        Ingreso = 1,
        Egreso = 2
    }

    public enum NaturalezaMovimientoTesoreria
    {
        RegistroOriginal = 1,
        Anulacion = 2,
        Correccion = 3
    }

    public enum EstadoVigenciaMovimientoTesoreria
    {
        Vigente = 1,
        Anulado = 2,
        Reemplazado = 3,
        RegistroAnulacion = 4
    }

    public enum OrigenMovimientoTesoreria
    {
        CajaPropia = 1,
        SistemaApuestas = 2
    }
}
