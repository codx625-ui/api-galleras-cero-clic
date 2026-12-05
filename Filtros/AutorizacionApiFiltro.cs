using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using System.Reflection;
using SilogisApi.Atributos;
using SilogisApi.Controllers;
using SilogisApi.Data;
using SilogisApi.Models;
using SilogisApi.Services;

namespace SilogisApi.Filtros
{
    public sealed class AutorizacionApiFiltro : IAsyncAuthorizationFilter
    {
        public const string ClaveUsuarioAutenticado = "UsuarioSistemaAutenticado";

        private readonly IAutenticacionServicio _autenticacionServicio;
        private readonly IContextoEmpresaActual _contextoEmpresa;
        private readonly ApplicationDbContext _contexto;
        private readonly IMemoryCache _memoria;

        public AutorizacionApiFiltro(
            IAutenticacionServicio autenticacionServicio,
            IContextoEmpresaActual contextoEmpresa,
            ApplicationDbContext contexto,
            IMemoryCache memoria)
        {
            _autenticacionServicio = autenticacionServicio;
            _contextoEmpresa = contextoEmpresa;
            _contexto = contexto;
            _memoria = memoria;
        }

        public async Task OnAuthorizationAsync(AuthorizationFilterContext contexto)
        {
            var permitirAnonimo = contexto.Filters.OfType<IAllowAnonymousFilter>().Any()
                || contexto.ActionDescriptor.EndpointMetadata.OfType<AllowAnonymousAttribute>().Any();
            if (permitirAnonimo)
            {
                return;
            }

            var encabezado = contexto.HttpContext.Request.Headers.Authorization.ToString();
            if (!encabezado.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                contexto.Result = new UnauthorizedObjectResult(
                    new { mensaje = "Inicie sesión para utilizar este servicio." });
                return;
            }

            var token = encabezado["Bearer ".Length..].Trim();
            var usuario = string.IsNullOrWhiteSpace(token)
                ? null
                : await _autenticacionServicio.ValidarTokenAsync(token);

            if (usuario is null)
            {
                contexto.Result = new UnauthorizedObjectResult(
                    new { mensaje = "La sesión no es válida o ya expiró." });
                return;
            }

            contexto.HttpContext.Items[ClaveUsuarioAutenticado] = usuario;
            var controladorNombre = (contexto.ActionDescriptor as ControllerActionDescriptor)?.ControllerName;

            // Muro cortafuegos de aislamiento: el Propietario de la Plataforma no pertenece a ninguna
            // empresa y tiene bloqueado el acceso a cualquier controlador operativo o de empresa.
            if (usuario.Rol == RolUsuario.PropietarioPlataforma)
            {
                _contextoEmpresa.Establecer(0, usuario.Id, usuario.Rol);
                var controladorPermitidoPropietario =
                    string.Equals(controladorNombre, "AdministracionPlataforma", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(controladorNombre, "Autenticacion", StringComparison.OrdinalIgnoreCase)
                    || (string.Equals(controladorNombre, "Usuarios", StringComparison.OrdinalIgnoreCase)
                        && (contexto.HttpContext.Request.Path.Value ?? string.Empty)
                            .StartsWith("/api/usuarios/mi-", StringComparison.OrdinalIgnoreCase));

                if (!controladorPermitidoPropietario)
                {
                    contexto.Result = new ObjectResult(
                        new
                        {
                            mensaje = "El Propietario de la Plataforma administra exclusivamente a las personas registradas y no tiene acceso a ninguna empresa."
                        })
                    {
                        StatusCode = StatusCodes.Status403Forbidden
                    };
                    return;
                }

                return;
            }

            // Muro cortafuegos para UsuarioComun: solo puede consultar su estado, contacto de plataforma y perfil propio.
            if (usuario.Rol == RolUsuario.UsuarioComun)
            {
                _contextoEmpresa.Establecer(0, usuario.Id, usuario.Rol);
                var controladorPermitidoUsuarioComun =
                    string.Equals(controladorNombre, "Autenticacion", StringComparison.OrdinalIgnoreCase)
                    || (string.Equals(controladorNombre, "Usuarios", StringComparison.OrdinalIgnoreCase)
                        && (contexto.HttpContext.Request.Path.Value ?? string.Empty)
                            .StartsWith("/api/usuarios/mi-", StringComparison.OrdinalIgnoreCase));

                if (!controladorPermitidoUsuarioComun)
                {
                    contexto.Result = new ObjectResult(
                        new
                        {
                            mensaje = "Tu cuenta está registrada como Usuario común pendiente de asignación. Contacta al dueño de la plataforma."
                        })
                    {
                        StatusCode = StatusCodes.Status403Forbidden
                    };
                    return;
                }

                return;
            }

            if (string.Equals(controladorNombre, "AdministracionPlataforma", StringComparison.OrdinalIgnoreCase))
            {
                contexto.Result = new ObjectResult(
                    new { mensaje = "Este panel es exclusivo del Propietario de la Plataforma." })
                {
                    StatusCode = StatusCodes.Status403Forbidden
                };
                return;
            }

            _contextoEmpresa.Establecer(usuario.EmpresaId, usuario.Id, usuario.Rol);

            var permisos = contexto.ActionDescriptor.EndpointMetadata
                .OfType<RolesPermitidos>()
                .LastOrDefault();

            if (permisos is null && contexto.ActionDescriptor is ControllerActionDescriptor accion)
            {
                permisos = accion.MethodInfo.GetCustomAttribute<RolesPermitidos>(inherit: true)
                    ?? accion.ControllerTypeInfo.GetCustomAttribute<RolesPermitidos>(inherit: true);
            }

            if (permisos is not null)
            {
                var tienePermiso = permisos.Roles.Contains(usuario.Rol)
                    || (usuario.Rol == RolUsuario.Duenio && permisos.Roles.Contains(RolUsuario.Administrador));

                if (!tienePermiso)
                {
                    contexto.Result = new ObjectResult(
                        new { mensaje = "El rol de la sesión no permite realizar esta operación." })
                    {
                        StatusCode = StatusCodes.Status403Forbidden
                    };
                    return;
                }
            }

            var esLectura = HttpMethods.IsGet(contexto.HttpContext.Request.Method)
                || HttpMethods.IsHead(contexto.HttpContext.Request.Method);
            var modoAdmin = contexto.HttpContext.Request.Headers["X-Modo-Administrador"].ToString();

            if (string.Equals(modoAdmin, "gobierno", StringComparison.OrdinalIgnoreCase)
                && usuario.Rol != RolUsuario.Duenio)
            {
                contexto.Result = new ObjectResult(
                    new { mensaje = "El Modo Gobierno es exclusivo del Dueño de la empresa." })
                {
                    StatusCode = StatusCodes.Status403Forbidden
                };
                return;
            }

            if (JerarquiaRoles.EsRolDirectivo(usuario.Rol) && !esLectura)
            {
                var esControladorOperativo = controladorNombre is "Taquilla" or "Galpones" or "Gallos" or "PagosInscripcion" or "Cotejo" or "Peleas" or "Apuestas" or "Tesoreria" or "CortesCaja";
                if (esControladorOperativo
                    && string.Equals(modoAdmin, "supervision", StringComparison.OrdinalIgnoreCase))
                {
                    contexto.Result = new ObjectResult(
                        new { mensaje = "El panel está en modo Supervisión (solo lectura). Cambia a Modo editor para realizar cambios." })
                    {
                        StatusCode = StatusCodes.Status403Forbidden
                    };
                    return;
                }

                if (esControladorOperativo
                    && string.Equals(modoAdmin, "gobierno", StringComparison.OrdinalIgnoreCase))
                {
                    contexto.Result = new ObjectResult(
                        new { mensaje = "El panel está en Modo gobierno. Cambia a Modo editor para operar dentro de un rol." })
                    {
                        StatusCode = StatusCodes.Status403Forbidden
                    };
                    return;
                }
            }

            if (usuario.Rol != RolUsuario.Duenio && !esLectura)
            {
                var rutaSolicitud = contexto.HttpContext.Request.Path.Value ?? string.Empty;
                var esAccionCuentaPropia = rutaSolicitud.StartsWith("/api/usuarios/mi-", StringComparison.OrdinalIgnoreCase);
                if (!esAccionCuentaPropia)
                {
                    var puestosCongelados = await ObtenerPuestosCongeladosAsync(usuario.EmpresaId);
                    if (puestosCongelados.Contains(usuario.Rol))
                    {
                        var nombrePuesto = JerarquiaRoles.ObtenerEtiquetaRol(usuario.Rol);
                        contexto.Result = new ObjectResult(
                            new
                            {
                                mensaje = $"El puesto {nombrePuesto} fue congelado temporalmente por el Dueño en Modo Gobierno."
                            })
                        {
                            StatusCode = StatusCodes.Status403Forbidden
                        };
                        return;
                    }
                }
            }
        }

        private async Task<HashSet<RolUsuario>> ObtenerPuestosCongeladosAsync(int empresaId)
        {
            var clave = GobiernoController.ObtenerClaveCachePuestosCongelados(empresaId);
            if (_memoria.TryGetValue(clave, out HashSet<RolUsuario>? congelados) && congelados is not null)
            {
                return congelados;
            }

            var json = await _contexto.EmpresasColiseo
                .AsNoTracking()
                .Where(e => e.Id == empresaId)
                .Select(e => e.PuestosCongeladosJson)
                .FirstOrDefaultAsync();

            var resultado = GobiernoController.ParsearPuestosCongelados(json);
            _memoria.Set(clave, resultado, TimeSpan.FromSeconds(5));
            return resultado;
        }
    }
}
