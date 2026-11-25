using SilogisApi.Models;

namespace SilogisApi.Services
{
    /// <summary>
    /// Almacena la empresa y usuario de la solicitud HTTP actual para filtrar consultas por inquilino.
    /// </summary>
    public interface IContextoEmpresaActual
    {
        int? EmpresaId { get; }
        int? UsuarioId { get; }
        RolUsuario? Rol { get; }
        void Establecer(int empresaId, int usuarioId, RolUsuario rol);
    }

    /// <summary>
    /// Implementación con ámbito por petición de la identidad empresarial autenticada.
    /// </summary>
    public sealed class ContextoEmpresaActual : IContextoEmpresaActual
    {
        public int? EmpresaId { get; private set; }
        public int? UsuarioId { get; private set; }
        public RolUsuario? Rol { get; private set; }

        public void Establecer(int empresaId, int usuarioId, RolUsuario rol)
        {
            EmpresaId = empresaId;
            UsuarioId = usuarioId;
            Rol = rol;
        }
    }
}
