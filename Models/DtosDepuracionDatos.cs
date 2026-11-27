using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace SilogisApi.Models
{
    public static class AmbitosDepuracion
    {
        public const string Empresa = "Empresa";
        public const string Plataforma = "Plataforma";
    }

    public static class TiposOperacionDepuracion
    {
        public const string RetencionAutomaticaDosEventos = "RetencionAutomaticaDosEventos";
        public const string RetencionManualDosEventos = "RetencionManualDosEventos";
        public const string BlanqueoEventosCerrados = "BlanqueoEventosCerrados";
        public const string DepuracionSugerenciasPlataforma = "DepuracionSugerenciasPlataforma";
    }

    public class EventoResumenDepuracionDto
    {
        public int Id { get; set; }
        public int NumeroEvento { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public DateTimeOffset Fecha { get; set; }
        public string Estado { get; set; } = string.Empty;
        public string EmpresaNombre { get; set; } = string.Empty;
    }

    public class UsuarioEliminadoDepuracionDto
    {
        public int UsuarioId { get; set; }
        public string NombreUsuario { get; set; } = string.Empty;
        public string NombreCompleto { get; set; } = string.Empty;
        public string RolEtiqueta { get; set; } = string.Empty;
        public string NombreEmpresa { get; set; } = string.Empty;
        public string Motivo { get; set; } = string.Empty;
    }

    public class EmpresaEliminadaDepuracionDto
    {
        public int EmpresaId { get; set; }
        public string NombreComercial { get; set; } = string.Empty;
        public string CodigoColiseo { get; set; } = string.Empty;
        public string Motivo { get; set; } = string.Empty;
    }

    public class DesgloseTablasDepuracionDto
    {
        public int Eventos { get; set; }
        public int Galpones { get; set; }
        public int Gallos { get; set; }
        public int Peleas { get; set; }
        public int Dictamenes { get; set; }
        public int Reingresos { get; set; }
        public int VentasTaquilla { get; set; }
        public int VentanasApuesta { get; set; }
        public int PactosApuesta { get; set; }
        public int PagosInscripcion { get; set; }
        public int AportesApuesta { get; set; }
        public int EmparejamientosApuesta { get; set; }
        public int AperturasCaja { get; set; }
        public int MovimientosTesoreria { get; set; }
        public int CortesCaja { get; set; }
        public int BitacoraTesoreria { get; set; }
        public int RegistrosAuditoria { get; set; }
        public int Usuarios { get; set; }
        public int Empresas { get; set; }
    }

    public class DetalleActaDepuracionDto
    {
        public List<EventoResumenDepuracionDto> EventosEliminados { get; set; } = new();
        public List<EventoResumenDepuracionDto> EventosConservados { get; set; } = new();
        public List<UsuarioEliminadoDepuracionDto> UsuariosEliminados { get; set; } = new();
        public List<EmpresaEliminadaDepuracionDto> EmpresasEliminadas { get; set; } = new();
        public DesgloseTablasDepuracionDto Desglose { get; set; } = new();
    }

    public class ActaDepuracionDatosDto
    {
        public int Id { get; set; }
        public string CodigoActa { get; set; } = string.Empty;
        public string Ambito { get; set; } = AmbitosDepuracion.Empresa;
        public string TipoOperacion { get; set; } = string.Empty;
        public string TipoOperacionEtiqueta { get; set; } = string.Empty;
        public int? EmpresaId { get; set; }
        public string NombreEmpresa { get; set; } = string.Empty;
        public string CodigoColiseo { get; set; } = string.Empty;
        public string? RucEmpresa { get; set; }
        public string EjecutadoPorUsuario { get; set; } = string.Empty;
        public string EjecutadoPorNombre { get; set; } = string.Empty;
        public string EjecutadoPorRol { get; set; } = string.Empty;
        public string Motivo { get; set; } = string.Empty;
        public DateTimeOffset FechaEjecucionUtc { get; set; }
        public int TotalEventosAntes { get; set; }
        public int TotalEventosEliminados { get; set; }
        public int TotalEventosConservados { get; set; }
        public int TotalUsuariosEliminados { get; set; }
        public int TotalEmpresasEliminadas { get; set; }
        public int TotalRegistrosEliminados { get; set; }
        public decimal TotalTaquillaEliminadaSoles { get; set; }
        public decimal TotalComisionesEliminadasSoles { get; set; }
        public decimal TotalMovimientosNetoSoles { get; set; }
        public string HuellaSha256 { get; set; } = string.Empty;
        public DetalleActaDepuracionDto Detalle { get; set; } = new();
    }

    public class PreviaDepuracionEmpresaDto
    {
        public int EmpresaId { get; set; }
        public string NombreEmpresa { get; set; } = string.Empty;
        public string CodigoColiseo { get; set; } = string.Empty;
        public int LimiteEventosPermitidos { get; set; } = 2;
        public int TotalEventosActuales { get; set; }
        public int EventosExcedentes { get; set; }
        public bool ExcedeLimite => EventosExcedentes > 0;
        public List<EventoResumenDepuracionDto> EventosConservar { get; set; } = new();
        public List<EventoResumenDepuracionDto> EventosEliminarPorRetencion { get; set; } = new();
        public List<EventoResumenDepuracionDto> EventosCerradosEliminables { get; set; } = new();
        public DesgloseTablasDepuracionDto ConteoEstimadoRetencion { get; set; } = new();
        public int TotalRegistrosEstimadosRetencion { get; set; }
        public decimal TotalTaquillaEliminableSoles { get; set; }
        public decimal TotalComisionesEliminablesSoles { get; set; }
    }

    public class PeticionEjecutarDepuracionEmpresaDto
    {
        [Required]
        [StringLength(40)]
        public string Modo { get; set; } = "ConservarUltimosDos";

        [Required]
        [StringLength(40)]
        public string TextoConfirmacion { get; set; } = string.Empty;

        [StringLength(300)]
        public string? Motivo { get; set; }
    }

    public class SugerenciaCuentaInexistenteDto
    {
        public int UsuarioId { get; set; }
        public string NombreCompleto { get; set; } = string.Empty;
        public string NombreUsuario { get; set; } = string.Empty;
        public string? CorreoElectronico { get; set; }
        public string RolEtiqueta { get; set; } = string.Empty;
        public int EmpresaId { get; set; }
        public string NombreEmpresa { get; set; } = string.Empty;
        public string CodigoColiseo { get; set; } = string.Empty;
        public string RazonSugerencia { get; set; } = string.Empty;
        public string RazonEtiqueta { get; set; } = string.Empty;
        public DateTime? UltimoAcceso { get; set; }
        public int DiasSinActividad { get; set; }
        public bool EliminableDirectamente { get; set; }
    }

    public class SugerenciaEmpresaDepuracionDto
    {
        public int EmpresaId { get; set; }
        public string NombreComercial { get; set; } = string.Empty;
        public string CodigoColiseo { get; set; } = string.Empty;
        public string Ciudad { get; set; } = string.Empty;
        public bool Activa { get; set; }
        public int TotalEventos { get; set; }
        public int EventosExcedentesSobreDos { get; set; }
        public int TotalUsuarios { get; set; }
        public int DiasSinActividad { get; set; }
        public bool EsEmpresaAbandonada { get; set; }
        public string RazonSugerencia { get; set; } = string.Empty;
    }

    public class ResumenSugerenciasPlataformaDto
    {
        public int LimiteEventosPorEmpresa { get; set; } = 2;
        public int DiasUmbralInactividad { get; set; } = 60;
        public int TotalSugerenciasPendientes { get; set; }
        public DateTimeOffset FechaConsulta { get; set; }
        public List<SugerenciaCuentaInexistenteDto> CuentasSugeridasEliminar { get; set; } = new();
        public List<SugerenciaEmpresaDepuracionDto> EmpresasAbandonadasSugeridas { get; set; } = new();
        public List<SugerenciaEmpresaDepuracionDto> EmpresasConExcesoEventos { get; set; } = new();
    }

    public class PeticionEjecutarDepuracionPlataformaDto
    {
        public List<int> UsuarioIdsEliminar { get; set; } = new();
        public List<int> EmpresaIdsEliminar { get; set; } = new();
        public List<int> EmpresaIdsRecortarADosEventos { get; set; } = new();

        [Required]
        [StringLength(40)]
        public string TextoConfirmacion { get; set; } = string.Empty;

        [StringLength(300)]
        public string? Motivo { get; set; }
    }
}
