using SilogisApi.Models;

namespace SilogisApi.Atributos
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
    public sealed class RolesPermitidos : Attribute
    {
        public IReadOnlyCollection<RolUsuario> Roles { get; }

        public RolesPermitidos(params RolUsuario[] roles)
        {
            Roles = roles;
        }
    }
}
