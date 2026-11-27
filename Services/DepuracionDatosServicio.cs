using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using SilogisApi.Data;
using SilogisApi.Models;

namespace SilogisApi.Services
{
    public interface IDepuracionDatosServicio
    {
        Task<PreviaDepuracionEmpresaDto> ObtenerPreviaEmpresaAsync(int empresaId);

        Task<ActaDepuracionDatosDto> EjecutarDepuracionEmpresaAsync(
            int empresaId,
            UsuarioSistema ejecutor,
            PeticionEjecutarDepuracionEmpresaDto peticion);

        Task<ActaDepuracionDatosDto?> AplicarRetencionAutomaticaDosEventosAsync(
            int empresaId,
            int ejecutorId,
            string ejecutorUsuario,
            string ejecutorNombre,
            string ejecutorRol);

        Task<List<ActaDepuracionDatosDto>> ObtenerActasEmpresaAsync(int empresaId);

        Task<ActaDepuracionDatosDto?> ObtenerActaEmpresaPorIdAsync(int empresaId, int actaId);

        Task<ResumenSugerenciasPlataformaDto> ObtenerSugerenciasPlataformaAsync();

        Task<ActaDepuracionDatosDto> EjecutarDepuracionPlataformaAsync(
            int propietarioId,
            string nombreUsuarioPropietario,
            string nombreCompletoPropietario,
            PeticionEjecutarDepuracionPlataformaDto peticion);

        Task<List<ActaDepuracionDatosDto>> ObtenerActasPlataformaAsync();

        Task<ActaDepuracionDatosDto?> ObtenerActaPlataformaPorIdAsync(int actaId);
    }

    public sealed class DepuracionDatosServicio : IDepuracionDatosServicio
    {
        public const int LimiteEventosActivosPorEmpresa = 2;
        public const int DiasUmbralInactividad = 60;
        private const int DiasInvitacionSinUso = 15;

        private static readonly JsonSerializerOptions OpcionesJson = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        private readonly ApplicationDbContext _contexto;
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IMemoryCache _memoria;
        private readonly IConfiguration _configuracion;
        private readonly IAutenticacionServicio? _autenticacionServicio;

        public DepuracionDatosServicio(
            ApplicationDbContext contexto,
            IHttpClientFactory httpClientFactory,
            IMemoryCache memoria,
            IConfiguration configuracion,
            IAutenticacionServicio? autenticacionServicio = null)
        {
            _contexto = contexto;
            _httpClientFactory = httpClientFactory;
            _memoria = memoria;
            _configuracion = configuracion;
            _autenticacionServicio = autenticacionServicio;
        }

        public async Task<PreviaDepuracionEmpresaDto> ObtenerPreviaEmpresaAsync(int empresaId)
        {
            var empresa = await _contexto.EmpresasColiseo
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == empresaId)
                ?? throw new InvalidOperationException("La empresa solicitada no existe.");

            var eventos = await ObtenerEventosOrdenadosEmpresaAsync(empresaId, empresa.NombreComercial);
            var (conservar, excedentesFinalizados) = ClasificarEventosRetencion(eventos);

            var eventosCerrados = eventos
                .Where(e => e.Estado == EstadoEvento.Finalizado.ToString())
                .ToList();

            var idsEliminar = excedentesFinalizados.Select(e => e.Id).ToList();
            var (desglose, taquillaSoles, comisionesSoles, _) =
                await CalcularImpactoEventosAsync(empresaId, idsEliminar);

            return new PreviaDepuracionEmpresaDto
            {
                EmpresaId = empresa.Id,
                NombreEmpresa = empresa.NombreComercial,
                CodigoColiseo = empresa.CodigoAcceso,
                LimiteEventosPermitidos = LimiteEventosActivosPorEmpresa,
                TotalEventosActuales = eventos.Count,
                EventosExcedentes = excedentesFinalizados.Count,
                EventosConservar = conservar,
                EventosEliminarPorRetencion = excedentesFinalizados,
                EventosCerradosEliminables = eventosCerrados,
                ConteoEstimadoRetencion = desglose,
                TotalRegistrosEstimadosRetencion = SumarRegistrosDesglose(desglose),
                TotalTaquillaEliminableSoles = taquillaSoles,
                TotalComisionesEliminablesSoles = comisionesSoles
            };
        }

        public async Task<ActaDepuracionDatosDto> EjecutarDepuracionEmpresaAsync(
            int empresaId,
            UsuarioSistema ejecutor,
            PeticionEjecutarDepuracionEmpresaDto peticion)
        {
            var empresa = await _contexto.EmpresasColiseo
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == empresaId)
                ?? throw new InvalidOperationException("La empresa no existe.");

            var confirmacion = (peticion.TextoConfirmacion ?? string.Empty).Trim();
            if (!string.Equals(confirmacion, "ELIMINAR", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(confirmacion, empresa.CodigoAcceso, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"Para confirmar el blanqueo escribe ELIMINAR o el código del coliseo ({empresa.CodigoAcceso}).");
            }

            var modo = (peticion.Modo ?? "ConservarUltimosDos").Trim();
            var eventos = await ObtenerEventosOrdenadosEmpresaAsync(empresaId, empresa.NombreComercial);
            var (conservarPorRetencion, excedentesPorRetencion) = ClasificarEventosRetencion(eventos);

            List<EventoResumenDepuracionDto> aEliminar;
            List<EventoResumenDepuracionDto> aConservar;
            string tipoOperacion;
            string motivoDefecto;

            if (string.Equals(modo, "BlanqueoEventosCerrados", StringComparison.OrdinalIgnoreCase))
            {
                aEliminar = eventos.Where(e => e.Estado == EstadoEvento.Finalizado.ToString()).ToList();
                aConservar = eventos.Where(e => e.Estado != EstadoEvento.Finalizado.ToString()).ToList();
                tipoOperacion = TiposOperacionDepuracion.BlanqueoEventosCerrados;
                motivoDefecto = "Blanqueo manual de eventos finalizados solicitado por el Dueño.";
            }
            else if (string.Equals(modo, "ConservarUltimosDos", StringComparison.OrdinalIgnoreCase))
            {
                aEliminar = excedentesPorRetencion;
                aConservar = conservarPorRetencion;
                tipoOperacion = TiposOperacionDepuracion.RetencionManualDosEventos;
                motivoDefecto = $"Retención manual de base de datos a los {LimiteEventosActivosPorEmpresa} eventos más recientes.";
            }
            else
            {
                throw new InvalidOperationException("El modo de depuración solicitado no es válido.");
            }

            if (aEliminar.Count == 0)
            {
                throw new InvalidOperationException(
                    "No existen eventos antiguos o finalizados pendientes de eliminación. Los eventos abiertos o en curso no se eliminan.");
            }

            var idsEliminar = aEliminar.Select(e => e.Id).ToList();
            var motivo = string.IsNullOrWhiteSpace(peticion.Motivo)
                ? motivoDefecto
                : peticion.Motivo.Trim();

            var usarTransaccion = _contexto.Database.IsRelational() && _contexto.Database.CurrentTransaction is null;
            await using var transaccion = usarTransaccion
                ? await _contexto.Database.BeginTransactionAsync()
                : null;

            try
            {
                await HabilitarDepuracionEnTransaccionAsync();

                var (desglose, taquillaSoles, comisionesSoles, netoSoles) =
                    await EliminarEventosEnOrdenSeguroAsync(empresaId, idsEliminar);

                var detalle = new DetalleActaDepuracionDto
                {
                    EventosEliminados = aEliminar,
                    EventosConservados = aConservar,
                    Desglose = desglose
                };

                var acta = CrearEntidadActa(
                    ambito: AmbitosDepuracion.Empresa,
                    tipoOperacion: tipoOperacion,
                    empresaId: empresa.Id,
                    nombreEmpresa: empresa.NombreComercial,
                    codigoColiseo: empresa.CodigoAcceso,
                    rucEmpresa: empresa.Ruc,
                    ejecutorId: ejecutor.Id,
                    ejecutorUsuario: ejecutor.NombreUsuario,
                    ejecutorNombre: ejecutor.NombreCompleto,
                    ejecutorRol: JerarquiaRoles.ObtenerEtiquetaRol(ejecutor.Rol),
                    motivo: motivo,
                    totalEventosAntes: eventos.Count,
                    totalEventosEliminados: aEliminar.Count,
                    totalEventosConservados: aConservar.Count,
                    totalUsuariosEliminados: 0,
                    totalEmpresasEliminadas: 0,
                    taquillaSoles: taquillaSoles,
                    comisionesSoles: comisionesSoles,
                    netoSoles: netoSoles,
                    detalle: detalle);

                _contexto.ActasDepuracionDatos.Add(acta);
                await _contexto.SaveChangesAsync();

                if (transaccion is not null)
                {
                    await transaccion.CommitAsync();
                }

                return MapearActaDto(acta);
            }
            catch
            {
                if (transaccion is not null)
                {
                    await transaccion.RollbackAsync();
                }
                throw;
            }
        }

