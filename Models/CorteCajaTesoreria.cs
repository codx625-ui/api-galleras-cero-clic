using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace SilogisApi.Models
{
    public class CorteCajaTesoreria : IEntidadPorEmpresa
    {
        public int Id { get; set; }

        public int EmpresaId { get; set; } = 1;

        public int EventoId { get; set; }

        public TipoCorteCajaTesoreria TipoCorte { get; set; } = TipoCorteCajaTesoreria.Parcial;

        public int? AperturaCajaId { get; set; }

        /// <summary>
        /// Referencia al corte original cuando se registra una aclaración inmutable posterior.
        /// </summary>
        public int? CorteOrigenId { get; set; }

        public decimal SaldoInicialSoles { get; set; }

        public decimal IngresosEfectivoPeriodoSoles { get; set; }

        public decimal EgresosEfectivoPeriodoSoles { get; set; }

        public decimal SaldoSistemaSoles { get; set; }

        public decimal EfectivoContadoSoles { get; set; }

        public decimal DiferenciaSoles { get; set; }

        public decimal TotalDigitalPeriodoSoles { get; set; }

        public int CantidadMovimientosPeriodo { get; set; }

        public string? DesgloseMetodosJson { get; set; }

        public string? DesgloseDenominacionesJson { get; set; }

        [StringLength(300)]
        public string? Observaciones { get; set; }

        public int? UsuarioResponsableId { get; set; }

        [Required]
        [StringLength(100)]
        public string NombreUsuarioResponsable { get; set; } = string.Empty;

        [StringLength(40)]
        public string? RolResponsable { get; set; }

        public DateTimeOffset FechaCorte { get; set; } = DateTimeOffset.UtcNow;

        [StringLength(64)]
        public string? ClaveIdempotencia { get; set; }

        [JsonIgnore]
        public EmpresaColiseo? Empresa { get; set; }

        [JsonIgnore]
        public EventoGallera? Evento { get; set; }

        [JsonIgnore]
        public AperturaCajaTesoreria? AperturaCaja { get; set; }

        [JsonIgnore]
        public CorteCajaTesoreria? CorteOrigen { get; set; }

        [JsonIgnore]
        public UsuarioSistema? UsuarioResponsable { get; set; }
    }

    public enum TipoCorteCajaTesoreria
    {
        Parcial = 1,
        Cierre = 2,
        Aclaracion = 3
    }
}
