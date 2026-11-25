using SilogisApi.Models;

namespace SilogisApi.Services
{
    public sealed class ResultadoOperacionTesoreria<T>
    {
        public bool Exito { get; init; }
        public int CodigoEstado { get; init; }
        public string? MensajeError { get; init; }
        public T? Datos { get; init; }

        public static ResultadoOperacionTesoreria<T> Ok(T datos, int codigoEstado = StatusCodes.Status200OK) =>
            new() { Exito = true, CodigoEstado = codigoEstado, Datos = datos };

        public static ResultadoOperacionTesoreria<T> Error(int codigoEstado, string mensaje) =>
            new() { Exito = false, CodigoEstado = codigoEstado, MensajeError = mensaje };
    }

    public interface ITesoreriaServicio
    {
        Task<ResultadoOperacionTesoreria<EstadoCajaTesoreriaDto>> ObtenerEstadoCajaAsync(int eventoId);

        Task<ResultadoOperacionTesoreria<AperturaCajaTesoreriaDto>> AbrirCajaAsync(
            int eventoId,
            PeticionAbrirCajaTesoreriaDto peticion,
            UsuarioSistema usuario);

        Task<ResultadoOperacionTesoreria<ResumenTesoreriaDto>> ObtenerResumenMovimientosAsync(int eventoId);

        Task<ResultadoOperacionTesoreria<MovimientoTesoreriaDto>> RegistrarMovimientoAsync(
            int eventoId,
            PeticionRegistrarMovimientoTesoreriaDto peticion,
            UsuarioSistema usuario);

        Task<ResultadoOperacionTesoreria<MovimientoTesoreriaDto>> AnularMovimientoAsync(
            int eventoId,
            int movimientoId,
            PeticionAnularMovimientoTesoreriaDto peticion,
            UsuarioSistema usuario);

        Task<ResultadoOperacionTesoreria<MovimientoTesoreriaDto>> CorregirMovimientoAsync(
            int eventoId,
            int movimientoId,
            PeticionCorregirMovimientoTesoreriaDto peticion,
            UsuarioSistema usuario);

        Task<ResultadoOperacionTesoreria<List<CorteCajaTesoreriaDto>>> ObtenerCortesAsync(int eventoId);

        Task<ResultadoOperacionTesoreria<PreviaCorteCajaDto>> ObtenerPreviaCorteAsync(int eventoId);

        Task<ResultadoOperacionTesoreria<CorteCajaTesoreriaDto>> RegistrarCorteAsync(
            int eventoId,
            PeticionRegistrarCorteCajaDto peticion,
            UsuarioSistema usuario);

        Task<ResultadoOperacionTesoreria<CorteCajaTesoreriaDto>> RegistrarAclaracionCorteAsync(
            int eventoId,
            int corteId,
            PeticionAclararCorteCajaDto peticion,
            UsuarioSistema usuario);

        Task<ResultadoOperacionTesoreria<TotalesSistemaLecturaDto>> ObtenerTotalesSistemaLecturaAsync(int eventoId);

        Task<ResultadoOperacionTesoreria<HistorialTesoreriaPaginadoDto>> ObtenerHistorialAsync(
            int eventoId,
            string? tipoAccion,
            string? responsable,
            string? busqueda,
            int pagina,
            int tamanoPagina);

        Task<ResultadoOperacionTesoreria<ReporteConsolidadoTesoreriaDto>> ObtenerReporteConsolidadoAsync(
            int eventoId,
            UsuarioSistema usuario);
    }
}