        public async Task<ActaDepuracionDatosDto?> AplicarRetencionAutomaticaDosEventosAsync(
            int empresaId,
            int ejecutorId,
            string ejecutorUsuario,
            string ejecutorNombre,
            string ejecutorRol)
        {
            var empresa = await _contexto.EmpresasColiseo
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == empresaId);
            if (empresa is null)
            {
                return null;
            }

            var eventos = await ObtenerEventosOrdenadosEmpresaAsync(empresaId, empresa.NombreComercial);
            if (eventos.Count <= LimiteEventosActivosPorEmpresa)
            {
                return null;
            }

            var (aConservar, aEliminar) = ClasificarEventosRetencion(eventos);
            if (aEliminar.Count == 0)
            {
                return null;
            }

            var idsEliminar = aEliminar.Select(e => e.Id).ToList();
            var usarTransaccion = _contexto.Database.IsRelational() && _contexto.Database.CurrentTransaction is null;
            await using var transaccion = usarTransaccion
                ? await _contexto.Database.BeginTransactionAsync()
                : null;

            try
            {
                await HabilitarDepuracionEnTransaccionAsync();

                var (desglose, taquillaSoles, comisionesSoles, netoSoles) =
                    await EliminarEventosEnOrdenSeguroAsync(empresaId, idsEliminar);

                var detalle = new DetalleActaDepuracionDto
                {
                    EventosEliminados = aEliminar,
                    EventosConservados = aConservar,
                    Desglose = desglose
                };

                var acta = CrearEntidadActa(
                    ambito: AmbitosDepuracion.Empresa,
                    tipoOperacion: TiposOperacionDepuracion.RetencionAutomaticaDosEventos,
                    empresaId: empresa.Id,
                    nombreEmpresa: empresa.NombreComercial,
                    codigoColiseo: empresa.CodigoAcceso,
                    rucEmpresa: empresa.Ruc,
                    ejecutorId: ejecutorId,
                    ejecutorUsuario: ejecutorUsuario,
                    ejecutorNombre: ejecutorNombre,
                    ejecutorRol: ejecutorRol,
                    motivo: $"Política automática de retención: se conservan los {LimiteEventosActivosPorEmpresa} eventos más recientes y se depuran los anteriores.",
                    totalEventosAntes: eventos.Count,
                    totalEventosEliminados: aEliminar.Count,
                    totalEventosConservados: aConservar.Count,
                    totalUsuariosEliminados: 0,
                    totalEmpresasEliminadas: 0,
                    taquillaSoles: taquillaSoles,
                    comisionesSoles: comisionesSoles,
                    netoSoles: netoSoles,
                    detalle: detalle);

                _contexto.ActasDepuracionDatos.Add(acta);
                await _contexto.SaveChangesAsync();

                if (transaccion is not null)
                {
                    await transaccion.CommitAsync();
                }

                return MapearActaDto(acta);
            }
            catch
            {
                if (transaccion is not null)
                {
                    await transaccion.RollbackAsync();
                }
                throw;
            }
        }

        public async Task<List<ActaDepuracionDatosDto>> ObtenerActasEmpresaAsync(int empresaId)
        {
            var actas = await _contexto.ActasDepuracionDatos
                .AsNoTracking()
                .Where(a => a.EmpresaId == empresaId)
                .OrderByDescending(a => a.FechaEjecucionUtc)
                .ThenByDescending(a => a.Id)
                .Take(40)
                .ToListAsync();

            return actas.Select(MapearActaDto).ToList();
        }

        public async Task<ActaDepuracionDatosDto?> ObtenerActaEmpresaPorIdAsync(int empresaId, int actaId)
        {
            var acta = await _contexto.ActasDepuracionDatos
                .AsNoTracking()
                .FirstOrDefaultAsync(a => a.Id == actaId && a.EmpresaId == empresaId);

            return acta is null ? null : MapearActaDto(acta);
        }

        public async Task<ResumenSugerenciasPlataformaDto> ObtenerSugerenciasPlataformaAsync()
        {
            var ahoraUtc = DateTime.UtcNow;
            var ahoraOffset = DateTimeOffset.UtcNow;
            var limiteInactividadUtc = ahoraUtc.AddDays(-DiasUmbralInactividad);
            var limiteInvitacionSinUsoUtc = ahoraUtc.AddDays(-DiasInvitacionSinUso);

            var empresas = await _contexto.EmpresasColiseo
                .AsNoTracking()
                .OrderBy(e => e.Id)
                .ToListAsync();

            var usuarios = await _contexto.UsuariosSistema
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(u => u.Rol != RolUsuario.SecretarioActa && u.Rol != RolUsuario.PropietarioPlataforma)
                .ToListAsync();

            var eventos = await _contexto.EventosGallera
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Select(e => new { e.Id, e.EmpresaId, e.Estado, e.Fecha })
                .ToListAsync();

            var invitacionesExpiradas = await _contexto.InvitacionesPersonal
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(i => i.FechaExpiracion <= ahoraOffset && i.Estado != EstadoInvitacion.Aceptada.ToString())
                .Select(i => i.UsuarioSistemaId)
                .ToListAsync();
            var idsConInvitacionExpirada = invitacionesExpiradas.ToHashSet();

            // Verificación segura y cacheada en Clerk para detectar cuentas eliminadas externamente
            var clerkIdsUnicos = usuarios
                .Where(u => !string.IsNullOrWhiteSpace(u.ClerkUsuarioId))
                .Select(u => u.ClerkUsuarioId!.Trim())
                .Distinct(StringComparer.Ordinal)
                .ToList();

            var estadoClerkPorId = await VerificarExistenciaUsuariosClerkAsync(clerkIdsUnicos);

            var empresasPorId = empresas.ToDictionary(e => e.Id);
            var usuariosPorEmpresa = usuarios.GroupBy(u => u.EmpresaId).ToDictionary(g => g.Key, g => g.ToList());
            var eventosPorEmpresa = eventos.GroupBy(e => e.EmpresaId).ToDictionary(g => g.Key, g => g.ToList());

            var cuentasSugeridas = new List<SugerenciaCuentaInexistenteDto>();
            var dueniosEliminadosClerkPorEmpresa = new HashSet<int>();

            foreach (var u in usuarios)
            {
                var diasSinActividad = CalcularDiasSinActividad(u.UltimoAcceso, u.FechaCreacion, ahoraUtc);
                var noExisteClerk = !string.IsNullOrWhiteSpace(u.ClerkUsuarioId)
                    && estadoClerkPorId.TryGetValue(u.ClerkUsuarioId.Trim(), out var existe)
                    && existe == false;

                string? razon = null;
                string? etiqueta = null;

                if (noExisteClerk)
                {
                    razon = "NoExisteEnClerk";
                    etiqueta = "Cuenta eliminada o inexistente en Clerk";
                    if (u.Rol == RolUsuario.Duenio)
                    {
                        dueniosEliminadosClerkPorEmpresa.Add(u.EmpresaId);
                    }
                }
                else if (!u.Activo)
                {
                    razon = "CuentaDesactivada";
                    etiqueta = "Usuario desactivado";
                }
                else if (u.UltimoAcceso is null
                    && idsConInvitacionExpirada.Contains(u.Id)
                    && u.FechaCreacion <= limiteInvitacionSinUsoUtc)
                {
                    razon = "InvitacionExpiradaSinUso";
                    etiqueta = "Invitación vencida y nunca ingresó";
                }
                else if (diasSinActividad >= DiasUmbralInactividad)
                {
                    razon = "InactivaProlongada";
                    etiqueta = $"Sin actividad por {diasSinActividad} días";
                }

                if (razon is null)
                {
                    continue;
                }

                var emp = empresasPorId.GetValueOrDefault(u.EmpresaId);
                cuentasSugeridas.Add(new SugerenciaCuentaInexistenteDto
                {
                    UsuarioId = u.Id,
                    NombreCompleto = u.NombreCompleto,
                    NombreUsuario = u.NombreUsuario,
                    CorreoElectronico = u.CorreoElectronico,
                    RolEtiqueta = JerarquiaRoles.ObtenerEtiquetaRol(u.Rol),
                    EmpresaId = u.EmpresaId,
                    NombreEmpresa = emp?.NombreComercial ?? "Empresa desconocida",
                    CodigoColiseo = emp?.CodigoAcceso ?? "-",
                    RazonSugerencia = razon,
                    RazonEtiqueta = etiqueta!,
                    UltimoAcceso = u.UltimoAcceso,
                    DiasSinActividad = diasSinActividad,
                    EliminableDirectamente = u.Rol != RolUsuario.Duenio
                });
            }

            var empresasAbandonadas = new List<SugerenciaEmpresaDepuracionDto>();
            var empresasConExceso = new List<SugerenciaEmpresaDepuracionDto>();

            foreach (var emp in empresas)
            {
                var listaUsuarios = usuariosPorEmpresa.GetValueOrDefault(emp.Id) ?? new();
                var listaEventos = eventosPorEmpresa.GetValueOrDefault(emp.Id) ?? new();

                var ultimoAccesoEmpresa = listaUsuarios
                    .Where(u => u.UltimoAcceso.HasValue)
                    .Select(u => u.UltimoAcceso!.Value)
                    .DefaultIfEmpty()
                    .Max();
                var fechaRefEmpresa = ultimoAccesoEmpresa != default
                    ? ultimoAccesoEmpresa
                    : emp.FechaRegistro.UtcDateTime;
                var diasSinActEmpresa = Math.Max(0, (int)Math.Floor((ahoraUtc - fechaRefEmpresa).TotalDays));

                var hayEventosNoFinalizados = listaEventos.Any(e => e.Estado != EstadoEvento.Finalizado);
                var tieneActivos = listaUsuarios.Any(u => u.Activo);
                var duenioNoExisteClerk = dueniosEliminadosClerkPorEmpresa.Contains(emp.Id);

                string? razonAbandono = null;
                if (!emp.Activa)
                {
                    razonAbandono = "Empresa marcada como inactiva";
                }
                else if (duenioNoExisteClerk)
                {
                    razonAbandono = "La cuenta del dueño ya no existe en Clerk";
                }
                else if (!tieneActivos)
                {
                    razonAbandono = "No tiene ningún usuario activo";
                }
                else if (!hayEventosNoFinalizados && diasSinActEmpresa >= DiasUmbralInactividad)
                {
                    razonAbandono = $"Sin accesos ni eventos activos en {diasSinActEmpresa} días";
                }

                if (razonAbandono is not null)
                {
                    empresasAbandonadas.Add(new SugerenciaEmpresaDepuracionDto
                    {
                        EmpresaId = emp.Id,
                        NombreComercial = emp.NombreComercial,
                        CodigoColiseo = emp.CodigoAcceso,
                        Ciudad = emp.Ciudad,
                        Activa = emp.Activa,
                        TotalEventos = listaEventos.Count,
                        EventosExcedentesSobreDos = Math.Max(0, listaEventos.Count - LimiteEventosActivosPorEmpresa),
                        TotalUsuarios = listaUsuarios.Count,
                        DiasSinActividad = diasSinActEmpresa,
                        EsEmpresaAbandonada = true,
                        RazonSugerencia = razonAbandono
                    });
                }

                if (listaEventos.Count > LimiteEventosActivosPorEmpresa)
                {
                    var excedentesFinalizados = listaEventos
                        .OrderBy(e => e.Estado == EstadoEvento.Finalizado ? 1 : 0)
                        .ThenByDescending(e => e.Fecha)
                        .ThenByDescending(e => e.Id)
                        .Skip(LimiteEventosActivosPorEmpresa)
                        .Count(e => e.Estado == EstadoEvento.Finalizado);

                    if (excedentesFinalizados > 0)
                    {
                        empresasConExceso.Add(new SugerenciaEmpresaDepuracionDto
                        {
                            EmpresaId = emp.Id,
                            NombreComercial = emp.NombreComercial,
                            CodigoColiseo = emp.CodigoAcceso,
                            Ciudad = emp.Ciudad,
                            Activa = emp.Activa,
                            TotalEventos = listaEventos.Count,
                            EventosExcedentesSobreDos = excedentesFinalizados,
                            TotalUsuarios = listaUsuarios.Count,
                            DiasSinActividad = diasSinActEmpresa,
                            EsEmpresaAbandonada = razonAbandono is not null,
                            RazonSugerencia = $"Acumula {listaEventos.Count} eventos (supera el límite de {LimiteEventosActivosPorEmpresa})"
                        });
                    }
                }
            }

            var totalSugerencias = cuentasSugeridas.Count + empresasAbandonadas.Count + empresasConExceso.Count;

            return new ResumenSugerenciasPlataformaDto
            {
                LimiteEventosPorEmpresa = LimiteEventosActivosPorEmpresa,
                DiasUmbralInactividad = DiasUmbralInactividad,
                TotalSugerenciasPendientes = totalSugerencias,
                FechaConsulta = ahoraOffset,
                CuentasSugeridasEliminar = cuentasSugeridas
                    .OrderByDescending(c => c.RazonSugerencia == "NoExisteEnClerk")
                    .ThenByDescending(c => c.DiasSinActividad)
                    .ToList(),
                EmpresasAbandonadasSugeridas = empresasAbandonadas
                    .OrderByDescending(e => e.DiasSinActividad)
                    .ToList(),
                EmpresasConExcesoEventos = empresasConExceso
                    .OrderByDescending(e => e.EventosExcedentesSobreDos)
                    .ToList()
            };
        }

        public async Task<ActaDepuracionDatosDto> EjecutarDepuracionPlataformaAsync(
            int propietarioId,
            string nombreUsuarioPropietario,
            string nombreCompletoPropietario,
            PeticionEjecutarDepuracionPlataformaDto peticion)
        {
            if (!string.Equals((peticion.TextoConfirmacion ?? string.Empty).Trim(), "ELIMINAR", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Escribe exactamente ELIMINAR para confirmar la depuración.");
            }

            var empresasEliminarIds = (peticion.EmpresaIdsEliminar ?? new()).Distinct().ToList();
            var empresasRecortarIds = (peticion.EmpresaIdsRecortarADosEventos ?? new())
                .Distinct()
                .Where(id => !empresasEliminarIds.Contains(id))
                .ToList();
            var usuariosEliminarIds = (peticion.UsuarioIdsEliminar ?? new()).Distinct().ToList();

            if (empresasEliminarIds.Count == 0 && empresasRecortarIds.Count == 0 && usuariosEliminarIds.Count == 0)
            {
                throw new InvalidOperationException("Selecciona al menos una empresa o usuario sugerido para depurar.");
            }

            var motivo = string.IsNullOrWhiteSpace(peticion.Motivo)
                ? "Depuración de espacio y limpieza de cuentas/eventos antiguos desde Panel de Plataforma."
                : peticion.Motivo.Trim();

            var desgloseTotal = new DesgloseTablasDepuracionDto();
            var eventosEliminadosTotales = new List<EventoResumenDepuracionDto>();
            var eventosConservadosTotales = new List<EventoResumenDepuracionDto>();
            var usuariosEliminadosDetalle = new List<UsuarioEliminadoDepuracionDto>();
            var empresasEliminadasDetalle = new List<EmpresaEliminadaDepuracionDto>();
            decimal taquillaTotal = 0m;
            decimal comisionesTotal = 0m;
            decimal netoTotal = 0m;
            int totalEventosAntes = 0;

            var usarTransaccion = _contexto.Database.IsRelational() && _contexto.Database.CurrentTransaction is null;
            await using var transaccion = usarTransaccion
                ? await _contexto.Database.BeginTransactionAsync()
                : null;

            try
            {
                await HabilitarDepuracionEnTransaccionAsync();

                // 1. Recortar empresas seleccionadas a máximo 2 eventos más recientes
                foreach (var empId in empresasRecortarIds)
                {
                    var emp = await _contexto.EmpresasColiseo.AsNoTracking().FirstOrDefaultAsync(e => e.Id == empId);
                    if (emp is null) continue;

                    var eventos = await ObtenerEventosOrdenadosEmpresaAsync(empId, emp.NombreComercial);
                    var (conservar, eliminar) = ClasificarEventosRetencion(eventos);
                    if (eliminar.Count == 0) continue;

                    totalEventosAntes += eventos.Count;
                    var (desg, taq, com, net) = await EliminarEventosEnOrdenSeguroAsync(
                        empId,
                        eliminar.Select(e => e.Id).ToList());

                    SumarDesglose(desgloseTotal, desg);
                    taquillaTotal += taq;
                    comisionesTotal += com;
                    netoTotal += net;
                    eventosEliminadosTotales.AddRange(eliminar);
                    eventosConservadosTotales.AddRange(conservar);
                }

                // 2. Eliminar usuarios individuales seleccionados que no pertenezcan a empresas que se van a borrar completas
                var usuariosCandidatos = await _contexto.UsuariosSistema
                    .IgnoreQueryFilters()
                    .Include(u => u.Empresa)
                    .Where(u => usuariosEliminarIds.Contains(u.Id)
                        && !empresasEliminarIds.Contains(u.EmpresaId)
                        && u.Rol != RolUsuario.PropietarioPlataforma)
                    .ToListAsync();

                foreach (var u in usuariosCandidatos)
                {
                    var tieneReferenciasContables = await UsuarioTieneReferenciasOperativasAsync(u.Id);
                    if (tieneReferenciasContables)
                    {
                        if (u.Rol == RolUsuario.Duenio)
                        {
                            throw new InvalidOperationException(
                                $"El dueño @{u.NombreUsuario} tiene eventos u operaciones registradas. Para eliminarlo debes seleccionar la eliminación completa de su empresa ({u.Empresa?.NombreComercial}).");
                        }

                        throw new InvalidOperationException(
                            $"El usuario @{u.NombreUsuario} participa en registros contables o peleas activas de su coliseo. Recorta primero sus eventos antiguos o elimina la empresa completa.");
                    }

                    await EliminarUsuarioSinReferenciasContablesAsync(u);
                    desgloseTotal.Usuarios++;
                    usuariosEliminadosDetalle.Add(new UsuarioEliminadoDepuracionDto
                    {
                        UsuarioId = u.Id,
                        NombreUsuario = u.NombreUsuario,
                        NombreCompleto = u.NombreCompleto,
                        RolEtiqueta = JerarquiaRoles.ObtenerEtiquetaRol(u.Rol),
                        NombreEmpresa = u.Empresa?.NombreComercial ?? "-",
                        Motivo = "Cuenta inexistente o inactiva depurada desde Plataforma"
                    });
                    InvalidarCacheUsuario(u);
                }

                // 3. Eliminar empresas abandonadas/inexistentes completas con todos sus datos
                var empresasBorrar = await _contexto.EmpresasColiseo
                    .Where(e => empresasEliminarIds.Contains(e.Id))
                    .ToListAsync();

                var ahoraValidacionUtc = DateTime.UtcNow;
                foreach (var emp in empresasBorrar)
                {
                    var usuariosEmpValidar = await _contexto.UsuariosSistema
                        .IgnoreQueryFilters()
                        .AsNoTracking()
                        .Where(u => u.EmpresaId == emp.Id && u.Rol != RolUsuario.PropietarioPlataforma)
                        .Select(u => new { u.Activo, u.Rol, u.UltimoAcceso, u.ClerkUsuarioId })
                        .ToListAsync();

                    var tieneEventosNoFinalizados = await _contexto.EventosGallera
                        .IgnoreQueryFilters()
                        .AsNoTracking()
                        .AnyAsync(e => e.EmpresaId == emp.Id && e.Estado != EstadoEvento.Finalizado);

                    var ultimoAccesoEmp = usuariosEmpValidar
                        .Where(u => u.UltimoAcceso.HasValue)
                        .Select(u => u.UltimoAcceso!.Value)
                        .DefaultIfEmpty()
                        .Max();
                    var fechaRefEmp = ultimoAccesoEmp != default
                        ? ultimoAccesoEmp
                        : emp.FechaRegistro.UtcDateTime;
                    var diasSinActividadEmp = Math.Max(0, (int)Math.Floor((ahoraValidacionUtc - fechaRefEmp).TotalDays));
                    var tieneUsuariosActivos = usuariosEmpValidar.Any(u => u.Activo);

                    var esElegiblePorAbandono = !emp.Activa
                        || !tieneUsuariosActivos
                        || (!tieneEventosNoFinalizados && diasSinActividadEmp >= DiasUmbralInactividad);

                    if (!esElegiblePorAbandono)
                    {
                        var clerkIdsDuenios = usuariosEmpValidar
                            .Where(u => u.Rol == RolUsuario.Duenio && !string.IsNullOrWhiteSpace(u.ClerkUsuarioId))
                            .Select(u => u.ClerkUsuarioId!.Trim())
                            .Distinct(StringComparer.Ordinal)
                            .ToList();

                        if (clerkIdsDuenios.Count > 0)
                        {
                            var estadoClerkDuenio = await VerificarExistenciaUsuariosClerkAsync(clerkIdsDuenios);
                            esElegiblePorAbandono = clerkIdsDuenios.Any(idClerk =>
                                estadoClerkDuenio.TryGetValue(idClerk, out var existeClerk) && existeClerk == false);
                        }
                    }

                    if (!esElegiblePorAbandono)
                    {
                        throw new InvalidOperationException(
                            $"La empresa '{emp.NombreComercial}' no cumple los criterios de inactividad o abandono ({DiasUmbralInactividad} días sin actividad) para eliminarse desde Plataforma.");
                    }

                    var eventos = await ObtenerEventosOrdenadosEmpresaAsync(emp.Id, emp.NombreComercial);
                    totalEventosAntes += eventos.Count;

                    if (eventos.Count > 0)
                    {
                        var (desg, taq, com, net) = await EliminarEventosEnOrdenSeguroAsync(
                            emp.Id,
                            eventos.Select(e => e.Id).ToList());
                        SumarDesglose(desgloseTotal, desg);
                        taquillaTotal += taq;
                        comisionesTotal += com;
                        netoTotal += net;
                        eventosEliminadosTotales.AddRange(eventos);
                    }

                    // Limpiar auditorías sin evento de esta empresa
                    var auditoriasRestantes = await _contexto.RegistrosAuditoria
                        .IgnoreQueryFilters()
                        .Where(r => r.EmpresaId == emp.Id)
                        .ToListAsync();
                    if (auditoriasRestantes.Count > 0)
                    {
                        desgloseTotal.RegistrosAuditoria += auditoriasRestantes.Count;
                        _contexto.RegistrosAuditoria.RemoveRange(auditoriasRestantes);
                        await _contexto.SaveChangesAsync();
                    }

                    var usuariosEmp = await _contexto.UsuariosSistema
                        .IgnoreQueryFilters()
                        .Where(u => u.EmpresaId == emp.Id)
                        .ToListAsync();
                    var idsUsuariosEmp = usuariosEmp.Select(u => u.Id).ToList();

                    if (idsUsuariosEmp.Count > 0)
                    {
                        var accesos = await _contexto.AccesosRapidosDispositivo
                            .Where(a => a.UsuarioSistemaId.HasValue && idsUsuariosEmp.Contains(a.UsuarioSistemaId.Value))
                            .ToListAsync();
                        if (accesos.Count > 0)
                        {
                            _contexto.AccesosRapidosDispositivo.RemoveRange(accesos);
                        }

                        var bitacorasRef = await _contexto.BitacoraPlataforma
                            .Where(b => b.UsuarioAfectadoId.HasValue && idsUsuariosEmp.Contains(b.UsuarioAfectadoId.Value))
                            .ToListAsync();
                        foreach (var bit in bitacorasRef)
                        {
                            bit.UsuarioAfectadoId = null;
                        }
                    }

                    var invitaciones = await _contexto.InvitacionesPersonal
                        .IgnoreQueryFilters()
                        .Where(i => i.EmpresaId == emp.Id)
                        .ToListAsync();
                    if (invitaciones.Count > 0) _contexto.InvitacionesPersonal.RemoveRange(invitaciones);

                    var personalEv = await _contexto.PersonalEvento
                        .IgnoreQueryFilters()
                        .Where(p => p.EmpresaId == emp.Id)
                        .ToListAsync();
                    if (personalEv.Count > 0) _contexto.PersonalEvento.RemoveRange(personalEv);

                    var dueniosEmp = await _contexto.DueniosEmpresa
                        .IgnoreQueryFilters()
                        .Where(d => d.EmpresaId == emp.Id)
                        .ToListAsync();
                    if (dueniosEmp.Count > 0) _contexto.DueniosEmpresa.RemoveRange(dueniosEmp);

                    await _contexto.SaveChangesAsync();

                    foreach (var u in usuariosEmp)
                    {
                        desgloseTotal.Usuarios++;
                        usuariosEliminadosDetalle.Add(new UsuarioEliminadoDepuracionDto
                        {
                            UsuarioId = u.Id,
                            NombreUsuario = u.NombreUsuario,
                            NombreCompleto = u.NombreCompleto,
                            RolEtiqueta = JerarquiaRoles.ObtenerEtiquetaRol(u.Rol),
                            NombreEmpresa = emp.NombreComercial,
                            Motivo = "Eliminación integral de empresa inexistente/abandonada"
                        });
                        InvalidarCacheUsuario(u);
                    }

                    if (usuariosEmp.Count > 0)
                    {
                        _contexto.UsuariosSistema.RemoveRange(usuariosEmp);
                        await _contexto.SaveChangesAsync();
                    }

                    // Desvincular actas previas que apuntaban a la empresa antes de borrarla
                    var actasPrevias = await _contexto.ActasDepuracionDatos
                        .Where(a => a.EmpresaId == emp.Id)
                        .ToListAsync();
                    foreach (var actaPrevia in actasPrevias)
                    {
                        actaPrevia.EmpresaId = null;
                    }
                    await _contexto.SaveChangesAsync();

                    _contexto.EmpresasColiseo.Remove(emp);
                    await _contexto.SaveChangesAsync();

                    desgloseTotal.Empresas++;
                    empresasEliminadasDetalle.Add(new EmpresaEliminadaDepuracionDto
                    {
                        EmpresaId = emp.Id,
                        NombreComercial = emp.NombreComercial,
                        CodigoColiseo = emp.CodigoAcceso,
                        Motivo = "Empresa inexistente/abandonada depurada desde Plataforma"
                    });
                }

                var detalle = new DetalleActaDepuracionDto
                {
                    EventosEliminados = eventosEliminadosTotales,
                    EventosConservados = eventosConservadosTotales,
                    UsuariosEliminados = usuariosEliminadosDetalle,
                    EmpresasEliminadas = empresasEliminadasDetalle,
                    Desglose = desgloseTotal
                };

                var acta = CrearEntidadActa(
                    ambito: AmbitosDepuracion.Plataforma,
                    tipoOperacion: TiposOperacionDepuracion.DepuracionSugerenciasPlataforma,
                    empresaId: null,
                    nombreEmpresa: empresasEliminadasDetalle.Count == 1
                        ? empresasEliminadasDetalle[0].NombreComercial
                        : "Gestión Global de Plataforma",
                    codigoColiseo: empresasEliminadasDetalle.Count == 1
                        ? empresasEliminadasDetalle[0].CodigoColiseo
                        : "PLATAFORMA",
                    rucEmpresa: null,
                    ejecutorId: propietarioId,
                    ejecutorUsuario: nombreUsuarioPropietario,
                    ejecutorNombre: nombreCompletoPropietario,
                    ejecutorRol: "Propietario de la Plataforma",
                    motivo: motivo,
                    totalEventosAntes: totalEventosAntes,
                    totalEventosEliminados: eventosEliminadosTotales.Count,
                    totalEventosConservados: eventosConservadosTotales.Count,
                    totalUsuariosEliminados: usuariosEliminadosDetalle.Count,
                    totalEmpresasEliminadas: empresasEliminadasDetalle.Count,
                    taquillaSoles: taquillaTotal,
                    comisionesSoles: comisionesTotal,
                    netoSoles: netoTotal,
                    detalle: detalle);

                _contexto.ActasDepuracionDatos.Add(acta);

                var resumenBitacora =
                    $"Acta {acta.CodigoActa}: {empresasEliminadasDetalle.Count} empresa(s), {usuariosEliminadosDetalle.Count} usuario(s) y {eventosEliminadosTotales.Count} evento(s) depurados.";
                _contexto.BitacoraPlataforma.Add(new BitacoraPlataforma
                {
                    PropietarioId = propietarioId,
                    NombreUsuarioPropietario = nombreUsuarioPropietario,
                    NombreCompletoPropietario = nombreCompletoPropietario,
                    UsuarioAfectadoId = null,
                    NombreUsuarioAfectado = "depuracion",
                    NombrePersonaAfectada = "Depuración de Plataforma",
                    TipoAccion = "DepuracionDatos",
                    Motivo = motivo,
                    Detalle = resumenBitacora.Length > 600 ? resumenBitacora[..600] : resumenBitacora,
                    FechaRegistro = DateTimeOffset.UtcNow
                });

                await _contexto.SaveChangesAsync();

                if (transaccion is not null)
                {
                    await transaccion.CommitAsync();
                }

                return MapearActaDto(acta);
            }
            catch
            {
                if (transaccion is not null)
                {
                    await transaccion.RollbackAsync();
                }
                throw;
            }
        }

        public async Task<List<ActaDepuracionDatosDto>> ObtenerActasPlataformaAsync()
        {
            var actas = await _contexto.ActasDepuracionDatos
                .AsNoTracking()
                .Where(a => a.Ambito == AmbitosDepuracion.Plataforma)
                .OrderByDescending(a => a.FechaEjecucionUtc)
                .ThenByDescending(a => a.Id)
                .Take(50)
                .ToListAsync();

            return actas.Select(MapearActaDto).ToList();
        }

        public async Task<ActaDepuracionDatosDto?> ObtenerActaPlataformaPorIdAsync(int actaId)
        {
            var acta = await _contexto.ActasDepuracionDatos
                .AsNoTracking()
                .FirstOrDefaultAsync(a => a.Id == actaId && a.Ambito == AmbitosDepuracion.Plataforma);

            return acta is null ? null : MapearActaDto(acta);
        }

        private async Task<List<EventoResumenDepuracionDto>> ObtenerEventosOrdenadosEmpresaAsync(
            int empresaId,
            string nombreEmpresa)
        {
            var eventos = await _contexto.EventosGallera
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(e => e.EmpresaId == empresaId)
                .OrderByDescending(e => e.Fecha)
                .ThenByDescending(e => e.Id)
                .Select(e => new EventoResumenDepuracionDto
                {
                    Id = e.Id,
                    NumeroEvento = e.NumeroEvento,
                    Nombre = e.Nombre,
                    Fecha = e.Fecha,
                    Estado = e.Estado.ToString(),
                    EmpresaNombre = nombreEmpresa
                })
                .ToListAsync();

            return eventos;
        }

        private static (List<EventoResumenDepuracionDto> Conservar, List<EventoResumenDepuracionDto> Eliminar)
            ClasificarEventosRetencion(List<EventoResumenDepuracionDto> eventos)
        {
            var estadoFinalizado = EstadoEvento.Finalizado.ToString();
            var ordenadosPrioridad = eventos
                .OrderBy(e => e.Estado == estadoFinalizado ? 1 : 0)
                .ThenByDescending(e => e.Fecha)
                .ThenByDescending(e => e.Id)
                .ToList();

            var conservar = ordenadosPrioridad.Take(LimiteEventosActivosPorEmpresa).ToList();
            var excedentes = ordenadosPrioridad.Skip(LimiteEventosActivosPorEmpresa).ToList();

            // Los eventos abiertos o en curso nunca se eliminan en una retención automática/estándar
            var noFinalizadosExcedentes = excedentes.Where(e => e.Estado != estadoFinalizado).ToList();
            if (noFinalizadosExcedentes.Count > 0)
            {
                conservar.AddRange(noFinalizadosExcedentes);
            }

            var eliminar = excedentes.Where(e => e.Estado == estadoFinalizado).ToList();
            return (conservar, eliminar);
        }

        private async Task HabilitarDepuracionEnTransaccionAsync()
        {
            if (_contexto.Database.IsRelational())
            {
                await _contexto.Database.ExecuteSqlRawAsync(
                    "SELECT set_config('app.depuracion_autorizada', 'on', true);");
            }
        }

        private async Task<(DesgloseTablasDepuracionDto Desglose, decimal TaquillaSoles, decimal ComisionesSoles, decimal NetoSoles)>
            CalcularImpactoEventosAsync(int empresaId, List<int> eventoIds)
        {
            var desglose = new DesgloseTablasDepuracionDto();
            if (eventoIds.Count == 0)
            {
                return (desglose, 0m, 0m, 0m);
            }

            desglose.Eventos = await _contexto.EventosGallera.IgnoreQueryFilters()
                .CountAsync(e => e.EmpresaId == empresaId && eventoIds.Contains(e.Id));
            desglose.Galpones = await _contexto.Galpones.IgnoreQueryFilters()
                .CountAsync(x => eventoIds.Contains(x.EventoId));
            desglose.Gallos = await _contexto.GallosCombate.IgnoreQueryFilters()
                .CountAsync(x => eventoIds.Contains(x.EventoId));
            var peleaIds = await _contexto.PeleasCombate.IgnoreQueryFilters()
                .Where(p => eventoIds.Contains(p.EventoId))
                .Select(p => p.Id)
                .ToListAsync();
            desglose.Peleas = peleaIds.Count;
            desglose.Dictamenes = peleaIds.Count == 0
                ? 0
                : await _contexto.DictamenesPelea.IgnoreQueryFilters()
                    .CountAsync(d => peleaIds.Contains(d.PeleaId));
            desglose.Reingresos = await _contexto.ReingresosGallo.IgnoreQueryFilters()
                .CountAsync(x => eventoIds.Contains(x.EventoId));
            desglose.VentasTaquilla = await _contexto.VentasTaquilla.IgnoreQueryFilters()
                .CountAsync(x => eventoIds.Contains(x.EventoId));
            desglose.VentanasApuesta = await _contexto.VentanasApuestasPelea.IgnoreQueryFilters()
                .CountAsync(x => eventoIds.Contains(x.EventoId));
            desglose.PactosApuesta = await _contexto.PactosApuesta.IgnoreQueryFilters()
                .CountAsync(x => eventoIds.Contains(x.EventoId));
            desglose.PagosInscripcion = await _contexto.PagosInscripcion.IgnoreQueryFilters()
                .CountAsync(x => eventoIds.Contains(x.EventoId));
            desglose.AportesApuesta = await _contexto.AportesApuestas.IgnoreQueryFilters()
                .CountAsync(x => eventoIds.Contains(x.EventoId));
            desglose.EmparejamientosApuesta = await _contexto.EmparejamientosApuestas.IgnoreQueryFilters()
                .CountAsync(x => eventoIds.Contains(x.EventoId));
            desglose.AperturasCaja = await _contexto.AperturasCajaTesoreria.IgnoreQueryFilters()
                .CountAsync(x => eventoIds.Contains(x.EventoId));
            desglose.MovimientosTesoreria = await _contexto.MovimientosTesoreria.IgnoreQueryFilters()
                .CountAsync(x => eventoIds.Contains(x.EventoId));
            desglose.CortesCaja = await _contexto.CortesCajaTesoreria.IgnoreQueryFilters()
                .CountAsync(x => eventoIds.Contains(x.EventoId));
            desglose.BitacoraTesoreria = await _contexto.BitacoraTesoreria.IgnoreQueryFilters()
                .CountAsync(x => eventoIds.Contains(x.EventoId));
            desglose.RegistrosAuditoria = await _contexto.RegistrosAuditoria.IgnoreQueryFilters()
                .CountAsync(x => x.EventoId.HasValue && eventoIds.Contains(x.EventoId.Value));

            var taquillaSoles = await _contexto.VentasTaquilla.IgnoreQueryFilters()
                .Where(v => eventoIds.Contains(v.EventoId))
                .SumAsync(v => (decimal?)v.TotalSoles) ?? 0m;

            var movimientosResumen = await _contexto.MovimientosTesoreria.IgnoreQueryFilters()
                .Where(m => eventoIds.Contains(m.EventoId) && !m.Anulado)
                .Select(m => new { m.Tipo, m.Categoria, m.MontoSoles })
                .ToListAsync();

            var comisionesSoles = movimientosResumen
                .Where(m => m.Categoria == CatalogosTesoreria.CategoriaComisionApuestas)
                .Sum(m => m.MontoSoles);
            var ingresos = movimientosResumen.Where(m => m.Tipo == TipoMovimientoTesoreria.Ingreso).Sum(m => m.MontoSoles);
            var egresos = movimientosResumen.Where(m => m.Tipo == TipoMovimientoTesoreria.Egreso).Sum(m => m.MontoSoles);

            return (desglose, taquillaSoles, comisionesSoles, ingresos - egresos);
        }

        private async Task<(DesgloseTablasDepuracionDto Desglose, decimal TaquillaSoles, decimal ComisionesSoles, decimal NetoSoles)>
            EliminarEventosEnOrdenSeguroAsync(int empresaId, List<int> eventoIds)
        {
            var impacto = await CalcularImpactoEventosAsync(empresaId, eventoIds);
            if (eventoIds.Count == 0)
            {
                return impacto;
            }

            // 1. Tesorería (orden estricto por autorreferencias y Restrict)
            var bitacoras = await _contexto.BitacoraTesoreria.IgnoreQueryFilters()
                .Where(x => eventoIds.Contains(x.EventoId)).ToListAsync();
            if (bitacoras.Count > 0)
            {
                _contexto.BitacoraTesoreria.RemoveRange(bitacoras);
                await _contexto.SaveChangesAsync();
            }

            var cortes = await _contexto.CortesCajaTesoreria.IgnoreQueryFilters()
                .Where(x => eventoIds.Contains(x.EventoId)).ToListAsync();
            if (cortes.Count > 0)
            {
                foreach (var c in cortes.Where(c => c.CorteOrigenId.HasValue))
                {
                    c.CorteOrigenId = null;
                }
                await _contexto.SaveChangesAsync();
                _contexto.CortesCajaTesoreria.RemoveRange(cortes);
                await _contexto.SaveChangesAsync();
            }

            var movimientos = await _contexto.MovimientosTesoreria.IgnoreQueryFilters()
                .Where(x => eventoIds.Contains(x.EventoId)).ToListAsync();
            if (movimientos.Count > 0)
            {
                foreach (var m in movimientos.Where(m => m.MovimientoOrigenId.HasValue))
                {
                    m.MovimientoOrigenId = null;
                }
                await _contexto.SaveChangesAsync();
                _contexto.MovimientosTesoreria.RemoveRange(movimientos);
                await _contexto.SaveChangesAsync();
            }

            var aperturas = await _contexto.AperturasCajaTesoreria.IgnoreQueryFilters()
                .Where(x => eventoIds.Contains(x.EventoId)).ToListAsync();
            if (aperturas.Count > 0)
            {
                _contexto.AperturasCajaTesoreria.RemoveRange(aperturas);
                await _contexto.SaveChangesAsync();
            }

            // 2. Apuestas
            var emparejamientos = await _contexto.EmparejamientosApuestas.IgnoreQueryFilters()
                .Where(x => eventoIds.Contains(x.EventoId)).ToListAsync();
            if (emparejamientos.Count > 0)
            {
                _contexto.EmparejamientosApuestas.RemoveRange(emparejamientos);
                await _contexto.SaveChangesAsync();
            }

            var aportes = await _contexto.AportesApuestas.IgnoreQueryFilters()
                .Where(x => eventoIds.Contains(x.EventoId)).ToListAsync();
            if (aportes.Count > 0)
            {
                _contexto.AportesApuestas.RemoveRange(aportes);
                await _contexto.SaveChangesAsync();
            }

            var pactos = await _contexto.PactosApuesta.IgnoreQueryFilters()
                .Where(x => eventoIds.Contains(x.EventoId)).ToListAsync();
            if (pactos.Count > 0)
            {
                _contexto.PactosApuesta.RemoveRange(pactos);
                await _contexto.SaveChangesAsync();
            }

            var ventanas = await _contexto.VentanasApuestasPelea.IgnoreQueryFilters()
                .Where(x => eventoIds.Contains(x.EventoId)).ToListAsync();
            if (ventanas.Count > 0)
            {
                _contexto.VentanasApuestasPelea.RemoveRange(ventanas);
                await _contexto.SaveChangesAsync();
            }

            // 3. Combates, gallos y galpones
            var peleas = await _contexto.PeleasCombate.IgnoreQueryFilters()
                .Where(x => eventoIds.Contains(x.EventoId)).ToListAsync();
            if (peleas.Count > 0)
            {
                var peleaIds = peleas.Select(p => p.Id).ToList();
                var dictamenes = await _contexto.DictamenesPelea.IgnoreQueryFilters()
                    .Where(d => peleaIds.Contains(d.PeleaId)).ToListAsync();
                if (dictamenes.Count > 0)
                {
                    _contexto.DictamenesPelea.RemoveRange(dictamenes);
                    await _contexto.SaveChangesAsync();
                }

                _contexto.PeleasCombate.RemoveRange(peleas);
                await _contexto.SaveChangesAsync();
            }

            var reingresos = await _contexto.ReingresosGallo.IgnoreQueryFilters()
                .Where(x => eventoIds.Contains(x.EventoId)).ToListAsync();
            if (reingresos.Count > 0)
            {
                _contexto.ReingresosGallo.RemoveRange(reingresos);
                await _contexto.SaveChangesAsync();
            }

            var gallos = await _contexto.GallosCombate.IgnoreQueryFilters()
                .Where(x => eventoIds.Contains(x.EventoId)).ToListAsync();
            if (gallos.Count > 0)
            {
                _contexto.GallosCombate.RemoveRange(gallos);
                await _contexto.SaveChangesAsync();
            }

            var pagosInscripcion = await _contexto.PagosInscripcion.IgnoreQueryFilters()
                .Where(x => eventoIds.Contains(x.EventoId)).ToListAsync();
            if (pagosInscripcion.Count > 0)
            {
                _contexto.PagosInscripcion.RemoveRange(pagosInscripcion);
                await _contexto.SaveChangesAsync();
            }

            var galpones = await _contexto.Galpones.IgnoreQueryFilters()
                .Where(x => eventoIds.Contains(x.EventoId)).ToListAsync();
            if (galpones.Count > 0)
            {
                _contexto.Galpones.RemoveRange(galpones);
                await _contexto.SaveChangesAsync();
            }

            // 4. Taquilla, auditoría y desvinculación de personal
            var ventas = await _contexto.VentasTaquilla.IgnoreQueryFilters()
                .Where(x => eventoIds.Contains(x.EventoId)).ToListAsync();
            if (ventas.Count > 0)
            {
                _contexto.VentasTaquilla.RemoveRange(ventas);
                await _contexto.SaveChangesAsync();
            }

            var auditorias = await _contexto.RegistrosAuditoria.IgnoreQueryFilters()
                .Where(x => x.EventoId.HasValue && eventoIds.Contains(x.EventoId.Value)).ToListAsync();
            if (auditorias.Count > 0)
            {
                _contexto.RegistrosAuditoria.RemoveRange(auditorias);
                await _contexto.SaveChangesAsync();
            }

            var personalVinculado = await _contexto.PersonalEvento.IgnoreQueryFilters()
                .Where(x => x.EventoId.HasValue && eventoIds.Contains(x.EventoId.Value)).ToListAsync();
            foreach (var p in personalVinculado)
            {
                p.EventoId = null;
            }

            var invitacionesVinculadas = await _contexto.InvitacionesPersonal.IgnoreQueryFilters()
                .Where(x => x.EventoId.HasValue && eventoIds.Contains(x.EventoId.Value)).ToListAsync();
            foreach (var i in invitacionesVinculadas)
            {
                i.EventoId = null;
            }
            if (personalVinculado.Count > 0 || invitacionesVinculadas.Count > 0)
            {
                await _contexto.SaveChangesAsync();
            }

            // 5. Eventos raíz
            var eventos = await _contexto.EventosGallera.IgnoreQueryFilters()
                .Where(x => x.EmpresaId == empresaId && eventoIds.Contains(x.Id)).ToListAsync();
            if (eventos.Count > 0)
            {
                _contexto.EventosGallera.RemoveRange(eventos);
                await _contexto.SaveChangesAsync();
            }

            return impacto;
        }

        private async Task<bool> UsuarioTieneReferenciasOperativasAsync(int usuarioId)
        {
            return await _contexto.AperturasCajaTesoreria.IgnoreQueryFilters().AnyAsync(x => x.UsuarioResponsableId == usuarioId)
                || await _contexto.MovimientosTesoreria.IgnoreQueryFilters().AnyAsync(x => x.UsuarioResponsableId == usuarioId)
                || await _contexto.CortesCajaTesoreria.IgnoreQueryFilters().AnyAsync(x => x.UsuarioResponsableId == usuarioId)
                || await _contexto.BitacoraTesoreria.IgnoreQueryFilters().AnyAsync(x => x.UsuarioResponsableId == usuarioId)
                || await _contexto.DictamenesPelea.IgnoreQueryFilters().AnyAsync(x => x.JuezUsuarioId == usuarioId)
                || await _contexto.PagosInscripcion.IgnoreQueryFilters().AnyAsync(x => x.UsuarioCobradorId == usuarioId)
                || await _contexto.RegistrosAuditoria.IgnoreQueryFilters().AnyAsync(x => x.UsuarioSistemaId == usuarioId)
                || await _contexto.InvitacionesPersonal.IgnoreQueryFilters().AnyAsync(x => x.EnviadoPorUsuarioId == usuarioId && x.UsuarioSistemaId != usuarioId);
        }

        private async Task EliminarUsuarioSinReferenciasContablesAsync(UsuarioSistema usuario)
        {
            var accesos = await _contexto.AccesosRapidosDispositivo
                .Where(a => a.UsuarioSistemaId == usuario.Id)
                .ToListAsync();
            if (accesos.Count > 0) _contexto.AccesosRapidosDispositivo.RemoveRange(accesos);

            var invitaciones = await _contexto.InvitacionesPersonal.IgnoreQueryFilters()
                .Where(i => i.UsuarioSistemaId == usuario.Id)
                .ToListAsync();
            if (invitaciones.Count > 0) _contexto.InvitacionesPersonal.RemoveRange(invitaciones);

            var personal = await _contexto.PersonalEvento.IgnoreQueryFilters()
                .Where(p => p.UsuarioSistemaId == usuario.Id)
                .ToListAsync();
            if (personal.Count > 0) _contexto.PersonalEvento.RemoveRange(personal);

            var duenios = await _contexto.DueniosEmpresa.IgnoreQueryFilters()
                .Where(d => d.UsuarioSistemaId == usuario.Id)
                .ToListAsync();
            if (duenios.Count > 0) _contexto.DueniosEmpresa.RemoveRange(duenios);

            var bitacoras = await _contexto.BitacoraPlataforma
                .Where(b => b.UsuarioAfectadoId == usuario.Id)
                .ToListAsync();
            foreach (var bit in bitacoras)
            {
                bit.UsuarioAfectadoId = null;
            }

            // Desvincular posibles referencias opcionales SetNull
            var ventas = await _contexto.VentasTaquilla.IgnoreQueryFilters()
                .Where(v => v.UsuarioTaquilleroId == usuario.Id).ToListAsync();
            foreach (var v in ventas) v.UsuarioTaquilleroId = null;

            var reingresos = await _contexto.ReingresosGallo.IgnoreQueryFilters()
                .Where(r => r.UsuarioAutorizadorId == usuario.Id).ToListAsync();
            foreach (var r in reingresos) r.UsuarioAutorizadorId = null;

            await _contexto.SaveChangesAsync();

            _contexto.UsuariosSistema.Remove(usuario);
            await _contexto.SaveChangesAsync();
        }

        private void InvalidarCacheUsuario(UsuarioSistema u)
        {
            var version = u.VersionSesion > 0 ? u.VersionSesion : 1;
            if (_autenticacionServicio is not null)
            {
                _autenticacionServicio.InvalidarCacheSesionUsuario(
                    u.EmpresaId,
                    u.Id,
                    u.NombreUsuario,
                    version);
                return;
            }

            _memoria.Remove(AutenticacionServicio.ObtenerClaveCacheUsuario(
                u.EmpresaId,
                u.Id,
                u.NombreUsuario,
                version));
        }

        private async Task<Dictionary<string, bool?>> VerificarExistenciaUsuariosClerkAsync(List<string> clerkIds)
        {
            var resultado = new Dictionary<string, bool?>(StringComparer.Ordinal);
            if (clerkIds.Count == 0)
            {
                return resultado;
            }

            var claveSecreta = (_configuracion["Clerk:ClaveSecreta"] ?? _configuracion["CLERK_SECRET_KEY"])?.Trim();
            if (string.IsNullOrWhiteSpace(claveSecreta))
            {
                return resultado;
            }

            var semaforo = new SemaphoreSlim(5);
            var cliente = _httpClientFactory.CreateClient();
            cliente.Timeout = TimeSpan.FromSeconds(4);

            var tareas = clerkIds.Select(async clerkId =>
            {
                var claveCache = $"clerk-existe:{clerkId}";
                if (_memoria.TryGetValue(claveCache, out bool existeCacheado))
                {
                    return (clerkId, (bool?)existeCacheado);
                }

                await semaforo.WaitAsync();
                try
                {
                    using var solicitud = new HttpRequestMessage(
                        HttpMethod.Get,
                        $"https://api.clerk.com/v1/users/{Uri.EscapeDataString(clerkId)}");
                    solicitud.Headers.Authorization = new AuthenticationHeaderValue("Bearer", claveSecreta);

                    using var respuesta = await cliente.SendAsync(solicitud);
                    if (respuesta.StatusCode == HttpStatusCode.OK)
                    {
                        _memoria.Set(claveCache, true, TimeSpan.FromMinutes(5));
                        return (clerkId, (bool?)true);
                    }
                    if (respuesta.StatusCode == HttpStatusCode.NotFound)
                    {
                        _memoria.Set(claveCache, false, TimeSpan.FromMinutes(5));
                        return (clerkId, (bool?)false);
                    }

                    return (clerkId, (bool?)null);
                }
                catch
                {
                    return (clerkId, (bool?)null);
                }
                finally
                {
                    semaforo.Release();
                }
            });

            var pares = await Task.WhenAll(tareas);
            foreach (var par in pares)
            {
                resultado[par.clerkId] = par.Item2;
            }

            return resultado;
        }

        private static int CalcularDiasSinActividad(DateTime? ultimoAcceso, DateTime fechaCreacion, DateTime ahoraUtc)
        {
            var referencia = ultimoAcceso ?? fechaCreacion;
            return Math.Max(0, (int)Math.Floor((ahoraUtc - referencia).TotalDays));
        }

        private static void SumarDesglose(DesgloseTablasDepuracionDto destino, DesgloseTablasDepuracionDto origen)
        {
            destino.Eventos += origen.Eventos;
            destino.Galpones += origen.Galpones;
            destino.Gallos += origen.Gallos;
            destino.Peleas += origen.Peleas;
            destino.Dictamenes += origen.Dictamenes;
            destino.Reingresos += origen.Reingresos;
            destino.VentasTaquilla += origen.VentasTaquilla;
            destino.VentanasApuesta += origen.VentanasApuesta;
            destino.PactosApuesta += origen.PactosApuesta;
            destino.PagosInscripcion += origen.PagosInscripcion;
            destino.AportesApuesta += origen.AportesApuesta;
            destino.EmparejamientosApuesta += origen.EmparejamientosApuesta;
            destino.AperturasCaja += origen.AperturasCaja;
            destino.MovimientosTesoreria += origen.MovimientosTesoreria;
            destino.CortesCaja += origen.CortesCaja;
            destino.BitacoraTesoreria += origen.BitacoraTesoreria;
            destino.RegistrosAuditoria += origen.RegistrosAuditoria;
            destino.Usuarios += origen.Usuarios;
            destino.Empresas += origen.Empresas;
        }

        private static int SumarRegistrosDesglose(DesgloseTablasDepuracionDto d)
        {
            return d.Eventos
                + d.Galpones
                + d.Gallos
                + d.Peleas
                + d.Dictamenes
                + d.Reingresos
                + d.VentasTaquilla
                + d.VentanasApuesta
                + d.PactosApuesta
                + d.PagosInscripcion
                + d.AportesApuesta
                + d.EmparejamientosApuesta
                + d.AperturasCaja
                + d.MovimientosTesoreria
                + d.CortesCaja
                + d.BitacoraTesoreria
                + d.RegistrosAuditoria
                + d.Usuarios
                + d.Empresas;
        }

        private static ActaDepuracionDatos CrearEntidadActa(
            string ambito,
            string tipoOperacion,
            int? empresaId,
            string nombreEmpresa,
            string codigoColiseo,
            string? rucEmpresa,
            int ejecutorId,
            string ejecutorUsuario,
            string ejecutorNombre,
            string ejecutorRol,
            string motivo,
            int totalEventosAntes,
            int totalEventosEliminados,
            int totalEventosConservados,
            int totalUsuariosEliminados,
            int totalEmpresasEliminadas,
            decimal taquillaSoles,
            decimal comisionesSoles,
            decimal netoSoles,
            DetalleActaDepuracionDto detalle)
        {
            var ahoraUtc = DateTimeOffset.UtcNow;
            var sufijo = Convert.ToHexString(RandomNumberGenerator.GetBytes(2));
            var horaLima = TimeZoneInfo.ConvertTimeBySystemTimeZoneId(
                ahoraUtc,
                OperatingSystem.IsWindows() ? "SA Pacific Standard Time" : "America/Lima");
            var codigoActa = $"BLQ-{horaLima:yyyyMMdd-HHmmss}-{sufijo}";
            var totalRegistros = SumarRegistrosDesglose(detalle.Desglose);
            var detalleJson = JsonSerializer.Serialize(detalle, OpcionesJson);

            var baseHash = $"{codigoActa}|{ahoraUtc:O}|{ejecutorUsuario}|{totalEventosEliminados}|{totalRegistros}|{detalleJson}";
            var huella = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(baseHash))).ToLowerInvariant();

            return new ActaDepuracionDatos
            {
                CodigoActa = codigoActa,
                Ambito = ambito,
                TipoOperacion = tipoOperacion,
                EmpresaId = empresaId,
                NombreEmpresa = nombreEmpresa.Length > 160 ? nombreEmpresa[..160] : nombreEmpresa,
                CodigoColiseo = codigoColiseo.Length > 30 ? codigoColiseo[..30] : codigoColiseo,
                RucEmpresa = rucEmpresa,
                EjecutadoPorId = ejecutorId,
                EjecutadoPorUsuario = ejecutorUsuario.Length > 80 ? ejecutorUsuario[..80] : ejecutorUsuario,
                EjecutadoPorNombre = ejecutorNombre.Length > 140 ? ejecutorNombre[..140] : ejecutorNombre,
                EjecutadoPorRol = ejecutorRol.Length > 50 ? ejecutorRol[..50] : ejecutorRol,
                Motivo = motivo.Length > 300 ? motivo[..300] : motivo,
                FechaEjecucionUtc = ahoraUtc,
                TotalEventosAntes = totalEventosAntes,
                TotalEventosEliminados = totalEventosEliminados,
                TotalEventosConservados = totalEventosConservados,
                TotalUsuariosEliminados = totalUsuariosEliminados,
                TotalEmpresasEliminadas = totalEmpresasEliminadas,
                TotalRegistrosEliminados = totalRegistros,
                TotalTaquillaEliminadaSoles = taquillaSoles,
                TotalComisionesEliminadasSoles = comisionesSoles,
                TotalMovimientosNetoSoles = netoSoles,
                DetalleJson = detalleJson,
                HuellaSha256 = huella
            };
        }

        private static ActaDepuracionDatosDto MapearActaDto(ActaDepuracionDatos a)
        {
            DetalleActaDepuracionDto detalle;
            try
            {
                detalle = JsonSerializer.Deserialize<DetalleActaDepuracionDto>(a.DetalleJson, OpcionesJson)
                    ?? new DetalleActaDepuracionDto();
            }
            catch
            {
                detalle = new DetalleActaDepuracionDto();
            }

            return new ActaDepuracionDatosDto
            {
                Id = a.Id,
                CodigoActa = a.CodigoActa,
                Ambito = a.Ambito,
                TipoOperacion = a.TipoOperacion,
                TipoOperacionEtiqueta = ObtenerEtiquetaTipoOperacion(a.TipoOperacion),
                EmpresaId = a.EmpresaId,
                NombreEmpresa = a.NombreEmpresa,
                CodigoColiseo = a.CodigoColiseo,
                RucEmpresa = a.RucEmpresa,
                EjecutadoPorUsuario = a.EjecutadoPorUsuario,
                EjecutadoPorNombre = a.EjecutadoPorNombre,
                EjecutadoPorRol = a.EjecutadoPorRol,
                Motivo = a.Motivo,
                FechaEjecucionUtc = a.FechaEjecucionUtc,
                TotalEventosAntes = a.TotalEventosAntes,
                TotalEventosEliminados = a.TotalEventosEliminados,
                TotalEventosConservados = a.TotalEventosConservados,
                TotalUsuariosEliminados = a.TotalUsuariosEliminados,
                TotalEmpresasEliminadas = a.TotalEmpresasEliminadas,
                TotalRegistrosEliminados = a.TotalRegistrosEliminados,
                TotalTaquillaEliminadaSoles = a.TotalTaquillaEliminadaSoles,
                TotalComisionesEliminadasSoles = a.TotalComisionesEliminadasSoles,
                TotalMovimientosNetoSoles = a.TotalMovimientosNetoSoles,
                HuellaSha256 = a.HuellaSha256,
                Detalle = detalle
            };
        }

        private static string ObtenerEtiquetaTipoOperacion(string tipo) => tipo switch
        {
            TiposOperacionDepuracion.RetencionAutomaticaDosEventos => "Retención automática (máximo 2 eventos)",
            TiposOperacionDepuracion.RetencionManualDosEventos => "Depuración manual a 2 eventos",
            TiposOperacionDepuracion.BlanqueoEventosCerrados => "Blanqueo completo de eventos finalizados",
            TiposOperacionDepuracion.DepuracionSugerenciasPlataforma => "Depuración global desde Plataforma",
            _ => tipo
        };
    }
}
