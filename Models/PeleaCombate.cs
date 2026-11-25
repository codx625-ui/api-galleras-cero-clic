using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace SilogisApi.Models
{
    public class PeleaCombate : IEntidadPorEmpresa
    {
        public int Id { get; set; }

        public int EmpresaId { get; set; } = 1;

        public int EventoId { get; set; }

        [Range(1, 1000)]
        public int NumeroPelea { get; set; }

        public int GalloRojoId { get; set; } // Esquina Roja

        public int GalloAzulId { get; set; } // Esquina Azul

        public decimal DiferenciaPesoGramos { get; set; }

        public bool EsPactoManual { get; set; } = false;

        public TipoPelea TipoPelea { get; set; } = TipoPelea.TorneoOficial;

        [StringLength(250)]
        public string? MotivoPactoLibre { get; set; }

        public decimal? MontoApuestaPactadaSoles { get; set; }

        public EstadoPelea Estado { get; set; } = EstadoPelea.Programada;

        public ResultadoPelea Resultado { get; set; } = ResultadoPelea.Pendiente;

        public int? GalloGanadorId { get; set; }

        public int? GalponGanadoraId { get; set; }

        [Range(0, 7200)]
        public int DuracionSegundos { get; set; } = 0; // Tiempo inalterable congelado por el juez

        public bool SinLimiteTiempo { get; set; } = false; // Modo libre: el combate sigue hasta que haya ganador

        [Range(60, 7200)]
        public int? TiempoLimitePersonalizadoSegundos { get; set; } // Límite en segundos elegido por el juez para esta pelea

        public DateTimeOffset? FechaInicioReloj { get; set; }

        public int VersionRegistro { get; set; } = 1;

        public MotivoFinalizacionPelea MotivoFin { get; set; } = MotivoFinalizacionPelea.Pendiente;

        [StringLength(500)]
        public string? NotasJuez { get; set; }

        public DateTimeOffset? FechaInicio { get; set; }

        public DateTimeOffset? FechaFinalizacion { get; set; }

        [JsonIgnore]
        public EmpresaColiseo? Empresa { get; set; }

        [JsonIgnore]
        public EventoGallera? Evento { get; set; }

        public GalloCombate? GalloRojo { get; set; }

        public GalloCombate? GalloAzul { get; set; }

        [JsonIgnore]
        public GalloCombate? GalloGanador { get; set; }

        [JsonIgnore]
        public Galpon? GalponGanadora { get; set; }

        [NotMapped]
        public string? NombreJuezDictamen { get; set; }

        [NotMapped]
        public DateTimeOffset? FechaDictamen { get; set; }

        [NotMapped]
        public VentanaApuestasEstadoDto? VentanaApuestas { get; set; }
    }
}
