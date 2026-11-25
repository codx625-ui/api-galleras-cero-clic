using System.Collections.Generic;
using System.Threading.Tasks;
using SilogisApi.Models;

namespace SilogisApi.Services
{
    public interface ICotejoServicio
    {
        Task<ResultadoCotejoDto> GenerarCotejoAutomaticoAsync(int eventoId);
        Task<PeleaCombate> RegistrarPactoManualAsync(PeticionPactoManualDto peticion);
        Task<PeleaCombate> RegistrarPactoLibreAsync(PeticionPactoLibreDto peticion);
        Task<PeleaCombate> IntercambiarEsquinasAsync(int peleaId);
        Task<List<PeleaCombate>> ReordenarPeleasProgramadasAsync(int eventoId, List<int> ordenPeleaIds);
        Task<int> AnularPeleaProgramadaAsync(int peleaId);
        Task<List<ElementoLeaderboardDto>> ObtenerLeaderboardAsync(int eventoId);
        Task<PremioEspecialDto?> ObtenerPeleaMasRapidaAsync(int eventoId);
        Task<ResumenLiquidacionFinancieraDto> ObtenerLiquidacionFinancieraAsync(int eventoId);
        Task<ActaFinalEventoDto> GenerarActaFinalAsync(int eventoId);
        Task<DatosTvEnVivoDto> ObtenerDatosTvEnVivoAsync(int eventoId);
        Task<(int EventoId, bool FinalizadoORevocado)?> ObtenerEstadoEventoPorCodigoPublicoAsync(string codigoPublico);
        Task<(int EventoId, string CodigoPublico, bool FinalizadoORevocado)?> ObtenerEventoActivoParaTvAsync();
        Task InicializarDatosEjemploAsync();
    }
}
