using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace SilogisApi.Models
{
    public class PeticionCrearEventoDto
    {
        [Required]
        [StringLength(150, MinimumLength = 3)]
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
        public int TiempoLimiteSegundos { get; set; } = 600;
        [Range(1, 500)]
        public decimal ToleranciaPesoGramos { get; set; } = 20m;
        [Range(0, 100000)]
        public decimal TarifaInscripcionSoles { get; set; } = 100m;
        [Range(0.01, 10000)]
        public decimal PrecioEntradaTaquillaSoles { get; set; } = 20m;
        [Range(0, 10000)]
        public decimal PrecioEntradaNinoSoles { get; set; }
        // Zonas adicionales: 0 = zona no disponible en este evento
        [Range(0, 10000)]
        public decimal PrecioEntradaEstandarSoles { get; set; } = 0m;
        [Range(0, 10000)]
        public decimal PrecioEntradaBalconSoles { get; set; } = 0m;
        public decimal PorcentajeComisionApuesta { get; set; } = 10m;
        public decimal PorcentajeComisionEmpate { get; set; } = 5m;
        public decimal PorcentajePozoPremios { get; set; } = 50m;
        [Range(300, 600)]
        public int DuracionVentanaApuestasSegundos { get; set; } = 300;
        public bool AbrirVentanaApuestasAlIniciar { get; set; } = true;
    }

    public class PeticionCambiarEstadoEventoDto
    {
        public EstadoEvento Estado { get; set; }
    }

    public class PeticionGalloInicialDto
    {
        [Required]
        [StringLength(30)]
        public string NumeroAnillo { get; set; } = string.Empty;
        [Range(100, 10000)]
        public decimal PesoGramos { get; set; }
        [Required]
        [StringLength(50)]
        public string ColorPluma { get; set; } = "Giro";
        [Required]
        [StringLength(50)]
        public string TipoArma { get; set; } = "Carey";
        public EstadoSanitarioGallo EstadoSanitario { get; set; } = EstadoSanitarioGallo.Aprobado;
        [StringLength(200)]
        public string? MotivoObservacion { get; set; }
    }

    public class PeticionPagoInicialInscripcionDto
    {
        [Range(1, 8)]
        public int CantidadGallos { get; set; } = 1;
        [Required]
        [StringLength(50)]
        public string MetodoPago { get; set; } = "Efectivo";
        [StringLength(80)]
        public string? NumeroComprobante { get; set; }
        [StringLength(300)]
        public string? Observaciones { get; set; }
        [StringLength(80)]
        public string? ClaveIdempotencia { get; set; }
    }

    public class PeticionRegistrarGalponDto
    {
        [Range(1, int.MaxValue)]
        public int EventoId { get; set; }
        [Required]
        [StringLength(100)]
        public string NombreGalpon { get; set; } = string.Empty;
        [Required]
        [StringLength(100)]
        public string NombreDuenio { get; set; } = string.Empty;
        [StringLength(20)]
        public string? DocumentoIdentidad { get; set; }
        [StringLength(20)]
        public string? Telefono { get; set; }
        [StringLength(100)]
        public string Ciudad { get; set; } = "Lima";
        [StringLength(50)]
        public string Pais { get; set; } = "Perú";
        public List<PeticionGalloInicialDto> GallosIniciales { get; set; } = new();
        [Required]
        public PeticionPagoInicialInscripcionDto PagoInicial { get; set; } = new();
    }

    public class PeticionRegistrarPagoInscripcionDto
    {
        [Range(1, int.MaxValue)]
        public int EventoId { get; set; }
        [Range(1, int.MaxValue)]
        public int GalponId { get; set; }
        [Range(1, 8)]
        public int CantidadGallos { get; set; } = 1;
        [Required]
        [StringLength(50)]
        public string MetodoPago { get; set; } = "Efectivo";
        [StringLength(80)]
        public string? NumeroComprobante { get; set; }
        [StringLength(300)]
        public string? Observaciones { get; set; }
        [StringLength(80)]
        public string? ClaveIdempotencia { get; set; }
        public PeticionGalloInicialDto? GalloPorRegistrar { get; set; }
    }

    public class PagoInscripcionDto
    {
        public int Id { get; set; }
        public int EventoId { get; set; }
        public int GalponId { get; set; }
        public string CodigoTicket { get; set; } = string.Empty;
        public int CantidadGallos { get; set; }
        public decimal TarifaUnitariaSoles { get; set; }
        public decimal TotalSoles { get; set; }
        public string MetodoPago { get; set; } = "Efectivo";
        public string? NumeroComprobante { get; set; }
        public string NombrePagador { get; set; } = string.Empty;
        public string? Observaciones { get; set; }
        public DateTimeOffset FechaPago { get; set; }
        public string NombreUsuarioCobrador { get; set; } = string.Empty;
        public string NombreGalpon { get; set; } = string.Empty;
        public string NombreDuenio { get; set; } = string.Empty;
        public string? DocumentoIdentidad { get; set; }
        public string? Telefono { get; set; }
        public string Ciudad { get; set; } = string.Empty;
        public string Pais { get; set; } = "Perú";
        public List<string> AnillosGallos { get; set; } = new();
    }

    public class ResumenPagosInscripcionDto
    {
        public int EventoId { get; set; }
        public decimal TarifaInscripcionSoles { get; set; }
        public int TotalPagos { get; set; }
        public int TotalGallosPagados { get; set; }
        public decimal TotalRecaudadoSoles { get; set; }
        public Dictionary<string, decimal> RecaudacionPorMetodo { get; set; } = new();
        public List<PagoInscripcionDto> Pagos { get; set; } = new();
    }

    public class PeticionCambiarSuspensionGalponDto
    {
        public bool Suspendida { get; set; }
        [StringLength(300)]
        public string? Motivo { get; set; }
    }

    public class PeticionRegistrarGalloDto
    {
        [Range(1, int.MaxValue)]
        public int EventoId { get; set; }
        [Range(1, int.MaxValue)]
        public int GalponId { get; set; }
        [Required]
        [StringLength(30)]
        public string NumeroAnillo { get; set; } = string.Empty;
        [Range(100, 10000)]
        public decimal PesoGramos { get; set; }
        [Required]
        [StringLength(50)]
        public string ColorPluma { get; set; } = "Giro";
        [Required]
        [StringLength(50)]
        public string TipoArma { get; set; } = "Carey";
        public EstadoSanitarioGallo EstadoSanitario { get; set; } = EstadoSanitarioGallo.Aprobado;
        [StringLength(200)]
        public string? MotivoObservacion { get; set; }
    }

    public class PeticionPactoManualDto
    {
        [Range(1, int.MaxValue)]
        public int EventoId { get; set; }
        [Range(1, int.MaxValue)]
        public int GalloRojoId { get; set; }
        [Range(1, int.MaxValue)]
        public int GalloAzulId { get; set; }
        [StringLength(200)]
        public string? ObservacionPacto { get; set; }
    }

    public class PeticionPactoLibreDto
    {
        [Range(1, int.MaxValue)]
        public int EventoId { get; set; }
        [Range(1, int.MaxValue)]
        public int GalloRojoId { get; set; }
        [Range(1, int.MaxValue)]
        public int GalloAzulId { get; set; }
        [Required]
        [StringLength(200)]
        public string MotivoPactoLibre { get; set; } = string.Empty;
        [Range(0, 1000000)]
        public decimal? MontoApuestaPactadaSoles { get; set; }
    }

    public class PeticionDictamenJuezDto
    {
        public ResultadoPelea Resultado { get; set; }
        public int? GalloGanadorId { get; set; }
        [Range(0, 7200)]
        public int DuracionSegundos { get; set; } // Tiempo exacto congelado
        public MotivoFinalizacionPelea MotivoFin { get; set; } = MotivoFinalizacionPelea.LimiteTiempo;
        [StringLength(500)]
        public string? NotasJuez { get; set; }
        public int? VersionRegistro { get; set; }
    }

    public class PeticionControlRelojDto
    {
        public EstadoPelea NuevoEstado { get; set; } // EnRuedo, Pausada
        [Range(0, 7200)]
        public int SegundosTranscurridos { get; set; }
        public int? VersionRegistro { get; set; }
    }

    public class PeticionConfigurarTiempoPeleaDto
    {
        public bool SinLimiteTiempo { get; set; }
        [Range(1, 120)]
        public int? MinutosLimite { get; set; }
        public int? VersionRegistro { get; set; }
    }

    public class ElementoLeaderboardDto
    {
        public int Posicion { get; set; }
        public int GalponId { get; set; }
        public string NombreGalpon { get; set; } = string.Empty;
        public string NombreDuenio { get; set; } = string.Empty;
        public string Ciudad { get; set; } = string.Empty;
        public string Pais { get; set; } = string.Empty;
        public int PeleasDisputadas { get; set; }
        public int PeleasGanadas { get; set; }
        public int PeleasEmpatadas { get; set; }
        public int PeleasPerdidas { get; set; }
        public int PuntosTotales { get; set; }
        public int TiempoTotalVictoriaSegundos { get; set; } // Factor de desempate
        public string TiempoTotalVictoriaFormateado { get; set; } = "00:00";
        public bool EmpateTecnico { get; set; }
    }

    public class PremioEspecialDto
    {
        public string Titulo { get; set; } = string.Empty;
        public string Descripcion { get; set; } = string.Empty;
        public int PeleaId { get; set; }
        public int NumeroPelea { get; set; }
        public string NombreGalponGanadora { get; set; } = string.Empty;
        public string NombreDuenio { get; set; } = string.Empty;
        public int DuracionSegundos { get; set; }
        public string DuracionFormateada { get; set; } = "00:00";
        public string MotivoFin { get; set; } = string.Empty;
        public string MotivoFinEtiqueta { get; set; } = string.Empty;
    }

    public class ResumenLiquidacionFinancieraDto
    {
        public int TotalGallosRegistrados { get; set; }
        public decimal TarifaInscripcionSoles { get; set; }
        public decimal TotalRecaudadoInscripcionesSoles { get; set; }
        public int TotalEntradasTaquillaVendidas { get; set; }
        public int TotalBoletosAdultoTaquilla { get; set; }
        public int TotalNinosTaquilla { get; set; }
        public decimal PrecioEntradaTaquillaSoles { get; set; }
        public decimal PrecioEntradaNinoSoles { get; set; }
        public decimal TotalRecaudadoAdultosSoles { get; set; }
        public decimal TotalRecaudadoNinosSoles { get; set; }
        public decimal TotalRecaudadoTaquillaSoles { get; set; }
        public decimal TotalGeneralRecaudadoSoles { get; set; }
        public decimal PorcentajePozoPremios { get; set; }
        public decimal PozoPremiosSoles { get; set; }
        public decimal BalanceNetoOrganizacionSoles { get; set; }
        public decimal TotalComisionApuestasSoles { get; set; }
        public decimal TotalEgresosTesoreriaSoles { get; set; }
        public decimal ResultadoNetoTesoreriaSoles { get; set; }
    }

    public class PeticionRegistrarMovimientoTesoreriaDto
    {
        public TipoMovimientoTesoreria Tipo { get; set; }

        [System.ComponentModel.DataAnnotations.Required]
        [System.ComponentModel.DataAnnotations.StringLength(80)]
        public string Categoria { get; set; } = string.Empty;

        [System.ComponentModel.DataAnnotations.Required]
        [System.ComponentModel.DataAnnotations.StringLength(200)]
        public string Concepto { get; set; } = string.Empty;

        public decimal MontoSoles { get; set; }

        [System.ComponentModel.DataAnnotations.Required]
        [System.ComponentModel.DataAnnotations.StringLength(50)]
        public string MetodoPago { get; set; } = string.Empty;

        [System.ComponentModel.DataAnnotations.StringLength(80)]
        public string? NumeroComprobante { get; set; }

        [System.ComponentModel.DataAnnotations.StringLength(64)]
        public string? ClaveIdempotencia { get; set; }
    }

    public class MovimientoTesoreriaDto
    {
        public int Id { get; set; }
        public int EventoId { get; set; }
        public TipoMovimientoTesoreria Tipo { get; set; }
        public NaturalezaMovimientoTesoreria Naturaleza { get; set; } = NaturalezaMovimientoTesoreria.RegistroOriginal;
        public EstadoVigenciaMovimientoTesoreria EstadoVigencia { get; set; } = EstadoVigenciaMovimientoTesoreria.Vigente;
        public OrigenMovimientoTesoreria Origen { get; set; } = OrigenMovimientoTesoreria.CajaPropia;
        public int? MovimientoOrigenId { get; set; }
        public int? AperturaCajaId { get; set; }
        public int? PeleaId { get; set; }
        public int RaizCadenaId { get; set; }
        public int? MovimientoReemplazoId { get; set; }
        public int? MovimientoAnulacionId { get; set; }
        public bool PuedeAnularOCorregir { get; set; }
        public string Categoria { get; set; } = string.Empty;
        public string Concepto { get; set; } = string.Empty;
        public decimal MontoSoles { get; set; }
        public string MetodoPago { get; set; } = string.Empty;
        public string? NumeroComprobante { get; set; }
        public int? UsuarioResponsableId { get; set; }
        public string NombreUsuarioResponsable { get; set; } = string.Empty;
        public string? RolResponsable { get; set; }
        public DateTimeOffset FechaRegistro { get; set; }

        [JsonIgnore]
        public string? ClaveIdempotencia { get; set; }
        public string? MotivoAjuste { get; set; }
        public bool Anulado { get; set; }
        public DateTimeOffset? FechaAnulacion { get; set; }
        public string? UsuarioAnulacion { get; set; }
        public string? MotivoAnulacion { get; set; }
    }

    public class DesgloseMetodoTesoreriaDto
    {
        public string MetodoPago { get; set; } = string.Empty;
        public bool EsEfectivo { get; set; }
        public decimal IngresosSoles { get; set; }
        public decimal EgresosSoles { get; set; }
        public decimal NetoSoles { get; set; }
        public int CantidadMovimientos { get; set; }
    }

    public class DesgloseCategoriaTesoreriaDto
    {
        public TipoMovimientoTesoreria Tipo { get; set; }
        public string Categoria { get; set; } = string.Empty;
        public decimal TotalSoles { get; set; }
        public int CantidadMovimientos { get; set; }
    }

    public class AperturaCajaTesoreriaDto
    {
        public int Id { get; set; }
        public int EventoId { get; set; }
        public decimal FondoInicialEfectivoSoles { get; set; }
        public string? Observaciones { get; set; }
        public int UsuarioResponsableId { get; set; }
        public string NombreUsuarioResponsable { get; set; } = string.Empty;
        public string NombreCompletoResponsable { get; set; } = string.Empty;
        public string RolResponsable { get; set; } = string.Empty;
        public DateTimeOffset FechaApertura { get; set; }
    }

    public class PeticionAbrirCajaTesoreriaDto
    {
        [Range(0, 1000000)]
        public decimal FondoInicialEfectivoSoles { get; set; }

        [System.ComponentModel.DataAnnotations.StringLength(300)]
        public string? Observaciones { get; set; }

        [System.ComponentModel.DataAnnotations.StringLength(64)]
        public string? ClaveIdempotencia { get; set; }
    }

    public class EstadoCajaTesoreriaDto
    {
        public int EventoId { get; set; }
        public EstadoCajaTesoreria EstadoCaja { get; set; }
        public AperturaCajaTesoreriaDto? AperturaActiva { get; set; }
        public AperturaCajaTesoreriaDto? UltimaApertura { get; set; }
        public CorteCajaTesoreriaDto? UltimoCorte { get; set; }
        public decimal FondoInicialEfectivoSoles { get; set; }
        public decimal EfectivoEsperadoCajaSoles { get; set; }
        public decimal SaldoDigitalSoles { get; set; }
        public decimal SaldoTotalCajaSoles { get; set; }
        public List<AperturaCajaTesoreriaDto> Aperturas { get; set; } = new();
    }

    public class ResumenTesoreriaDto
    {
        public int EventoId { get; set; }
        public EstadoCajaTesoreria EstadoCaja { get; set; }
        public AperturaCajaTesoreriaDto? AperturaActiva { get; set; }
        public decimal FondoInicialEfectivoSoles { get; set; }
        public decimal TotalIngresosSoles { get; set; }
        public decimal TotalIngresosPropiosCajaSoles { get; set; }
        public decimal TotalEgresosSoles { get; set; }
        public decimal SaldoDisponibleSoles { get; set; }
        public decimal EfectivoEsperadoCajaSoles { get; set; }
        public decimal IngresosEfectivoVigentesSoles { get; set; }
        public decimal EgresosEfectivoVigentesSoles { get; set; }
        public decimal SaldoDigitalSoles { get; set; }
        public decimal TotalAnuladoSoles { get; set; }
        public decimal TotalReemplazadoSoles { get; set; }
        public int CantidadVigentes { get; set; }
        public int CantidadAnulados { get; set; }
        public int CantidadCorregidos { get; set; }
        public decimal TotalRecaudadoTaquillaSoles { get; set; }
        public decimal TotalComisionApuestasConciliadaSoles { get; set; }
        public decimal TotalComisionApuestasPendienteSoles { get; set; }
        public List<DesgloseMetodoTesoreriaDto> DesglosePorMetodo { get; set; } = new();
        public List<DesgloseCategoriaTesoreriaDto> DesglosePorCategoria { get; set; } = new();
        public List<MovimientoTesoreriaDto> Movimientos { get; set; } = new();
    }

    public class PeticionAnularMovimientoTesoreriaDto
    {
        [System.ComponentModel.DataAnnotations.Required]
        [System.ComponentModel.DataAnnotations.StringLength(300, MinimumLength = 10)]
        public string Motivo { get; set; } = string.Empty;

        [System.ComponentModel.DataAnnotations.StringLength(64)]
        public string? ClaveIdempotencia { get; set; }
    }

    public class PeticionCorregirMovimientoTesoreriaDto
    {
        public TipoMovimientoTesoreria Tipo { get; set; }

        [System.ComponentModel.DataAnnotations.Required]
        [System.ComponentModel.DataAnnotations.StringLength(80)]
        public string Categoria { get; set; } = string.Empty;

        [System.ComponentModel.DataAnnotations.Required]
        [System.ComponentModel.DataAnnotations.StringLength(200)]
        public string Concepto { get; set; } = string.Empty;

        public decimal MontoSoles { get; set; }

        [System.ComponentModel.DataAnnotations.Required]
        [System.ComponentModel.DataAnnotations.StringLength(50)]
        public string MetodoPago { get; set; } = string.Empty;

        [System.ComponentModel.DataAnnotations.StringLength(80)]
        public string? NumeroComprobante { get; set; }

        [System.ComponentModel.DataAnnotations.Required]
        [System.ComponentModel.DataAnnotations.StringLength(300, MinimumLength = 10)]
        public string Motivo { get; set; } = string.Empty;

        [System.ComponentModel.DataAnnotations.StringLength(64)]
        public string? ClaveIdempotencia { get; set; }
    }

    public class PeticionRegistrarCorteCajaDto
    {
        public TipoCorteCajaTesoreria TipoCorte { get; set; } = TipoCorteCajaTesoreria.Parcial;

        public decimal EfectivoContadoSoles { get; set; }

        [System.ComponentModel.DataAnnotations.StringLength(300)]
        public string? Observaciones { get; set; }

        public Dictionary<string, int>? DesgloseDenominaciones { get; set; }

        [System.ComponentModel.DataAnnotations.StringLength(64)]
        public string? ClaveIdempotencia { get; set; }
    }

    public class PeticionAclararCorteCajaDto
    {
        [System.ComponentModel.DataAnnotations.Required]
        [System.ComponentModel.DataAnnotations.StringLength(300, MinimumLength = 10)]
        public string Observaciones { get; set; } = string.Empty;

        public decimal? EfectivoRecontadoSoles { get; set; }

        [System.ComponentModel.DataAnnotations.StringLength(64)]
        public string? ClaveIdempotencia { get; set; }
    }

    public class PreviaCorteCajaDto
    {
        public int EventoId { get; set; }
        public EstadoCajaTesoreria EstadoCaja { get; set; }
        public int? AperturaCajaId { get; set; }
        public DateTimeOffset? FechaInicioPeriodo { get; set; }
        public decimal SaldoInicialEfectivoSoles { get; set; }
        public decimal IngresosEfectivoPeriodoSoles { get; set; }
        public decimal EgresosEfectivoPeriodoSoles { get; set; }
        public decimal EfectivoEsperadoSoles { get; set; }
        public decimal TotalDigitalPeriodoSoles { get; set; }
        public int CantidadMovimientosPeriodo { get; set; }
        public List<DesgloseMetodoTesoreriaDto> DesglosePorMetodoPeriodo { get; set; } = new();
    }

    public class CorteCajaTesoreriaDto
    {
        public int Id { get; set; }
        public int EventoId { get; set; }
        public TipoCorteCajaTesoreria TipoCorte { get; set; } = TipoCorteCajaTesoreria.Parcial;
        public int? AperturaCajaId { get; set; }
        public int? CorteOrigenId { get; set; }
        public decimal SaldoInicialSoles { get; set; }
        public decimal IngresosEfectivoPeriodoSoles { get; set; }
        public decimal EgresosEfectivoPeriodoSoles { get; set; }
        public decimal SaldoSistemaSoles { get; set; }
        public decimal EfectivoContadoSoles { get; set; }
        public decimal DiferenciaSoles { get; set; }
        public decimal TotalDigitalPeriodoSoles { get; set; }
        public int CantidadMovimientosPeriodo { get; set; }
        public List<DesgloseMetodoTesoreriaDto> DesgloseMetodos { get; set; } = new();
        public Dictionary<string, int>? DesgloseDenominaciones { get; set; }
        public string? Observaciones { get; set; }
        public int? UsuarioResponsableId { get; set; }
        public string NombreUsuarioResponsable { get; set; } = string.Empty;
        public string? RolResponsable { get; set; }
        public DateTimeOffset FechaCorte { get; set; }
    }

    public class BitacoraTesoreriaDto
    {
        public long Id { get; set; }
        public int EventoId { get; set; }
        public int? AperturaCajaId { get; set; }
        public string TipoAccion { get; set; } = string.Empty;
        public string EntidadAfectada { get; set; } = string.Empty;
        public int EntidadId { get; set; }
        public int? EntidadOrigenId { get; set; }
        public decimal MontoSoles { get; set; }
        public string? MetodoPago { get; set; }
        public string Detalle { get; set; } = string.Empty;
        public int UsuarioResponsableId { get; set; }
        public string NombreUsuarioResponsable { get; set; } = string.Empty;
        public string NombreCompletoResponsable { get; set; } = string.Empty;
        public string RolResponsable { get; set; } = string.Empty;
        public DateTimeOffset FechaRegistro { get; set; }
    }

    public class HistorialTesoreriaPaginadoDto
    {
        public int EventoId { get; set; }
        public int Pagina { get; set; }
        public int TamanoPagina { get; set; }
        public int TotalRegistros { get; set; }
        public int TotalPaginas { get; set; }
        public List<BitacoraTesoreriaDto> Registros { get; set; } = new();
    }

    public class DesgloseTaquillaZonaLecturaDto
    {
        public string TipoEntrada { get; set; } = string.Empty;
        public int CantidadBoletos { get; set; }
        public decimal TotalSoles { get; set; }
    }

    public class DesgloseTaquillaMetodoLecturaDto
    {
        public string MetodoPago { get; set; } = string.Empty;
        public int CantidadVentas { get; set; }
        public decimal TotalSoles { get; set; }
    }

    public class TotalesTaquillaLecturaDto
    {
        public int CantidadVentas { get; set; }
        public int TotalBoletosVendidos { get; set; }
        public int TotalBoletosAdulto { get; set; }
        public int TotalNinos { get; set; }
        public decimal TotalRecaudadoAdultosSoles { get; set; }
        public decimal TotalRecaudadoNinosSoles { get; set; }
        public decimal TotalRecaudadoSoles { get; set; }
        public List<DesgloseTaquillaZonaLecturaDto> PorZona { get; set; } = new();
        public List<DesgloseTaquillaMetodoLecturaDto> PorMetodo { get; set; } = new();
    }

    public class TotalesInscripcionesLecturaDto
    {
        public int TotalGalponesRegistradas { get; set; }
        public int TotalGalponesActivas { get; set; }
        public int TotalGalponesSuspendidas { get; set; }
        public int TotalGallosRegistrados { get; set; }
        public int TotalGallosAprobados { get; set; }
        public decimal TarifaInscripcionSoles { get; set; }
        public decimal TotalRecaudadoInscripcionesSoles { get; set; }
        public decimal PorcentajePozoPremios { get; set; }
        public decimal PozoPremiosEstimadoSoles { get; set; }
    }

    public class ComisionPeleaLecturaDto
    {
        public int PeleaId { get; set; }
        public int NumeroPelea { get; set; }
        public string NombreGalponRoja { get; set; } = string.Empty;
        public string NombreGalponAzul { get; set; } = string.Empty;
        public decimal TotalAportadoSoles { get; set; }
        public decimal ComisionRetenidaSoles { get; set; }
        public bool ConciliadaConTesoreria { get; set; }
    }

    public class TotalesApuestasLecturaDto
    {
        public int TotalAportesVigentes { get; set; }
        public decimal TotalAportadoSoles { get; set; }
        public decimal PozoCasadoTotalSoles { get; set; }
        public decimal TotalPremiosPagadosSoles { get; set; }
        public decimal TotalDevolucionesSoles { get; set; }
        public decimal TotalPendienteEntregaSoles { get; set; }
        public decimal TotalComisionRetenidaSoles { get; set; }
        public decimal TotalComisionConciliadaSoles { get; set; }
        public decimal TotalComisionPendienteSoles { get; set; }
        public List<ComisionPeleaLecturaDto> DetallePeleas { get; set; } = new();
    }

    public class TotalesSistemaLecturaDto
    {
        public int EventoId { get; set; }
        public string NombreEvento { get; set; } = string.Empty;
        public EstadoEvento EstadoEvento { get; set; }
        public DateTimeOffset FechaConsulta { get; set; }
        public TotalesTaquillaLecturaDto Taquilla { get; set; } = new();
        public TotalesInscripcionesLecturaDto Inscripciones { get; set; } = new();
        public TotalesApuestasLecturaDto Apuestas { get; set; } = new();
        public decimal TotalBrutoSistemaSoles { get; set; }
        public decimal BalanceNetoReferencialSoles { get; set; }
    }

    public class ReporteConsolidadoTesoreriaDto
    {
        public int EventoId { get; set; }
        public int NumeroEvento { get; set; }
        public string NombreEvento { get; set; } = string.Empty;
        public DateTimeOffset FechaEvento { get; set; }
        public EstadoEvento EstadoEvento { get; set; }
        public string NombreEmpresa { get; set; } = string.Empty;
        public DateTimeOffset FechaGeneracion { get; set; }
        public string GeneradoPor { get; set; } = string.Empty;
        public EstadoCajaTesoreriaDto EstadoCaja { get; set; } = new();
        public ResumenTesoreriaDto ResumenCaja { get; set; } = new();
        public TotalesSistemaLecturaDto TotalesSistema { get; set; } = new();
        public List<CorteCajaTesoreriaDto> Cortes { get; set; } = new();
        public decimal DiferenciaAcumuladaCortesSoles { get; set; }
        public int TotalAccionesHistorial { get; set; }
    }

    public class ActaFinalEventoDto
    {
        public EventoGallera Evento { get; set; } = null!;
        public List<ElementoLeaderboardDto> CuadroHonor { get; set; } = new();
        public PremioEspecialDto? PeleaMasRapida { get; set; }
        public List<PeleaCombate> HistorialPeleas { get; set; } = new();
        public List<PeleaCombate> PeleasPactadasLibres { get; set; } = new();
        public ResumenLiquidacionFinancieraDto Liquidacion { get; set; } = null!;
        public DateTimeOffset FechaEmision { get; set; } = DateTimeOffset.UtcNow;
    }

    public class ResultadoCotejoDto
    {
        public List<PeleaCombate> PeleasGeneradas { get; set; } = new();
        public List<GalloCombate> GallosSinPareja { get; set; } = new();
        public int TotalGallosEmparejados { get; set; }
        public int TotalPeleas { get; set; }
        public decimal ToleranciaAplicadaGramos { get; set; }
        public Dictionary<int, string>? MotivosSinPareja { get; set; }
    }

    public class PeticionReordenarPeleasDto
    {
        public List<int> OrdenPeleaIds { get; set; } = new();
    }

    // ==========================================
    // DTOs de Autenticación, Empresa y Usuarios (RBAC)
    // ==========================================
    public class PeticionLoginDto
    {
        [StringLength(30)]
        public string? CodigoColiseo { get; set; }
        [Required]
        [StringLength(150)]
        public string NombreUsuario { get; set; } = string.Empty;
        [Required]
        [StringLength(128)]
        public string Clave { get; set; } = string.Empty;
        [StringLength(64)]
        public string? DispositivoId { get; set; }
        [StringLength(120)]
        public string? EtiquetaDispositivo { get; set; }
    }

    public class OpcionColiseoAccesoDto
    {
        public string CodigoColiseo { get; set; } = string.Empty;
        public string NombreEmpresa { get; set; } = string.Empty;
        public string Ciudad { get; set; } = string.Empty;
        public string RolEtiqueta { get; set; } = string.Empty;
    }

    public class PeticionRegistrarAccesoRapidoDto
    {
        public string DispositivoId { get; set; } = string.Empty;
        public string? EtiquetaDispositivo { get; set; }
    }

    public class RespuestaAccesoRapidoDto
    {
        public string TokenAccesoRapido { get; set; } = string.Empty;
        public DateTimeOffset FechaExpiracionUtc { get; set; }
    }

    public class PeticionIniciarSesionRapidaDto
    {
        public string DispositivoId { get; set; } = string.Empty;
        public string TokenAccesoRapido { get; set; } = string.Empty;
        public string? EtiquetaDispositivo { get; set; }
    }

    public class PeticionRevocarAccesoRapidoDto
    {
        public string DispositivoId { get; set; } = string.Empty;
        public string TokenAccesoRapido { get; set; } = string.Empty;
    }

    public class RespuestaLoginDto
    {
        public string Token { get; set; } = string.Empty;
        public int Id { get; set; }
        public int EmpresaId { get; set; }
        public string NombreEmpresa { get; set; } = string.Empty;
        public string CodigoColiseo { get; set; } = string.Empty;
        public string NombreUsuario { get; set; } = string.Empty;
        public string NombreCompleto { get; set; } = string.Empty;
        public string? CorreoElectronico { get; set; }
        public string? FotoPerfilUrl { get; set; }
        public string ProveedorAutenticacion { get; set; } = "Local";
        public RolUsuario Rol { get; set; }
        public int NivelJerarquico => JerarquiaRoles.ObtenerNivelJerarquico(Rol);
        public string RolEtiqueta => JerarquiaRoles.ObtenerEtiquetaRol(Rol);
    }

    public class PeticionCrearUsuarioDto
    {
        [StringLength(50)]
        public string NombreUsuario { get; set; } = string.Empty;
        [Required]
        [StringLength(120)]
        public string NombreCompleto { get; set; } = string.Empty;
        // La clave es opcional cuando se activa EnviarInvitacionCorreo:
        // el trabajador define su propia clave desde el enlace de activación.
        [StringLength(128)]
        public string Clave { get; set; } = string.Empty;
        public RolUsuario Rol { get; set; } = RolUsuario.JuezPelea;
        public int? EventoId { get; set; }
        [StringLength(20)]
        public string? DocumentoIdentidad { get; set; }
        [StringLength(20)]
        public string? Telefono { get; set; }
        [EmailAddress]
        [StringLength(150)]
        public string? CorreoElectronico { get; set; }
        // Cuando es true el backend envía correo de invitación con enlace seguro
        public bool EnviarInvitacionCorreo { get; set; }
    }

    public class PeticionActualizarUsuarioDto
    {
        [Required]
        [StringLength(120)]
        public string NombreCompleto { get; set; } = string.Empty;
        public RolUsuario Rol { get; set; }
        public int? EventoId { get; set; }
        [StringLength(20)]
        public string? DocumentoIdentidad { get; set; }
        [StringLength(20)]
        public string? Telefono { get; set; }
        [EmailAddress]
        [StringLength(150)]
        public string? CorreoElectronico { get; set; }
    }

    public class PeticionCambiarClaveUsuarioDto
    {
        [Required]
        [StringLength(128, MinimumLength = 6)]
        public string NuevaClave { get; set; } = string.Empty;
    }

    public class UsuarioDto
    {
        public int Id { get; set; }
        public int EmpresaId { get; set; }
        public int? EventoId { get; set; }
        public string? NombreEvento { get; set; }
        public string? OrigenRegistro { get; set; }
        public DateTimeOffset? FechaVinculacionClerk { get; set; }
        public string NombreUsuario { get; set; } = string.Empty;
        public string NombreCompleto { get; set; } = string.Empty;
        public string? DocumentoIdentidad { get; set; }
        public string? Telefono { get; set; }
        public string? CorreoElectronico { get; set; }
        public string? FotoPerfilUrl { get; set; }
        public string ProveedorAutenticacion { get; set; } = "Local";
        public RolUsuario Rol { get; set; }
        public int NivelJerarquico => JerarquiaRoles.ObtenerNivelJerarquico(Rol);
        public string RolEtiqueta => JerarquiaRoles.ObtenerEtiquetaRol(Rol);
        public bool Activo { get; set; }
        public DateTime FechaCreacion { get; set; }
        public DateTime? UltimoAcceso { get; set; }
        public bool TieneCodigoRecuperacionVigente { get; set; }
        // Datos de invitación (disponibles solo cuando el usuario fue invitado por correo)
        public string? EstadoInvitacion { get; set; }
        public DateTimeOffset? FechaUltimoEnvioInvitacion { get; set; }
        public bool InvitacionPendiente { get; set; }
    }

    // ==========================================
    // DTOs de Invitaciones por Correo
    // ==========================================

    /// <summary>
    /// Datos públicos de una invitación válida. Se devuelve en la pantalla
    /// /aceptar-invitacion?token=... sin exponer información sensible.
    /// </summary>
    public class DetalleInvitacionPublicaDto
    {
        public string NombreColiseo { get; set; } = string.Empty;
        public string CodigoColiseo { get; set; } = string.Empty;
        public int? EventoId { get; set; }
        public string? NombreEvento { get; set; }
        public string RolEtiqueta { get; set; } = string.Empty;
        public string NombreUsuario { get; set; } = string.Empty;
        public string NombreCompleto { get; set; } = string.Empty;
        public DateTimeOffset FechaExpiracion { get; set; }
        public bool EstaVigente { get; set; }
    }

    /// <summary>
    /// Payload para que el galponjador active su cuenta desde el enlace de correo.
    /// </summary>
    public class PeticionAceptarInvitacionDto
    {
        [System.ComponentModel.DataAnnotations.Required]
        [System.ComponentModel.DataAnnotations.StringLength(256)]
        public string Token { get; set; } = string.Empty;

        [System.ComponentModel.DataAnnotations.Required]
        [System.ComponentModel.DataAnnotations.StringLength(128, MinimumLength = 6, ErrorMessage = "La contraseña debe tener entre 6 y 128 caracteres.")]
        public string NuevaClave { get; set; } = string.Empty;

        [System.ComponentModel.DataAnnotations.StringLength(64)]
        public string? DispositivoId { get; set; }
        [System.ComponentModel.DataAnnotations.StringLength(120)]
        public string? EtiquetaDispositivo { get; set; }
    }

    /// <summary>
    /// Respuesta al crear un usuario con invitación por correo.
    /// El usuario se crea aunque el correo falle.
    /// </summary>
    public class RespuestaCrearUsuarioConInvitacionDto
    {
        public UsuarioDto Usuario { get; set; } = default!;
        public bool InvitacionEnviada { get; set; }
        public string? ErrorCorreo { get; set; }
    }

    public class PeticionActualizarMiPerfilDto
    {
        [Required]
        [StringLength(120)]
        public string NombreCompleto { get; set; } = string.Empty;
        [StringLength(20)]
        public string? DocumentoIdentidad { get; set; }
        [StringLength(20)]
        public string? Telefono { get; set; }
        [EmailAddress]
        [StringLength(150)]
        public string? CorreoElectronico { get; set; }
    }

    public class PeticionActualizarSolicitudDuenioDto
    {
        [Required]
        [RegularExpression(@"^\d{8}$", ErrorMessage = "El DNI debe tener exactamente 8 dígitos.")]
        public string DocumentoIdentidad { get; set; } = string.Empty;

        [Required]
        [RegularExpression(@"^9\d{8}$", ErrorMessage = "El celular debe tener 9 dígitos e iniciar con 9.")]
        public string Telefono { get; set; } = string.Empty;

        [Required]
        [StringLength(150, MinimumLength = 3)]
        public string NombreComercial { get; set; } = string.Empty;

        [StringLength(80)]
        public string Ciudad { get; set; } = "Lima";

        [RegularExpression(@"^\d{11}$", ErrorMessage = "El RUC debe tener exactamente 11 dígitos.")]
        public string? Ruc { get; set; }

        [RegularExpression(@"^9\d{8}$", ErrorMessage = "El celular de contacto debe tener 9 dígitos e iniciar con 9.")]
        public string? TelefonoEmpresa { get; set; }

        [StringLength(300)]
        public string? NotaSolicitudDuenio { get; set; }
    }

    public class PeticionCambiarMiClaveDto
    {
        [Required]
        [StringLength(128)]
        public string ClaveActual { get; set; } = string.Empty;
        [Required]
        [StringLength(128, MinimumLength = 6)]
        public string NuevaClave { get; set; } = string.Empty;
    }

    public class RespuestaCodigoRecuperacionDto
    {
        public string CodigoRecuperacion { get; set; } = string.Empty;
        public DateTimeOffset ExpiraUtc { get; set; }
        public string Mensaje { get; set; } = string.Empty;
    }

    public class PeticionRecuperarClaveDto
    {
        [StringLength(30)]
        public string? CodigoColiseo { get; set; }
        [Required]
        [StringLength(150)]
        public string NombreUsuario { get; set; } = string.Empty;
        [Required]
        [StringLength(40)]
        public string CodigoRecuperacion { get; set; } = string.Empty;
        [Required]
        [StringLength(128, MinimumLength = 6)]
        public string NuevaClave { get; set; } = string.Empty;
    }

    public class PeticionCongelarPuestoDto
    {
        public RolUsuario Rol { get; set; }
        public bool Congelado { get; set; }
        [Required]
        [StringLength(300, MinimumLength = 5)]
        public string Motivo { get; set; } = string.Empty;
    }

    public class PeticionBlindarEventoDto
    {
        public bool Blindado { get; set; }
        [Required]
        [StringLength(300, MinimumLength = 5)]
        public string Motivo { get; set; } = string.Empty;
    }

    public class EstadoGobiernoEmpresaDto
    {
        public List<RolUsuario> PuestosCongelados { get; set; } = new();
        public int? EventoId { get; set; }
        public string? NombreEvento { get; set; }
        public EstadoEvento? EstadoEvento { get; set; }
        public bool EventoBlindadoPorDuenio { get; set; }
        public List<UsuarioDto> PersonalSubordinado { get; set; } = new();
        public List<RegistroAuditoriaDto> IntervencionesRecientes { get; set; } = new();
    }

    public class PeticionRegistrarEmpresaDto
    {
        [Required]
        [StringLength(150, MinimumLength = 3)]
        public string NombreComercial { get; set; } = string.Empty;
        [StringLength(180)]
        public string? RazonSocial { get; set; }
        [StringLength(11)]
        public string? Ruc { get; set; }
        [Required]
        [StringLength(80)]
        public string Ciudad { get; set; } = "Lima";
        [StringLength(200)]
        public string? Direccion { get; set; }
        [StringLength(25)]
        public string? TelefonoEmpresa { get; set; }
        [EmailAddress]
        [StringLength(150)]
        public string? CorreoEmpresa { get; set; }
        [Required]
        [StringLength(120, MinimumLength = 3)]
        public string NombreCompletoDuenio { get; set; } = string.Empty;
        [StringLength(20)]
        public string? DocumentoIdentidadDuenio { get; set; }
        [StringLength(25)]
        public string? TelefonoDuenio { get; set; }
        [Required]
        [StringLength(40, MinimumLength = 3)]
        public string NombreUsuarioDuenio { get; set; } = string.Empty;
        [Required]
        [StringLength(128, MinimumLength = 6)]
        public string ClaveDuenio { get; set; } = string.Empty;
    }

    public class PeticionSincronizarClerkDto
    {
        public string TokenClerk { get; set; } = string.Empty;
        public string? TokenInvitacion { get; set; }
        public string? CodigoColiseo { get; set; }
        public string? DispositivoId { get; set; }
        public string? EtiquetaDispositivo { get; set; }
        public string? NombreComercial { get; set; }
        public string? RazonSocial { get; set; }
        public string? Ruc { get; set; }
        public string? Ciudad { get; set; }
        public string? Direccion { get; set; }
        public string? TelefonoEmpresa { get; set; }
        public string? NombreCompletoDuenio { get; set; }
        public string? DocumentoIdentidadDuenio { get; set; }
        public string? TelefonoDuenio { get; set; }
        public string? CorreoRespaldo { get; set; }
        public string? FotoPerfilUrlRespaldo { get; set; }
    }

    public class RespuestaSincronizarClerkDto
    {
        public bool RequiereCompletarEmpresa { get; set; }
        public bool EsUsuarioNuevo { get; set; }
        public string? ClerkUsuarioId { get; set; }
        public string? CorreoDetectado { get; set; }
        public string? NombreDetectado { get; set; }
        public string? FotoPerfilUrl { get; set; }
        public RespuestaLoginDto? Sesion { get; set; }
    }

    public class EmpresaColiseoDto
    {
        public int Id { get; set; }
        public string CodigoAcceso { get; set; } = string.Empty;
        public string NombreComercial { get; set; } = string.Empty;
        public string? RazonSocial { get; set; }
        public string? Ruc { get; set; }
        public string Ciudad { get; set; } = "Lima";
        public string? Direccion { get; set; }
        public string? Telefono { get; set; }
        public string? CorreoContacto { get; set; }
        public bool Activa { get; set; }
        public DateTimeOffset FechaRegistro { get; set; }
        public int TotalEventos { get; set; }
        public int TotalUsuariosActivos { get; set; }
    }

    public class PeticionActualizarEmpresaDto
    {
        [Required]
        [StringLength(150, MinimumLength = 3)]
        public string NombreComercial { get; set; } = string.Empty;
        [StringLength(180)]
        public string? RazonSocial { get; set; }
        [StringLength(11)]
        public string? Ruc { get; set; }
        [Required]
        [StringLength(80)]
        public string Ciudad { get; set; } = "Lima";
        [StringLength(200)]
        public string? Direccion { get; set; }
        [StringLength(25)]
        public string? Telefono { get; set; }
        [EmailAddress]
        [StringLength(150)]
        public string? CorreoContacto { get; set; }
    }

    // ==========================================
    // DTOs de Taquilla y Control de Entrada
    // ==========================================
    public class PeticionVentaTaquillaDto
    {
        public int EventoId { get; set; }
        [Required]
        [StringLength(64, MinimumLength = 16)]
        public string ClaveIdempotencia { get; set; } = string.Empty;
        // General | Estandar | Balcon
        [Required]
        [StringLength(30)]
        public string TipoEntrada { get; set; } = "General";
        [Range(1, 500)]
        public int CantidadBoletos { get; set; } = 1;
        [Range(0, 500)]
        public int CantidadNinos { get; set; }
        [Required]
        [StringLength(50)]
        public string MetodoPago { get; set; } = "Efectivo"; // Efectivo, Yape, Plin, Tarjeta
        [StringLength(80)]
        public string? NumeroComprobante { get; set; }
        [Required]
        [StringLength(500)]
        public string NombreComprador { get; set; } = string.Empty;
    }

    public class PeticionActualizarTarifasTaquillaDto
    {
        [Range(0.01, 10000)]
        public decimal PrecioEntradaTaquillaSoles { get; set; }

        [Range(0, 10000)]
        public decimal PrecioEntradaNinoSoles { get; set; }

        // Zonas opcionales: 0 = zona no disponible
        [Range(0, 10000)]
        public decimal PrecioEntradaEstandarSoles { get; set; } = 0m;

        [Range(0, 10000)]
        public decimal PrecioEntradaBalconSoles { get; set; } = 0m;
    }

    public class ResumenTaquillaDto
    {
        public int EventoId { get; set; }
        public int TotalBoletosVendidos { get; set; }
        public decimal TotalRecaudadoSoles { get; set; }
        public Dictionary<string, int> BoletosPorTipo { get; set; } = new();
        public Dictionary<string, decimal> RecaudacionPorMetodo { get; set; } = new();
        public List<VentaTaquilla> Ventas { get; set; } = new();
    }

    // ==========================================
    // DTOs de Pantalla TV en Vivo
    // ==========================================
    public class PeleaMasRapidaTvDto
    {
        public int NumeroPelea { get; set; }
        public string NombreGalpon { get; set; } = string.Empty;
        public string NombreDuenio { get; set; } = string.Empty;
        public int DuracionSegundos { get; set; }
        public string DuracionFormateada { get; set; } = "00:00";
        public string MotivoFinEtiqueta { get; set; } = string.Empty;
        public List<int> EmpatesAdicionales { get; set; } = new();
    }

    public class DatosTvEnVivoDto
    {
        public EventoGallera Evento { get; set; } = null!;
        public PeleaCombate? PeleaActual { get; set; }
        public PeleaCombate? PeleaSiguiente { get; set; }
        public PeleaCombate? PeleaEnPreparacion { get; set; }
        public PeleaCombate? UltimaPeleaFinalizada { get; set; }
        public VentanaApuestasEstadoDto? VentanaApuestas { get; set; }
        public List<ElementoLeaderboardDto> TopLeaderboard { get; set; } = new();
        public PeleaMasRapidaTvDto? PeleaMasRapida { get; set; }
        public int TotalPeleasTorneo { get; set; }
        public int TotalPeleasFinalizadas { get; set; }
        public int TotalPeleasPactadasLibres { get; set; }
    }

    // ==========================================
    // DTOs de la Pantalla TV pública (sin datos sensibles: ni DNI, ni teléfonos,
    // ni tarifas, caja, comisiones o datos internos de la empresa)
    // ==========================================

    public class VentanaApuestasTvPublicaDto
    {
        public EstadoVentanaApuestas Estado { get; set; } = EstadoVentanaApuestas.SinAbrir;
        public string EstadoEtiqueta { get; set; } = "Sin abrir";
        public int? PeleaId { get; set; }
        public int? NumeroPelea { get; set; }
        public string? NombreGalponRoja { get; set; }
        public string? NombreGalponAzul { get; set; }
        public int DuracionSegundos { get; set; }
        public DateTimeOffset? FechaInicioUtc { get; set; }
        public DateTimeOffset? FechaFinProgramadaUtc { get; set; }
        public int SegundosRestantes { get; set; }
        public bool EnCuentaRegresiva { get; set; }
        public bool SinLimiteTiempo { get; set; }
        public bool PagosBloqueados { get; set; }
        public string MensajeEstado { get; set; } = string.Empty;
    }

    public class DatosTvPublicoDto
    {
        public EventoTvPublicoDto Evento { get; set; } = new();
        public EstadoEvento EstadoEvento { get; set; }
        public bool HayPeleaEnEjecucion { get; set; }
        public PeleaTvPublicaDto? PeleaActual { get; set; }
        public PeleaTvPublicaDto? PeleaSiguiente { get; set; }
        public PeleaTvPublicaDto? PeleaEnPreparacion { get; set; }
        public PeleaTvPublicaDto? UltimaPeleaFinalizada { get; set; }
        public VentanaApuestasTvPublicaDto? VentanaApuestas { get; set; }
        public List<ElementoRankingTvPublicoDto> TopLeaderboard { get; set; } = new();
        public PeleaMasRapidaTvDto? PeleaMasRapida { get; set; }
        public int TotalPeleasTorneo { get; set; }
        public int TotalPeleasFinalizadas { get; set; }
        public int TotalPeleasOficiales { get; set; }
        public int PeleasOficialesConcluidas { get; set; }
    }

    public class EventoTvPublicoDto
    {
        public int Id { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string CodigoPublico { get; set; } = string.Empty;
        public EstadoEvento Estado { get; set; }
        public int TiempoLimiteSegundos { get; set; }
    }

    public class PeleaTvPublicaDto
    {
        public int Id { get; set; }
        public int NumeroPelea { get; set; }
        public EstadoPelea Estado { get; set; }
        public TipoPelea TipoPelea { get; set; }
        public ResultadoPelea Resultado { get; set; }
        public MotivoFinalizacionPelea MotivoFin { get; set; }
        public int DuracionSegundos { get; set; }
        public bool SinLimiteTiempo { get; set; }
        public int? TiempoLimitePersonalizadoSegundos { get; set; }
        public DateTimeOffset? FechaFinalizacion { get; set; }
        public decimal? MontoApuestaPactadaSoles { get; set; }
        public GalloTvPublicoDto? GalloRojo { get; set; }
        public GalloTvPublicoDto? GalloAzul { get; set; }
    }

    public class GalloTvPublicoDto
    {
        public string NumeroAnillo { get; set; } = string.Empty;
        public string CasillaJaula { get; set; } = string.Empty;
        public decimal PesoGramos { get; set; }
        public string ColorPluma { get; set; } = string.Empty;
        public string TipoArma { get; set; } = string.Empty;
        public GalponTvPublicaDto? Galpon { get; set; }
    }

    public class GalponTvPublicaDto
    {
        public string NombreGalpon { get; set; } = string.Empty;
        public string NombreDuenio { get; set; } = string.Empty;
        public string Ciudad { get; set; } = string.Empty;
        public string Pais { get; set; } = string.Empty;
    }

    public class ElementoRankingTvPublicoDto
    {
        public int Posicion { get; set; }
        public int GalponId { get; set; }
        public string NombreGalpon { get; set; } = string.Empty;
        public string NombreDuenio { get; set; } = string.Empty;
        public string Ciudad { get; set; } = string.Empty;
        public string Pais { get; set; } = string.Empty;
        public int PeleasDisputadas { get; set; }
        public int PeleasGanadas { get; set; }
        public int PeleasEmpatadas { get; set; }
        public int PeleasPerdidas { get; set; }
        public int PuntosTotales { get; set; }
        public int TiempoTotalVictoriaSegundos { get; set; }
        public string TiempoTotalVictoriaFormateado { get; set; } = "00:00";
        public bool EsEmpateTecnico { get; set; }
    }

    // ==========================================
    // DTOs de Apuestas P2P (Intermediación y Emparejamiento)
    // ==========================================
    public class PeticionRegistrarAporteDto
    {
        public int EventoId { get; set; }
        public int PeleaId { get; set; }
        public LadoApuesta Lado { get; set; }

        [System.ComponentModel.DataAnnotations.Required]
        [System.ComponentModel.DataAnnotations.StringLength(120)]
        public string NombreApostador { get; set; } = string.Empty;

        [System.ComponentModel.DataAnnotations.StringLength(20)]
        public string? DocumentoIdentidad { get; set; }

        [System.ComponentModel.DataAnnotations.StringLength(25)]
        public string? Telefono { get; set; }

        [System.ComponentModel.DataAnnotations.Range(1, 1000000)]
        public decimal MontoSoles { get; set; }

        [System.ComponentModel.DataAnnotations.Required]
        [System.ComponentModel.DataAnnotations.StringLength(50)]
        public string MetodoPago { get; set; } = "Efectivo";

        [System.ComponentModel.DataAnnotations.StringLength(80)]
        public string? NumeroComprobante { get; set; }

        [System.ComponentModel.DataAnnotations.StringLength(64)]
        public string? ClaveIdempotencia { get; set; }

        [System.ComponentModel.DataAnnotations.StringLength(500)]
        public string? Notas { get; set; }

        public int? AporteContraparteId { get; set; }

        public bool SoloContraAporteElegido { get; set; } = false;

        public int? GalponId { get; set; }

        public int? VentaTaquillaId { get; set; }
    }

    public class PeticionParticipantePactoDto
    {
        [System.ComponentModel.DataAnnotations.Required]
        [System.ComponentModel.DataAnnotations.StringLength(120)]
        public string NombreApostador { get; set; } = string.Empty;

        [System.ComponentModel.DataAnnotations.StringLength(20)]
        public string? DocumentoIdentidad { get; set; }

        [System.ComponentModel.DataAnnotations.StringLength(25)]
        public string? Telefono { get; set; }

        [System.ComponentModel.DataAnnotations.Range(1, 1000000)]
        public decimal MontoSoles { get; set; }

        [System.ComponentModel.DataAnnotations.Required]
        [System.ComponentModel.DataAnnotations.StringLength(50)]
        public string MetodoPago { get; set; } = "Efectivo";

        [System.ComponentModel.DataAnnotations.StringLength(80)]
        public string? NumeroComprobante { get; set; }

        [System.ComponentModel.DataAnnotations.StringLength(500)]
        public string? Notas { get; set; }

        public int? GalponId { get; set; }

        public int? VentaTaquillaId { get; set; }
    }

    public class PeticionRegistrarPactoDirectoDto
    {
        [System.ComponentModel.DataAnnotations.Required]
        public PeticionParticipantePactoDto Rojo { get; set; } = new();

        [System.ComponentModel.DataAnnotations.Required]
        public PeticionParticipantePactoDto Azul { get; set; } = new();

        public bool EsGabela { get; set; } = false;

        [System.ComponentModel.DataAnnotations.StringLength(64)]
        public string? ClaveIdempotencia { get; set; }

        [System.ComponentModel.DataAnnotations.StringLength(500)]
        public string? Notas { get; set; }
    }

    public class PeticionRegistrarPactoGrupalDto
    {
        [System.ComponentModel.DataAnnotations.Required]
        public List<PeticionParticipantePactoDto> ParticipantesRojo { get; set; } = new();

        [System.ComponentModel.DataAnnotations.Required]
        public List<PeticionParticipantePactoDto> ParticipantesAzul { get; set; } = new();

        [System.ComponentModel.DataAnnotations.StringLength(64)]
        public string? ClaveIdempotencia { get; set; }

        [System.ComponentModel.DataAnnotations.StringLength(500)]
        public string? Notas { get; set; }
    }

    public class PeticionAnularPactoDto
    {
        [System.ComponentModel.DataAnnotations.StringLength(300)]
        public string? Motivo { get; set; }
    }

    public class PeticionAbrirVentanaApuestasDto
    {
        [System.ComponentModel.DataAnnotations.Range(300, 600)]
        public int? DuracionSegundos { get; set; }
    }

    public class PeticionCerrarVentanaApuestasDto
    {
        [System.ComponentModel.DataAnnotations.StringLength(250)]
        public string? Motivo { get; set; }
    }

    public class VentanaApuestasEstadoDto
    {
        public int? Id { get; set; }
        public int EventoId { get; set; }
        public int? PeleaId { get; set; }
        public int? NumeroPelea { get; set; }
        public string? NombreGalponRoja { get; set; }
        public string? NombreGalponAzul { get; set; }
        public EstadoVentanaApuestas Estado { get; set; } = EstadoVentanaApuestas.SinAbrir;
        public string EstadoEtiqueta => ReglasElegibilidadGallo.ObtenerEtiquetaEstadoVentana(Estado);
        public int DuracionSegundos { get; set; }
        public DateTimeOffset? FechaInicioUtc { get; set; }
        public DateTimeOffset? FechaFinProgramadaUtc { get; set; }
        public DateTimeOffset? FechaCierreRealUtc { get; set; }
        public int SegundosRestantes { get; set; }
        public bool EstaAbiertaVigente { get; set; }
        public bool EnCuentaRegresiva { get; set; }
        public bool SinLimiteTiempo { get; set; }
        public bool PagosBloqueados { get; set; }
        public string? NombreUsuarioApertura { get; set; }
        public string? NombreUsuarioCuentaRegresiva { get; set; }
        public string? NombreUsuarioCierre { get; set; }
        public string? MotivoCierre { get; set; }
    }

    public class PeticionIniciarCierreApuestasDto
    {
        [Range(60, 600)]
        public int? DuracionSegundos { get; set; }
    }

    public class PeticionRegistrarPactoDueniosDto
    {
        /// <summary>
        /// Si se indica PeleaId, el pacto se registra sobre esa pelea Programada existente.
        /// Si es null, se crea una pelea PactadaLibre con los dos gallos elegibles indicados.
        /// </summary>
        public int? PeleaId { get; set; }

        public int GalloRojoId { get; set; }

        public int GalloAzulId { get; set; }

        [System.ComponentModel.DataAnnotations.Range(1, 10000000)]
        public decimal MontoRojoSoles { get; set; }

        [System.ComponentModel.DataAnnotations.Range(1, 10000000)]
        public decimal MontoAzulSoles { get; set; }

        public bool EsGabela { get; set; } = false;

        [System.ComponentModel.DataAnnotations.Required]
        [System.ComponentModel.DataAnnotations.StringLength(50)]
        public string MetodoPagoRojo { get; set; } = "Efectivo";

        [System.ComponentModel.DataAnnotations.StringLength(80)]
        public string? NumeroComprobanteRojo { get; set; }

        [System.ComponentModel.DataAnnotations.Required]
        [System.ComponentModel.DataAnnotations.StringLength(50)]
        public string MetodoPagoAzul { get; set; } = "Efectivo";

        [System.ComponentModel.DataAnnotations.StringLength(80)]
        public string? NumeroComprobanteAzul { get; set; }

        [System.ComponentModel.DataAnnotations.StringLength(250)]
        public string? MotivoPacto { get; set; }

        [System.ComponentModel.DataAnnotations.StringLength(64)]
        public string? ClaveIdempotencia { get; set; }

        [System.ComponentModel.DataAnnotations.StringLength(500)]
        public string? Notas { get; set; }
    }

    public class PeticionConfirmarCustodiaPactoDto
    {
        [System.ComponentModel.DataAnnotations.Required]
        [System.ComponentModel.DataAnnotations.StringLength(50)]
        public string MetodoPagoRojo { get; set; } = "Efectivo";

        [System.ComponentModel.DataAnnotations.StringLength(80)]
        public string? NumeroComprobanteRojo { get; set; }

        [System.ComponentModel.DataAnnotations.Required]
        [System.ComponentModel.DataAnnotations.StringLength(50)]
        public string MetodoPagoAzul { get; set; } = "Efectivo";

        [System.ComponentModel.DataAnnotations.StringLength(80)]
        public string? NumeroComprobanteAzul { get; set; }

        [System.ComponentModel.DataAnnotations.StringLength(500)]
        public string? Notas { get; set; }
    }

    public class PeticionReingresoGalloDto
    {
        [System.ComponentModel.DataAnnotations.Range(100, 10000)]
        public decimal? PesoVerificadoGramos { get; set; }

        [System.ComponentModel.DataAnnotations.Required]
        [System.ComponentModel.DataAnnotations.StringLength(300)]
        public string Motivo { get; set; } = string.Empty;
    }

    public class ReingresoGalloDto
    {
        public int Id { get; set; }
        public int EventoId { get; set; }
        public int GalloId { get; set; }
        public int GalponId { get; set; }
        public string NumeroAnillo { get; set; } = string.Empty;
        public string NombreGalpon { get; set; } = string.Empty;
        public int NumeroParticipacionAutorizada { get; set; }
        public decimal PesoVerificadoGramos { get; set; }
        public string Motivo { get; set; } = string.Empty;
        public string NombreUsuarioAutorizador { get; set; } = string.Empty;
        public DateTimeOffset FechaAutorizacionUtc { get; set; }
    }

    public class AporteApuestaDto
    {
        public int Id { get; set; }
        public int EventoId { get; set; }
        public int PeleaId { get; set; }
        public int NumeroPelea { get; set; }
        public int? PactoApuestaId { get; set; }
        public string? CodigoPacto { get; set; }
        public ModalidadApuesta ModalidadRegistro { get; set; }
        public string ModalidadRegistroEtiqueta => MotorCalculoApuestas.ObtenerEtiquetaModalidadApuesta(ModalidadRegistro);
        public CategoriaApuesta CategoriaApuesta { get; set; } = CategoriaApuesta.VentanaPublica;
        public int? GalponId { get; set; }
        public int? VentaTaquillaId { get; set; }
        public LadoApuesta Lado { get; set; }
        public string LadoEtiqueta => Lado.ToString();
        public string NombreApostador { get; set; } = string.Empty;
        public string? DocumentoIdentidad { get; set; }
        public string? Telefono { get; set; }
        public decimal MontoAportadoSoles { get; set; }
        public decimal MontoEmparejadoSoles { get; set; }
        public decimal MontoPendienteSoles => Estado == EstadoAporteApuesta.Pendiente
            || Estado == EstadoAporteApuesta.EmparejadoParcial
                ? Math.Max(0m, (MontoAportadoSoles - MontoEmparejadoSoles) - MontoReembolsoAnticipadoEntregadoSoles)
                : 0m;
        public decimal MontoReembolsadoSoles { get; set; }
        public decimal MontoReembolsoAnticipadoEntregadoSoles { get; set; }
        public decimal MontoPremioPagadoSoles { get; set; }
        public decimal MontoComisionCobradaSoles { get; set; }
        public EstadoAporteApuesta Estado { get; set; }
        public string EstadoEtiqueta => MotorCalculoApuestas.ObtenerEtiquetaEstadoAporte(Estado);
        public string MetodoPago { get; set; } = string.Empty;
        public string? NumeroComprobante { get; set; }

        [JsonIgnore]
        public string? ClaveIdempotencia { get; set; }

        public string NombreUsuarioOperador { get; set; } = string.Empty;
        public DateTimeOffset FechaRegistro { get; set; }
        public DateTimeOffset? FechaLiquidacion { get; set; }
        public DateTimeOffset? FechaReembolsoAnticipado { get; set; }
        public string? UsuarioReembolsoAnticipado { get; set; }
        public decimal MontoNetoEntregableSoles => MontoPremioPagadoSoles + MontoReembolsadoSoles;
        public decimal MontoPendienteEntregaSoles => Entregado
            ? 0m
            : Math.Max(0m, (MontoPremioPagadoSoles + MontoReembolsadoSoles) - MontoReembolsoAnticipadoEntregadoSoles);
        public bool Entregado { get; set; }
        public DateTimeOffset? FechaEntrega { get; set; }
        public string? UsuarioEntrega { get; set; }
        public string? Notas { get; set; }
        public List<string> NombresContrapartes { get; set; } = new();
    }

    public class PeticionAnularAporteDto
    {
        [System.ComponentModel.DataAnnotations.StringLength(300)]
        public string? Motivo { get; set; }
    }

    public class EmparejamientoApuestaDto
    {
        public int Id { get; set; }
        public int EventoId { get; set; }
        public int PeleaId { get; set; }
        public int? PactoApuestaId { get; set; }
        public string? CodigoPacto { get; set; }
        public ModalidadApuesta Modalidad { get; set; }
        public string ModalidadEtiqueta => MotorCalculoApuestas.ObtenerEtiquetaModalidadApuesta(Modalidad);
        public int AporteRojoId { get; set; }
        public string NombreApostadorRojo { get; set; } = string.Empty;
        public int AporteAzulId { get; set; }
        public string NombreApostadorAzul { get; set; } = string.Empty;
        public decimal MontoEmparejadoSoles { get; set; }
        public decimal MontoRojoSoles { get; set; }
        public decimal MontoAzulSoles { get; set; }
        public decimal PozoCalceSoles => MontoRojoSoles + MontoAzulSoles;
        public bool EsGabela => MontoRojoSoles != MontoAzulSoles;
        public DateTimeOffset FechaEmparejamiento { get; set; }
        public EstadoEmparejamientoApuesta Estado { get; set; }
        public string EstadoEtiqueta => MotorCalculoApuestas.ObtenerEtiquetaEstadoEmparejamiento(Estado);
        public decimal MontoComisionSoles { get; set; }
        public DateTimeOffset? FechaLiquidacion { get; set; }
    }

    public class PactoApuestaDto
    {
        public int Id { get; set; }
        public int EventoId { get; set; }
        public int PeleaId { get; set; }
        public int NumeroPelea { get; set; }
        public string CodigoPacto { get; set; } = string.Empty;
        public ModalidadApuesta Modalidad { get; set; }
        public string ModalidadEtiqueta => MotorCalculoApuestas.ObtenerEtiquetaModalidadApuesta(Modalidad);
        public CategoriaApuesta CategoriaApuesta { get; set; } = CategoriaApuesta.VentanaPublica;
        public int? GalponRojaId { get; set; }
        public int? GalponAzulId { get; set; }
        public int? GalloRojoId { get; set; }
        public int? GalloAzulId { get; set; }
        public string? NombreGalponRoja { get; set; }
        public string? NombreGalponAzul { get; set; }
        public string? NombreDuenioRojo { get; set; }
        public string? NombreDuenioAzul { get; set; }
        public string? NumeroAnilloRojo { get; set; }
        public string? NumeroAnilloAzul { get; set; }
        public bool EsGabela { get; set; }
        public decimal MontoTotalRojoSoles { get; set; }
        public decimal MontoTotalAzulSoles { get; set; }
        public decimal PozoTotalSoles => MontoTotalRojoSoles + MontoTotalAzulSoles;
        public EstadoPactoApuesta Estado { get; set; }
        public string EstadoEtiqueta => MotorCalculoApuestas.ObtenerEtiquetaEstadoPacto(Estado);
        public string NombreUsuarioOperador { get; set; } = string.Empty;
        public DateTimeOffset FechaRegistro { get; set; }
        public DateTimeOffset? FechaAnulacion { get; set; }
        public string? UsuarioAnulacion { get; set; }
        public string? MotivoAnulacion { get; set; }
        public string? Notas { get; set; }
        public List<AporteApuestaDto> AportesRojos { get; set; } = new();
        public List<AporteApuestaDto> AportesAzules { get; set; } = new();
        public List<EmparejamientoApuestaDto> Emparejamientos { get; set; } = new();
    }

    public class ResumenApuestasPeleaDto
    {
        public int PeleaId { get; set; }
        public int NumeroPelea { get; set; }
        public int GalloRojoId { get; set; }
        public string NombreGalloRojo { get; set; } = string.Empty;
        public string NombreGalponRoja { get; set; } = string.Empty;
        public int GalloAzulId { get; set; }
        public string NombreGalloAzul { get; set; } = string.Empty;
        public string NombreGalponAzul { get; set; } = string.Empty;
        public EstadoPelea EstadoPelea { get; set; }
        public string EstadoPeleaEtiqueta => MotorCalculoApuestas.ObtenerEtiquetaEstadoPelea(EstadoPelea);
        public ResultadoPelea ResultadoOficial { get; set; }
        public string ResultadoOficialEtiqueta => MotorCalculoApuestas.ObtenerEtiquetaResultadoPelea(ResultadoOficial);
        public bool EstaFinalizada { get; set; }
        public bool EstaLiquidada { get; set; }
        public bool EsPeleaSinSuelta { get; set; }
        public decimal TotalAportadoRojoSoles { get; set; }
        public decimal TotalAportadoAzulSoles { get; set; }
        public decimal TotalAportadoGeneralSoles => TotalAportadoRojoSoles + TotalAportadoAzulSoles;
        public decimal TotalEmparejadoSoles { get; set; }
        public decimal PozoCasadoTotalSoles { get; set; }
        public decimal PendienteRojoSoles { get; set; }
        public decimal PendienteAzulSoles { get; set; }
        public decimal PorcentajeComisionApuesta { get; set; }
        public decimal PorcentajeComisionEmpate { get; set; }
        public decimal ComisionEstimadaSoles { get; set; }
        public decimal ComisionRetenidaSoles { get; set; }
        public decimal TotalPremiosPagadosSoles { get; set; }
        public decimal TotalDevolucionesSoles { get; set; }
        public int CantidadAportesVigentes { get; set; }
        public int CantidadAportesAnulados { get; set; }
        public int CantidadPendientesEntrega { get; set; }
        public bool ConciliadaConTesoreria { get; set; }
        public VentanaApuestasEstadoDto? VentanaApuestas { get; set; }
        public bool RegistrosPublicosHabilitados { get; set; }
        public bool PagosBloqueados { get; set; }
        public string? MotivoBloqueoPagos { get; set; }
        public List<AporteApuestaDto> AportesRojos { get; set; } = new();
        public List<AporteApuestaDto> AportesAzules { get; set; } = new();
        public List<EmparejamientoApuestaDto> Emparejamientos { get; set; } = new();
        public List<PactoApuestaDto> Pactos { get; set; } = new();
    }

    public class ResumenApuestasEventoDto
    {
        public int EventoId { get; set; }
        public string NombreEvento { get; set; } = string.Empty;
        public decimal PorcentajeComisionApuesta { get; set; }
        public decimal PorcentajeComisionEmpate { get; set; }
        public int TotalAportesCount { get; set; }
        public decimal TotalAportadoSoles { get; set; }
        public decimal TotalEmparejadoSoles { get; set; }
        public decimal PozoCasadoTotalSoles { get; set; }
        public decimal TotalComisionRetenidaSoles { get; set; }
        public decimal TotalComisionPendienteConciliarSoles { get; set; }
        public decimal TotalPremiosPagadosSoles { get; set; }
        public decimal TotalDevolucionesSoles { get; set; }
        public int TotalPendientesEntregaCount { get; set; }
        public decimal TotalPendienteEntregaSoles { get; set; }
        public List<ResumenApuestasPeleaDto> Peleas { get; set; } = new();
    }

    public class ResumenPeleaApuestasLigeroDto
    {
        public int PeleaId { get; set; }
        public int NumeroPelea { get; set; }
        public int GalloRojoId { get; set; }
        public string NombreGalloRojo { get; set; } = string.Empty;
        public string NombreGalponRoja { get; set; } = string.Empty;
        public int GalloAzulId { get; set; }
        public string NombreGalloAzul { get; set; } = string.Empty;
        public string NombreGalponAzul { get; set; } = string.Empty;
        public EstadoPelea EstadoPelea { get; set; }
        public string EstadoPeleaEtiqueta => MotorCalculoApuestas.ObtenerEtiquetaEstadoPelea(EstadoPelea);
        public ResultadoPelea ResultadoOficial { get; set; }
        public string ResultadoOficialEtiqueta => MotorCalculoApuestas.ObtenerEtiquetaResultadoPelea(ResultadoOficial);
        public bool EstaFinalizada { get; set; }
        public bool EstaLiquidada { get; set; }
        public bool EsPeleaSinSuelta { get; set; }
        public decimal TotalAportadoRojoSoles { get; set; }
        public decimal TotalAportadoAzulSoles { get; set; }
        public decimal TotalAportadoGeneralSoles => TotalAportadoRojoSoles + TotalAportadoAzulSoles;
        public decimal TotalEmparejadoSoles { get; set; }
        public decimal PozoCasadoTotalSoles { get; set; }
        public decimal PendienteRojoSoles { get; set; }
        public decimal PendienteAzulSoles { get; set; }
        public decimal PorcentajeComisionApuesta { get; set; }
        public decimal PorcentajeComisionEmpate { get; set; }
        public decimal ComisionEstimadaSoles { get; set; }
        public decimal ComisionRetenidaSoles { get; set; }
        public decimal TotalPremiosPagadosSoles { get; set; }
        public decimal TotalDevolucionesSoles { get; set; }
        public int CantidadAportesVigentes { get; set; }
        public int CantidadAportesAnulados { get; set; }
        public int CantidadPendientesEntrega { get; set; }
        public bool ConciliadaConTesoreria { get; set; }
        public EstadoVentanaApuestas EstadoVentanaApuestas { get; set; } = EstadoVentanaApuestas.SinAbrir;
        public string EstadoVentanaApuestasEtiqueta => ReglasElegibilidadGallo.ObtenerEtiquetaEstadoVentana(EstadoVentanaApuestas);
        public DateTimeOffset? VentanaApuestasFinUtc { get; set; }
    }

    public class ResumenApuestasEventoLigeroDto
    {
        public int EventoId { get; set; }
        public string NombreEvento { get; set; } = string.Empty;
        public decimal PorcentajeComisionApuesta { get; set; }
        public decimal PorcentajeComisionEmpate { get; set; }
        public int TotalAportesCount { get; set; }
        public decimal TotalAportadoSoles { get; set; }
        public decimal TotalEmparejadoSoles { get; set; }
        public decimal PozoCasadoTotalSoles { get; set; }
        public decimal TotalComisionRetenidaSoles { get; set; }
        public decimal TotalComisionPendienteConciliarSoles { get; set; }
        public decimal TotalPremiosPagadosSoles { get; set; }
        public decimal TotalDevolucionesSoles { get; set; }
        public int TotalPendientesEntregaCount { get; set; }
        public decimal TotalPendienteEntregaSoles { get; set; }
        public int DuracionVentanaApuestasSegundos { get; set; } = 300;
        public bool AbrirVentanaApuestasAlIniciar { get; set; } = true;
        public VentanaApuestasEstadoDto? VentanaActivaEvento { get; set; }
        public bool PagosBloqueados { get; set; }
        public string? MotivoBloqueoPagos { get; set; }
        public List<PactoApuestaDto> PactosPendientesCustodia { get; set; } = new();
        public List<ResumenPeleaApuestasLigeroDto> Peleas { get; set; } = new();
    }

    public class ResultadoLiquidacionApuestasDto
    {
        public int PeleaId { get; set; }
        public int NumeroPelea { get; set; }
        public ResultadoPelea ResultadoOficial { get; set; }
        public string MensajeResultado { get; set; } = string.Empty;
        public decimal TotalEmparejadoSoles { get; set; }
        public decimal ComisionRetenidaSoles { get; set; }
        public decimal TotalPremiosSoles { get; set; }
        public decimal TotalDevolucionesSoles { get; set; }
        public List<AporteApuestaDto> AportesLiquidados { get; set; } = new();
    }

    public class PeticionConciliarTesoreriaDto
    {
        [System.ComponentModel.DataAnnotations.Required]
        [System.ComponentModel.DataAnnotations.StringLength(50)]
        public string MetodoPago { get; set; } = "Efectivo";

        [System.ComponentModel.DataAnnotations.StringLength(80)]
        public string? NumeroComprobante { get; set; }

        [System.ComponentModel.DataAnnotations.StringLength(200)]
        public string? Observaciones { get; set; }
    }

    public class PeticionEntregaLoteApuestasDto
    {
        [System.ComponentModel.DataAnnotations.Required]
        public List<int> AporteIds { get; set; } = new();
    }

    public class ResultadoEntregaLoteApuestasDto
    {
        public int CantidadEntregada { get; set; }
        public decimal MontoTotalEntregadoSoles { get; set; }
        public List<AporteApuestaDto> AportesActualizados { get; set; } = new();
    }

    public class ResultadoConciliacionLoteDto
    {
        public int CantidadPeleasConciliadas { get; set; }
        public decimal MontoTotalConciliadoSoles { get; set; }
        public List<MovimientoTesoreriaDto> MovimientosGenerados { get; set; } = new();
    }

    public class ApostadorFrecuenteDto
    {
        public string NombreApostador { get; set; } = string.Empty;
        public string? DocumentoIdentidad { get; set; }
        public string? Telefono { get; set; }
        public int? GalponId { get; set; }
        public int? VentaTaquillaId { get; set; }
        public string Origen { get; set; } = "Apostador";
        public List<string> Origenes { get; set; } = new();
        public string? DetalleOrigen { get; set; }
        public int CantidadAportes { get; set; }
        public decimal TotalApostadoSoles { get; set; }
        public decimal TotalPendienteEntregaSoles { get; set; }
        public DateTimeOffset UltimoAporte { get; set; }
    }

    public class CobroApostadorAporteDto
    {
        public int AporteId { get; set; }
        public int PeleaId { get; set; }
        public int NumeroPelea { get; set; }
        public string NombreGalponRoja { get; set; } = string.Empty;
        public string NombreGalponAzul { get; set; } = string.Empty;
        public EstadoPelea EstadoPelea { get; set; }
        public string EstadoPeleaEtiqueta => MotorCalculoApuestas.ObtenerEtiquetaEstadoPelea(EstadoPelea);
        public ResultadoPelea ResultadoOficial { get; set; }
        public string ResultadoOficialEtiqueta => MotorCalculoApuestas.ObtenerEtiquetaResultadoPelea(ResultadoOficial);
        public LadoApuesta Lado { get; set; }
        public string NombreApostador { get; set; } = string.Empty;
        public string? DocumentoIdentidad { get; set; }
        public string? Telefono { get; set; }
        public decimal MontoAportadoSoles { get; set; }
        public decimal MontoEmparejadoSoles { get; set; }
        public decimal MontoPremioPagadoSoles { get; set; }
        public decimal MontoReembolsadoSoles { get; set; }
        public decimal MontoReembolsoAnticipadoEntregadoSoles { get; set; }
        public decimal MontoPendienteEntregaSoles { get; set; }
        public decimal MontoRemanenteSinCalceSoles { get; set; }
        public EstadoAporteApuesta Estado { get; set; }
        public string EstadoEtiqueta => MotorCalculoApuestas.ObtenerEtiquetaEstadoAporte(Estado);
        public bool Entregado { get; set; }
        public DateTimeOffset FechaRegistro { get; set; }
        public DateTimeOffset? FechaEntrega { get; set; }
    }

    public class ResumenBusquedaApostadoresDto
    {
        public List<ApostadorFrecuenteDto> Apostadores { get; set; } = new();
        public List<CobroApostadorAporteDto> AportesCoincidentes { get; set; } = new();
    }

    public class CajaApuestasMetodoDto
    {
        public string MetodoPago { get; set; } = string.Empty;
        public int CantidadAportes { get; set; }
        public decimal TotalRecaudadoSoles { get; set; }
    }

    public class ResumenCajaApuestasDto
    {
        public int EventoId { get; set; }
        public decimal TotalRecaudadoSoles { get; set; }
        public decimal TotalReembolsosAnticipadosSoles { get; set; }
        public decimal TotalEntregasFinalesPagadasSoles { get; set; }
        public decimal TotalSalidasEntregadasSoles { get; set; }
        public decimal TotalComisionesRetenidasSoles { get; set; }
        public decimal TotalComisionesConciliadasSoles { get; set; }
        public decimal TotalComisionesPendientesConciliarSoles { get; set; }
        public decimal SaldoCustodiaEnJuegoSoles { get; set; }
        public decimal TotalPendienteEntregaGanadoresSoles { get; set; }
        public decimal SaldoNetoEnCajaApuestasSoles { get; set; }
        public List<CajaApuestasMetodoDto> IngresosPorMetodo { get; set; } = new();
    }

    public class EventoActualizacionApuestasDto
    {
        public int EventoId { get; set; }
        public int? PeleaId { get; set; }
        public string TipoEvento { get; set; } = string.Empty;
        public DateTimeOffset FechaUtc { get; set; } = DateTimeOffset.UtcNow;
    }

    public class EventoActualizacionTorneoDto
    {
        public int EventoId { get; set; }
        public int? PeleaId { get; set; }
        public string TipoEvento { get; set; } = string.Empty;
        public DateTimeOffset FechaUtc { get; set; } = DateTimeOffset.UtcNow;
    }
}
