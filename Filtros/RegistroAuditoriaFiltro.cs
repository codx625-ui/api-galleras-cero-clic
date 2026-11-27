using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SilogisApi.Data;
using SilogisApi.Models;

namespace SilogisApi.Filtros
{
    public sealed class RegistroAuditoriaFiltro : IAsyncActionFilter
    {
        private readonly IServiceScopeFactory _fabricaAlcances;
        private readonly ILogger<RegistroAuditoriaFiltro> _logger;

        public RegistroAuditoriaFiltro(
            IServiceScopeFactory fabricaAlcances,
            ILogger<RegistroAuditoriaFiltro> logger)
        {
            _fabricaAlcances = fabricaAlcances;
            _logger = logger;
        }

        public async Task OnActionExecutionAsync(
            ActionExecutingContext contexto,
            ActionExecutionDelegate siguiente)
        {
            var ejecutado = await siguiente();
            var solicitud = contexto.HttpContext.Request;
            var codigoRespuesta = (ejecutado.Result as IStatusCodeActionResult)?.StatusCode
                ?? contexto.HttpContext.Response.StatusCode;

            if (ejecutado.Exception is not null
                || codigoRespuesta < 200
                || codigoRespuesta >= 300
                || HttpMethods.IsGet(solicitud.Method)
                || HttpMethods.IsHead(solicitud.Method))
            {
                return;
            }

            if (!contexto.HttpContext.Items.TryGetValue(
                AutorizacionApiFiltro.ClaveUsuarioAutenticado,
                out var usuarioEnSesion)
                || usuarioEnSesion is not UsuarioSistema usuario
                || usuario.Rol == RolUsuario.PropietarioPlataforma)
            {
                return;
            }

            try
            {
                using var alcance = _fabricaAlcances.CreateScope();
                var dbAuditoria = alcance.ServiceProvider.GetRequiredService<ApplicationDbContext>();

                var descriptor = contexto.ActionDescriptor as Microsoft.AspNetCore.Mvc.Controllers.ControllerActionDescriptor;
                var nombreControlador = descriptor?.ControllerName ?? "Sistema";
                var nombreAccion = descriptor?.ActionName ?? "Operacion";
                var rolAuditado = DeterminarRolAuditado(usuario, nombreControlador, nombreAccion);
                var intervencionAdmin = usuario.Rol == RolUsuario.Administrador && rolAuditado != RolUsuario.Administrador;
                var intervencionDuenio = usuario.Rol == RolUsuario.Duenio && rolAuditado != RolUsuario.Duenio;
                var resultado = ObtenerValorResultado(ejecutado.Result);
                var identificadorRegistro = ObtenerIdentificadorRegistro(contexto, resultado);
                var eventoId = await ObtenerEventoIdAsync(dbAuditoria, contexto, resultado, nombreControlador, identificadorRegistro);

                var modoAdmin = solicitud.Headers["X-Modo-Administrador"].ToString();
                var esAccionGobierno = usuario.Rol == RolUsuario.Duenio
                    && (string.Equals(modoAdmin, "gobierno", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(nombreControlador, "Gobierno", StringComparison.OrdinalIgnoreCase));

                var nombreAuditado = usuario.NombreCompleto;
                if (esAccionGobierno)
                {
                    nombreAuditado = FormatearNombreConHuella(usuario.NombreCompleto, "Dueño", " · Gobierno Dueño");
                }
                else if (intervencionDuenio)
                {
                    nombreAuditado = FormatearNombreConHuella(usuario.NombreCompleto, "Dueño", " · Hecho por el Dueño");
                }
                else if (intervencionAdmin)
                {
                    nombreAuditado = FormatearNombreConHuella(usuario.NombreCompleto, "Administrador", " · Hecho por el Admin");
                }

                dbAuditoria.RegistrosAuditoria.Add(new RegistroAuditoria
                {
                    EmpresaId = usuario.EmpresaId,
                    UsuarioSistemaId = usuario.Id,
                    NombreUsuario = TruncarTexto(usuario.NombreUsuario, 50),
                    NombreCompleto = TruncarTexto(nombreAuditado, 120),
                    Rol = rolAuditado,
                    EventoId = eventoId,
                    Modulo = TruncarTexto(nombreControlador, 80),
                    Accion = TruncarTexto(nombreAccion, 100),
                    MetodoHttp = TruncarTexto(solicitud.Method, 10),
                    Ruta = TruncarTexto(solicitud.Path.Value ?? string.Empty, 300),
                    RegistroId = identificadorRegistro,
                    MontoRegistradoSoles = ObtenerMonto(contexto.ActionArguments, resultado),
                    CodigoRespuesta = codigoRespuesta,
                    FechaRegistro = DateTimeOffset.UtcNow
                });

                await dbAuditoria.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "No se pudo persistir el registro de auditoría para {Metodo} {Ruta}.",
                    solicitud.Method,
                    solicitud.Path.Value);
            }
        }

        private static string TruncarTexto(string? texto, int largoMaximo)
        {
            if (string.IsNullOrEmpty(texto))
            {
                return string.Empty;
            }
            return texto.Length <= largoMaximo ? texto : texto[..largoMaximo];
        }

