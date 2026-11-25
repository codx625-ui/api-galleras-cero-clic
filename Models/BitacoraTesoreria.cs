using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace SilogisApi.Models
{
    /// <summary>
    /// Registro permanente e inmutable (append-only) de cada acción realizada en el módulo de Tesorería.
    /// </summary>
    public class BitacoraTesoreria : IEntidadPorEmpresa
    {
        public long Id { get; set; }

        public int EmpresaId { get; set; } = 1;

        public int EventoId { get; set; }

        public int? AperturaCajaId { get; set; }

        [Required]
        [StringLength(40)]
        public string TipoAccion { get; set; } = string.Empty;

        [Required]
        [StringLength(40)]
        public string EntidadAfectada { get; set; } = string.Empty;

        public int EntidadId { get; set; }

        public int? EntidadOrigenId { get; set; }

        public decimal MontoSoles { get; set; }

        [StringLength(50)]
        public string? MetodoPago { get; set; }

        [Required]
        [StringLength(600)]
        public string Detalle { get; set; } = string.Empty;

        public int UsuarioResponsableId { get; set; }

        [Required]
        [StringLength(50)]
        public string NombreUsuarioResponsable { get; set; } = string.Empty;

        [Required]
        [StringLength(120)]
        public string NombreCompletoResponsable { get; set; } = string.Empty;

        [Required]
        [StringLength(40)]
        public string RolResponsable { get; set; } = string.Empty;

        public DateTimeOffset FechaRegistro { get; set; } = DateTimeOffset.UtcNow;

        [JsonIgnore]
        public EmpresaColiseo? Empresa { get; set; }

        [JsonIgnore]
        public EventoGallera? Evento { get; set; }

        [JsonIgnore]
        public AperturaCajaTesoreria? AperturaCaja { get; set; }

        [JsonIgnore]
        public UsuarioSistema? UsuarioResponsable { get; set; }
    }

    public static class AccionesBitacoraTesoreria
    {
        public const string AperturaCaja = "AperturaCaja";
        public const string Ingreso = "Ingreso";
        public const string Egreso = "Egreso";
        public const string CorreccionMovimiento = "CorreccionMovimiento";
        public const string AnulacionMovimiento = "AnulacionMovimiento";
        public const string CorteParcial = "CorteParcial";
        public const string CorteCierre = "CorteCierre";
        public const string AclaracionCorte = "AclaracionCorte";

        public static readonly IReadOnlyList<string> Todas = new[]
        {
            AperturaCaja,
            Ingreso,
            Egreso,
            CorreccionMovimiento,
            AnulacionMovimiento,
            CorteParcial,
            CorteCierre,
            AclaracionCorte
        };
    }
}
