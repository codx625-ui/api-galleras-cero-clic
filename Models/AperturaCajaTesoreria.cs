using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace SilogisApi.Models
{
    /// <summary>
    /// Representa una apertura inmutable (append-only) de caja de tesorería para un evento.
    /// El cierre de caja no modifica este registro; se registra mediante un corte de cierre.
    /// </summary>
    public class AperturaCajaTesoreria : IEntidadPorEmpresa
    {
        public int Id { get; set; }

        public int EmpresaId { get; set; } = 1;

        public int EventoId { get; set; }

        public decimal FondoInicialEfectivoSoles { get; set; }

        [StringLength(300)]
        public string? Observaciones { get; set; }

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

        public DateTimeOffset FechaApertura { get; set; } = DateTimeOffset.UtcNow;

        [StringLength(64)]
        public string? ClaveIdempotencia { get; set; }

        [JsonIgnore]
        public EmpresaColiseo? Empresa { get; set; }

        [JsonIgnore]
        public EventoGallera? Evento { get; set; }

        [JsonIgnore]
        public UsuarioSistema? UsuarioResponsable { get; set; }
    }

    public enum EstadoCajaTesoreria
    {
        SinAbrir = 0,
        Abierta = 1,
        Cerrada = 2
    }
}