        private static RolUsuario DeterminarRolAuditado(
            UsuarioSistema usuario,
            string nombreControlador,
            string nombreAccion)
        {
            if (!JerarquiaRoles.EsRolDirectivo(usuario.Rol))
            {
                return usuario.Rol;
            }

            return nombreControlador switch
            {
                "Taquilla" => RolUsuario.Taquilla,
                "Galpones" or "Gallos" or "PagosInscripcion" => RolUsuario.MesaInscripcionBalanza,
                "Cotejo" => RolUsuario.OperadorEmparejamientosPactos,
                "Peleas" when nombreAccion is "ActualizarReloj" or "RegistrarDictamen" => RolUsuario.JuezPelea,
                "Peleas" => RolUsuario.OperadorEmparejamientosPactos,
                "Apuestas" => RolUsuario.OperadorApuestas,
                "Tesoreria" or "CortesCaja" => RolUsuario.Tesorero,
                _ => usuario.Rol
            };
        }

        private static string FormatearNombreConHuella(
            string nombreOriginal,
            string nombreRespaldo,
            string sufijo)
        {
            var baseNombre = string.IsNullOrWhiteSpace(nombreOriginal) ? nombreRespaldo : nombreOriginal.Trim();
            var textoSufijo = sufijo.TrimStart(' ', '·');
            if (baseNombre.Contains(textoSufijo, StringComparison.OrdinalIgnoreCase))
            {
                return baseNombre.Length <= 120 ? baseNombre : baseNombre[..120];
            }

            var largoMaximoBase = Math.Max(1, 120 - sufijo.Length);
            if (baseNombre.Length > largoMaximoBase)
            {
                baseNombre = baseNombre[..largoMaximoBase].TrimEnd();
            }
            return $"{baseNombre}{sufijo}";
        }

        private static object? ObtenerValorResultado(IActionResult? resultado)
        {
            return resultado switch
            {
                ObjectResult objeto => objeto.Value,
                JsonResult json => json.Value,
                _ => null
            };
        }

        private static int? ObtenerIdentificadorRegistro(
            ActionExecutingContext contexto,
            object? resultado)
        {
            var idResultado = LeerEntero(resultado, "Id");
            if (idResultado.HasValue)
            {
                return idResultado;
            }

            foreach (var nombre in new[] { "id", "galloId", "galponId", "peleaId", "aporteId", "movimientoId", "corteId" })
            {
                if (contexto.RouteData.Values.TryGetValue(nombre, out var valor)
                    && int.TryParse(valor?.ToString(), out var idRuta))
                {
                    return idRuta;
                }
            }

            return null;
        }

        private async Task<int?> ObtenerEventoIdAsync(
            ApplicationDbContext dbAuditoria,
            ActionExecutingContext contexto,
            object? resultado,
            string nombreControlador,
            int? identificadorRegistro)
        {
            var idDirecto = LeerEntero(resultado, "EventoId")
                ?? contexto.ActionArguments.Values
                    .Select(valor => LeerEntero(valor, "EventoId"))
                    .FirstOrDefault(id => id.HasValue);

            if (idDirecto.HasValue)
            {
                return idDirecto;
            }

            if (contexto.RouteData.Values.TryGetValue("eventoId", out var valorEvento)
                && int.TryParse(valorEvento?.ToString(), out var idRuta))
            {
                return idRuta;
            }

            if (nombreControlador.Contains("Evento", StringComparison.OrdinalIgnoreCase))
            {
                return identificadorRegistro;
            }

            if (!identificadorRegistro.HasValue)
            {
                return null;
            }

            return nombreControlador switch
            {
                "Peleas" => await dbAuditoria.PeleasCombate
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Where(registro => registro.Id == identificadorRegistro.Value)
                    .Select(registro => (int?)registro.EventoId)
                    .FirstOrDefaultAsync(),
                "Gallos" => await dbAuditoria.GallosCombate
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Where(registro => registro.Id == identificadorRegistro.Value)
                    .Select(registro => (int?)registro.EventoId)
                    .FirstOrDefaultAsync(),
                "Galpones" => await dbAuditoria.Galpones
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Where(registro => registro.Id == identificadorRegistro.Value)
                    .Select(registro => (int?)registro.EventoId)
                    .FirstOrDefaultAsync(),
                _ => null
            };
        }

        private static decimal ObtenerMonto(
            IDictionary<string, object?> argumentos,
            object? resultado)
        {
            var nombresMonto = new[]
            {
                "TotalSoles",
                "TotalRecaudadoSoles",
                "MontoSoles",
                "MontoPremioPagadoSoles",
                "MontoReembolsadoSoles",
                "MontoComisionSoles",
                "MontoComisionCobradaSoles",
                "MontoAportadoSoles",
                "MontoNetoEntregableSoles",
                "MontoTotalEntregadoSoles",
                "MontoTotalConciliadoSoles",
                "EfectivoContadoSoles",
                "FondoInicialEfectivoSoles"
            };

            foreach (var nombre in nombresMonto)
            {
                var montoResultado = LeerDecimal(resultado, nombre);
                if (montoResultado is > 0)
                {
                    return montoResultado.Value;
                }
            }

            foreach (var argumento in argumentos.Values)
            {
                foreach (var nombre in nombresMonto)
                {
                    var montoArgumento = LeerDecimal(argumento, nombre);
                    if (montoArgumento is > 0)
                    {
                        return montoArgumento.Value;
                    }
                }
            }

            return 0m;
        }

        private static int? LeerEntero(object? objeto, string nombrePropiedad)
        {
            var valor = objeto?.GetType().GetProperty(nombrePropiedad)?.GetValue(objeto);
            return valor is int entero ? entero : null;
        }

        private static decimal? LeerDecimal(object? objeto, string nombrePropiedad)
        {
            var valor = objeto?.GetType().GetProperty(nombrePropiedad)?.GetValue(objeto);
            return valor is decimal monto ? monto : null;
        }
    }
}
