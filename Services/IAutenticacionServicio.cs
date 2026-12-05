using System.Collections.Generic;
using System.Threading.Tasks;
using SilogisApi.Models;

namespace SilogisApi.Services
{
    public interface IAutenticacionServicio
    {
        Task<RespuestaLoginDto?> IniciarSesionAsync(
            string nombreUsuario,
            string clave,
            string? codigoColiseo = null,
            string? dispositivoId = null,
            string? etiquetaDispositivo = null);
        Task CerrarSesionAsync(int empresaId, int usuarioId, RolUsuario? rol = null);
        Task<object?> ObtenerEstadoUsuarioComunAsync(int usuarioId);
        Task<object?> ActualizarSolicitudDuenioAsync(
            int usuarioId,
            PeticionActualizarSolicitudDuenioDto peticion);
        Task<RespuestaAccesoRapidoDto> RegistrarAccesoRapidoAsync(
            int empresaId,
            int usuarioId,
            PeticionRegistrarAccesoRapidoDto peticion);
        Task<RespuestaLoginDto?> IniciarSesionRapidaAsync(PeticionIniciarSesionRapidaDto peticion);
        Task RevocarAccesoRapidoAsync(PeticionRevocarAccesoRapidoDto peticion);
        void InvalidarCacheSesionUsuario(int empresaId, int usuarioId, string nombreUsuario, int versionSesion);
        Task<bool> CerrarSesionesUsuarioEmpresaAsync(int empresaId, int usuarioIdActual, int usuarioDestinoId);
        Task<RespuestaLoginDto> RegistrarEmpresaAsync(PeticionRegistrarEmpresaDto peticion);
        Task<RespuestaSincronizarClerkDto> SincronizarSesionClerkAsync(PeticionSincronizarClerkDto peticion);
        Task<UsuarioSistema?> ValidarTokenAsync(string token);
        Task<RespuestaCrearUsuarioConInvitacionDto> CrearUsuarioAsync(
            int empresaId,
            int usuarioIdActual,
            PeticionCrearUsuarioDto peticion);
        Task<bool> ReenviarInvitacionAsync(
            int empresaId,
            int usuarioIdActual,
            int usuarioDestinoId);
        Task<DetalleInvitacionPublicaDto?> ObtenerDetalleInvitacionAsync(string token);
        Task<RespuestaLoginDto> AceptarInvitacionAsync(PeticionAceptarInvitacionDto peticion);
        Task<UsuarioDto?> ActualizarUsuarioAsync(
            int empresaId,
            int usuarioIdActual,
            int id,
            PeticionActualizarUsuarioDto peticion);
        Task<bool> RestablecerClaveUsuarioAsync(int empresaId, int id, string nuevaClave);
        Task<List<UsuarioDto>> ObtenerUsuariosAsync(int empresaId);
        Task<bool> CambiarEstadoUsuarioAsync(int empresaId, int usuarioIdActual, int id, bool activo);
        Task<UsuarioDto?> ObtenerMiPerfilAsync(int empresaId, int usuarioId);
        Task<UsuarioDto?> ActualizarMiPerfilAsync(int empresaId, int usuarioId, PeticionActualizarMiPerfilDto peticion);
        Task CambiarMiClaveAsync(int empresaId, int usuarioId, PeticionCambiarMiClaveDto peticion);
        Task<RespuestaCodigoRecuperacionDto> GenerarCodigoRecuperacionAsync(int empresaId, int usuarioId);
        Task RecuperarClaveConCodigoAsync(PeticionRecuperarClaveDto peticion);
        Task PrecalentarJwksClerkAsync();
        Task InicializarUsuariosPredeterminadosAsync();
        Task CrearPropietarioProduccionDesdeEntornoAsync();
    }
}
