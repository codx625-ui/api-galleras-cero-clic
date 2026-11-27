using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace SilogisApi.Models
{
    /// <summary>
    /// Acta oficial persistida tras cada blanqueo o depuración de base de datos,
    /// utilizada para emitir la hoja de reporte auditable de 1 página.
    /// </summary>
    public class ActaDepuracionDatos
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int Id { get; set; }

        [Required]
        [StringLength(40)]
        public string CodigoActa { get; set; } = string.Empty;

        [Required]
        [StringLength(30)]
        public string Ambito { get; set; } = "Empresa";

        [Required]
        [StringLength(60)]
        public string TipoOperacion { get; set; } = string.Empty;

        public int? EmpresaId { get; set; }

        [Required]
        [StringLength(160)]
        public string NombreEmpresa { get; set; } = string.Empty;

        [Required]
        [StringLength(30)]
        public string CodigoColiseo { get; set; } = string.Empty;

        [StringLength(15)]
        public string? RucEmpresa { get; set; }

        public int EjecutadoPorId { get; set; }

        [Required]
        [StringLength(80)]
        public string EjecutadoPorUsuario { get; set; } = string.Empty;

        [Required]
        [StringLength(140)]
        public string EjecutadoPorNombre { get; set; } = string.Empty;

        [Required]
        [StringLength(50)]
        public string EjecutadoPorRol { get; set; } = string.Empty;

        [Required]
        [StringLength(300)]
        public string Motivo { get; set; } = string.Empty;

        public DateTimeOffset FechaEjecucionUtc { get; set; } = DateTimeOffset.UtcNow;

        public int TotalEventosAntes { get; set; }

        public int TotalEventosEliminados { get; set; }

        public int TotalEventosConservados { get; set; }

        public int TotalUsuariosEliminados { get; set; }

        public int TotalEmpresasEliminadas { get; set; }

        public int TotalRegistrosEliminados { get; set; }

        public decimal TotalTaquillaEliminadaSoles { get; set; }

        public decimal TotalComisionesEliminadasSoles { get; set; }

        public decimal TotalMovimientosNetoSoles { get; set; }

        [Required]
        public string DetalleJson { get; set; } = "{}";

        [Required]
        [StringLength(64)]
        public string HuellaSha256 { get; set; } = string.Empty;

        [JsonIgnore]
        [ForeignKey(nameof(EmpresaId))]
        public EmpresaColiseo? Empresa { get; set; }
    }
}
