using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using SilogisApi.Data;
using SilogisApi.Models;

namespace SilogisApi.Services
{
    public interface IAdministracionPlataformaServicio
    {
        Task<ResumenPersonasPlataformaDto> ObtenerResumenPersonasAsync();
        Task<ListadoDueniosPlataformaDto> ObtenerDueniosConConteoAsync(
            string? busqueda,
            string? estado);
        Task<ListadoPersonasPlataformaPaginadoDto> ObtenerPersonasPaginadasAsync(
            string? busqueda,
            string? categoria,
            string? estado,
            string? proveedor,
            int pagina,
            int tamanoPagina);
        Task<PersonaRegistradaPlataformaDto?> ObtenerPersonaPorIdAsync(int usuarioId);
        Task<PersonaRegistradaPlataformaDto?> ActualizarDatosPersonaAsync(
            int propietarioId,
            string nombreUsuarioPropietario,
            string nombreCompletoPropietario,
            int usuarioId,
            PeticionActualizarPersonaPlataformaDto peticion);
        Task<PersonaRegistradaPlataformaDto?> SuspenderPersonaAsync(
            int propietarioId,
            string nombreUsuarioPropietario,
            string nombreCompletoPropietario,
            int usuarioId,
            PeticionSuspenderPersonaPlataformaDto peticion);
        Task<PersonaRegistradaPlataformaDto?> CambiarEstadoActivoPersonaAsync(
            int propietarioId,
            string nombreUsuarioPropietario,
            string nombreCompletoPropietario,
            int usuarioId,
            PeticionCambiarEstadoActivoPersonaDto peticion);
        Task<bool> RestablecerClavePersonaAsync(
            int propietarioId,
            string nombreUsuarioPropietario,
            string nombreCompletoPropietario,
            int usuarioId,
            PeticionRestablecerClavePersonaPlataformaDto peticion);
        Task<RespuestaCodigoRecuperacionDto> GenerarCodigoRecuperacionPersonaAsync(
            int propietarioId,
            string nombreUsuarioPropietario,
            string nombreCompletoPropietario,
            int usuarioId);
        Task<PersonaRegistradaPlataformaDto?> RevocarSesionesPersonaAsync(
            int propietarioId,
            string nombreUsuarioPropietario,
            string nombreCompletoPropietario,
            int usuarioId,
            string? motivo);
        Task<HistorialBitacoraPlataformaPaginadoDto> ObtenerBitacoraPaginadaAsync(
            int? usuarioAfectadoId,
            string? busqueda,
            int pagina,
            int tamanoPagina);
    }

    public sealed class AdministracionPlataformaServicio : IAdministracionPlataformaServicio
    {
        private const string AlfabetoCodigoRecuperacion = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        private static readonly Regex RegexDniPeruano = new("^\\d{8}$", RegexOptions.Compiled);
        private static readonly Regex RegexRucPeruano = new("^\\d{11}$", RegexOptions.Compiled);
        private static readonly Regex RegexCelularPeruano = new("^9\\d{8}$", RegexOptions.Compiled);

        private readonly ApplicationDbContext _contexto;
        private readonly IMemoryCache _memoria;
        private readonly IAutenticacionServicio? _autenticacionServicio;
        private readonly string _whatsappSoporte;

        public AdministracionPlataformaServicio(
            ApplicationDbContext contexto,
            IMemoryCache memoria,
            IConfiguration configuracion,
            IAutenticacionServicio? autenticacionServicio = null)
        {
            _contexto = contexto;
            _memoria = memoria;
            _autenticacionServicio = autenticacionServicio;
            _whatsappSoporte = configuracion["Seguridad:WhatsappSoportePlataforma"]?.Trim()
                is { Length: > 0 } numero
                ? numero
                : "+51 999 000 000";
        }

        public async Task<ResumenPersonasPlataformaDto> ObtenerResumenPersonasAsync()
        {
            var ahoraUtc = DateTime.UtcNow;
            var hace24HorasUtc = ahoraUtc.AddHours(-24);
            var hace30DiasUtc = ahoraUtc.AddDays(-30);
            var ahoraOffset = DateTimeOffset.UtcNow;

            var consultaBase = _contexto.UsuariosSistema
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(u => u.Rol != RolUsuario.SecretarioActa && u.Rol != RolUsuario.PropietarioPlataforma);

            var usuarios = await consultaBase
                .Select(u => new
                {
                    u.Id,
                    u.Rol,
                    u.Activo,
                    u.SuspendidoPorPlataforma,
                    u.ProveedorAutenticacion,
                    u.ClerkUsuarioId,
                    u.FechaCreacion,
                    u.UltimoAcceso
                })
                .ToListAsync();

            var usuariosConInvitacionPendiente = await _contexto.InvitacionesPersonal
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(i =>
                    (i.Estado == EstadoInvitacion.Pendiente.ToString() || i.Estado == EstadoInvitacion.Enviada.ToString())
                    && i.FechaExpiracion > ahoraOffset)
                .Select(i => i.UsuarioSistemaId)
                .Distinct()
                .CountAsync();

            var totalPersonas = usuarios.Count;
            var totalTitulares = usuarios.Count(u => u.Rol == RolUsuario.Duenio);
            var totalOperadores = totalPersonas - totalTitulares;
            var totalSuspendidas = usuarios.Count(u => u.SuspendidoPorPlataforma);
            var totalActivas = usuarios.Count(u => u.Activo && !u.SuspendidoPorPlataforma);
            var totalInactivas = usuarios.Count(u => !u.Activo && !u.SuspendidoPorPlataforma);
            var totalClerk = usuarios.Count(u =>
                string.Equals(u.ProveedorAutenticacion, "Clerk", StringComparison.OrdinalIgnoreCase)
                || !string.IsNullOrWhiteSpace(u.ClerkUsuarioId));
            var totalLocal = totalPersonas - totalClerk;
            var totalActivas24h = usuarios.Count(u => u.UltimoAcceso.HasValue && u.UltimoAcceso.Value >= hace24HorasUtc);
            var totalNuevas30d = usuarios.Count(u => u.FechaCreacion >= hace30DiasUtc);

            return new ResumenPersonasPlataformaDto
            {
                TotalPersonasRegistradas = totalPersonas,
                TotalTitularesRegistrados = totalTitulares,
                TotalPersonalOperativo = totalOperadores,
                TotalPersonasActivas = totalActivas,
                TotalSuspendidasPorPlataforma = totalSuspendidas,
                TotalInactivas = totalInactivas,
                TotalAutenticacionClerk = totalClerk,
                TotalAutenticacionLocal = totalLocal,
                TotalInvitacionesPendientes = usuariosConInvitacionPendiente,
                TotalActivasUltimas24Horas = totalActivas24h,
                TotalNuevasUltimos30Dias = totalNuevas30d,
                WhatsappSoporte = _whatsappSoporte,
                FechaConsulta = ahoraOffset
            };
        }

        public async Task<ListadoDueniosPlataformaDto> ObtenerDueniosConConteoAsync(
            string? busqueda,
            string? estado)
        {
            var usuariosValidos = await _contexto.UsuariosSistema
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(u => u.Rol != RolUsuario.SecretarioActa && u.Rol != RolUsuario.PropietarioPlataforma)
                .Select(u => new
                {
                    u.Id,
                    u.EmpresaId,
                    u.Rol,
                    u.NombreCompleto,
                    u.NombreUsuario,
                    u.CorreoElectronico,
                    u.Telefono,
                    u.Activo,
                    u.SuspendidoPorPlataforma,
                    u.MotivoSuspensionPlataforma,
                    u.FechaSuspensionPlataforma,
                    u.FechaCreacion,
                    u.UltimoAcceso
                })
                .ToListAsync();

            var empresas = await _contexto.EmpresasColiseo
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Select(e => new { e.Id, e.NombreComercial, e.Ciudad })
                .ToDictionaryAsync(e => e.Id);

            var conteoPorEmpresa = usuariosValidos
                .GroupBy(u => u.EmpresaId)
                .ToDictionary(
                    g => g.Key,
                    g => new
                    {
                        Total = g.Count(),
                        Operadores = g.Count(u => u.Rol != RolUsuario.Duenio)
                    });

            var todosDuenios = usuariosValidos
                .Where(u => u.Rol == RolUsuario.Duenio)
                .Select(u =>
                {
                    empresas.TryGetValue(u.EmpresaId, out var emp);
                    conteoPorEmpresa.TryGetValue(u.EmpresaId, out var conteo);
                    return new DuenioResumenPlataformaDto
                    {
                        UsuarioId = u.Id,
                        EmpresaId = u.EmpresaId,
                        NombreCompleto = u.NombreCompleto,
                        NombreUsuario = u.NombreUsuario,
                        CorreoElectronico = u.CorreoElectronico,
                        Telefono = u.Telefono,
                        NombreColiseo = emp?.NombreComercial ?? "Coliseo registrado",
                        Ciudad = emp?.Ciudad ?? "Lima",
                        CantidadPersonasEmpresa = conteo?.Total ?? 1,
                        CantidadOperadoresEmpresa = conteo?.Operadores ?? 0,
                        Activo = u.Activo,
                        SuspendidoPorPlataforma = u.SuspendidoPorPlataforma,
                        MotivoSuspensionPlataforma = u.MotivoSuspensionPlataforma,
                        FechaSuspensionPlataforma = u.FechaSuspensionPlataforma,
                        FechaRegistro = new DateTimeOffset(DateTime.SpecifyKind(u.FechaCreacion, DateTimeKind.Utc)),
                        UltimoAcceso = u.UltimoAcceso.HasValue
                            ? new DateTimeOffset(DateTime.SpecifyKind(u.UltimoAcceso.Value, DateTimeKind.Utc))
                            : null
                    };
                })
                .OrderByDescending(d => d.SuspendidoPorPlataforma)
                .ThenByDescending(d => d.FechaRegistro)
                .ToList();

            var totalDuenios = todosDuenios.Count;
            var totalPersonasEnEmpresas = usuariosValidos.Count;
            var totalSuspendidos = todosDuenios.Count(d => d.SuspendidoPorPlataforma);

            IEnumerable<DuenioResumenPlataformaDto> filtrados = todosDuenios;

            if (string.Equals(estado, "Activos", StringComparison.OrdinalIgnoreCase))
            {
                filtrados = filtrados.Where(d => d.Activo && !d.SuspendidoPorPlataforma);
            }
            else if (string.Equals(estado, "Suspendidos", StringComparison.OrdinalIgnoreCase))
            {
                filtrados = filtrados.Where(d => d.SuspendidoPorPlataforma);
            }

            if (!string.IsNullOrWhiteSpace(busqueda))
            {
                var termino = busqueda.Trim().ToLowerInvariant().TrimStart('@');
                filtrados = filtrados.Where(d =>
                    d.NombreCompleto.ToLowerInvariant().Contains(termino)
                    || d.NombreUsuario.ToLowerInvariant().Contains(termino)
                    || d.NombreColiseo.ToLowerInvariant().Contains(termino)
                    || d.Ciudad.ToLowerInvariant().Contains(termino)
                    || (d.CorreoElectronico != null && d.CorreoElectronico.ToLowerInvariant().Contains(termino))
                    || (d.Telefono != null && d.Telefono.ToLowerInvariant().Contains(termino)));
            }

            return new ListadoDueniosPlataformaDto
            {
                TotalDuenios = totalDuenios,
                TotalPersonasEnEmpresas = totalPersonasEnEmpresas,
                TotalDueniosSuspendidos = totalSuspendidos,
                WhatsappSoporte = _whatsappSoporte,
                Duenios = filtrados.ToList()
            };
        }

        public async Task<ListadoPersonasPlataformaPaginadoDto> ObtenerPersonasPaginadasAsync(
            string? busqueda,
            string? categoria,
            string? estado,
            string? proveedor,
            int pagina,
            int tamanoPagina)
        {
            var paginaSegura = Math.Max(1, pagina);
            var tamanoSeguro = Math.Clamp(tamanoPagina, 5, 100);

            var consulta = _contexto.UsuariosSistema
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(u => u.Rol != RolUsuario.SecretarioActa && u.Rol != RolUsuario.PropietarioPlataforma);

            if (!string.IsNullOrWhiteSpace(categoria))
            {
                if (string.Equals(categoria, "Titular", StringComparison.OrdinalIgnoreCase))
                {
                    consulta = consulta.Where(u => u.Rol == RolUsuario.Duenio);
                }
                else if (string.Equals(categoria, "Operador", StringComparison.OrdinalIgnoreCase))
                {
                    consulta = consulta.Where(u => u.Rol != RolUsuario.Duenio);
                }
            }

            if (!string.IsNullOrWhiteSpace(estado))
            {
                if (string.Equals(estado, "Activos", StringComparison.OrdinalIgnoreCase))
                {
                    consulta = consulta.Where(u => u.Activo && !u.SuspendidoPorPlataforma);
                }
                else if (string.Equals(estado, "Suspendidos", StringComparison.OrdinalIgnoreCase))
                {
                    consulta = consulta.Where(u => u.SuspendidoPorPlataforma);
                }
                else if (string.Equals(estado, "Inactivos", StringComparison.OrdinalIgnoreCase))
                {
                    consulta = consulta.Where(u => !u.Activo && !u.SuspendidoPorPlataforma);
                }
            }

            if (!string.IsNullOrWhiteSpace(proveedor))
            {
                if (string.Equals(proveedor, "Clerk", StringComparison.OrdinalIgnoreCase))
                {
                    consulta = consulta.Where(u =>
                        u.ProveedorAutenticacion.ToLower() == "clerk" || u.ClerkUsuarioId != null);
                }
                else if (string.Equals(proveedor, "Local", StringComparison.OrdinalIgnoreCase))
                {
                    consulta = consulta.Where(u =>
                        u.ProveedorAutenticacion.ToLower() != "clerk" && u.ClerkUsuarioId == null);
                }
            }

            if (!string.IsNullOrWhiteSpace(busqueda))
            {
                var termino = busqueda.Trim().ToLowerInvariant().TrimStart('@');
                consulta = consulta.Where(u =>
                    u.NombreCompleto.ToLower().Contains(termino)
                    || u.NombreUsuario.ToLower().Contains(termino)
                    || (u.DocumentoIdentidad != null && u.DocumentoIdentidad.ToLower().Contains(termino))
                    || (u.Telefono != null && u.Telefono.ToLower().Contains(termino))
                    || (u.CorreoElectronico != null && u.CorreoElectronico.ToLower().Contains(termino)));
            }

            var totalRegistros = await consulta.CountAsync();
            var totalPaginas = Math.Max(1, (int)Math.Ceiling(totalRegistros / (double)tamanoSeguro));
            if (paginaSegura > totalPaginas)
            {
                paginaSegura = totalPaginas;
            }

            var usuariosPagina = await consulta
                .OrderByDescending(u => u.SuspendidoPorPlataforma)
                .ThenByDescending(u => u.FechaCreacion)
                .ThenByDescending(u => u.Id)
                .Skip((paginaSegura - 1) * tamanoSeguro)
                .Take(tamanoSeguro)
                .ToListAsync();

            var personasMapeadas = await MapearListaPersonasAsync(usuariosPagina);

            return new ListadoPersonasPlataformaPaginadoDto
            {
                Pagina = paginaSegura,
                TamanoPagina = tamanoSeguro,
                TotalRegistros = totalRegistros,
                TotalPaginas = totalPaginas,
                Personas = personasMapeadas
            };
        }

        public async Task<PersonaRegistradaPlataformaDto?> ObtenerPersonaPorIdAsync(int usuarioId)
        {
            var usuario = await _contexto.UsuariosSistema
                .IgnoreQueryFilters()
                .AsNoTracking()
                .FirstOrDefaultAsync(u =>
                    u.Id == usuarioId
                    && u.Rol != RolUsuario.SecretarioActa
                    && u.Rol != RolUsuario.PropietarioPlataforma);

            if (usuario is null)
            {
                return null;
            }

            var lista = await MapearListaPersonasAsync(new List<UsuarioSistema> { usuario });
            return lista.FirstOrDefault();
        }

        public async Task<PersonaRegistradaPlataformaDto?> ActualizarDatosPersonaAsync(
            int propietarioId,
            string nombreUsuarioPropietario,
            string nombreCompletoPropietario,
            int usuarioId,
            PeticionActualizarPersonaPlataformaDto peticion)
        {
            var usuario = await _contexto.UsuariosSistema
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(u =>
                    u.Id == usuarioId
                    && u.Rol != RolUsuario.SecretarioActa
                    && u.Rol != RolUsuario.PropietarioPlataforma);

            if (usuario is null)
            {
                return null;
            }

            var nombreCompleto = peticion.NombreCompleto?.Trim() ?? string.Empty;
            if (nombreCompleto.Length < 2 || nombreCompleto.Length > 120)
            {
                throw new InvalidOperationException("El nombre completo debe tener entre 2 y 120 caracteres.");
            }

            ValidarContactoPeruano(peticion.DocumentoIdentidad, peticion.Telefono, out var docLimpio, out var telLimpio);

            var correoLimpio = string.IsNullOrWhiteSpace(peticion.CorreoElectronico)
                ? null
                : peticion.CorreoElectronico.Trim().ToLowerInvariant();

            if (correoLimpio is not null && (correoLimpio.Length > 150 || !correoLimpio.Contains('@') || !correoLimpio.Contains('.')))
            {
                throw new InvalidOperationException("Ingrese un correo electrónico válido.");
            }

            var versionAnterior = usuario.VersionSesion;
            usuario.NombreCompleto = nombreCompleto;
            usuario.DocumentoIdentidad = docLimpio;
            usuario.Telefono = telLimpio;
            usuario.CorreoElectronico = correoLimpio;

            await SincronizarTablasDedicadasPersonaAsync(usuario);

            var motivoBitacora = string.IsNullOrWhiteSpace(peticion.Motivo)
                ? "Actualización de datos de identidad y contacto en el padrón de personas."
                : peticion.Motivo.Trim();

            _contexto.BitacoraPlataforma.Add(new BitacoraPlataforma
            {
                PropietarioId = propietarioId,
                NombreUsuarioPropietario = nombreUsuarioPropietario,
                NombreCompletoPropietario = nombreCompletoPropietario,
                UsuarioAfectadoId = usuario.Id,
                NombreUsuarioAfectado = usuario.NombreUsuario,
                NombrePersonaAfectada = usuario.NombreCompleto,
                TipoAccion = "ActualizarDatosPersona",
                Motivo = motivoBitacora,
                Detalle = $"DNI/Doc: {docLimpio ?? "—"} · Cel: {telLimpio ?? "—"} · Correo: {correoLimpio ?? "—"}",
                FechaRegistro = DateTimeOffset.UtcNow
            });

            await _contexto.SaveChangesAsync();
            InvalidarCacheUsuario(usuario, versionAnterior);

            return await ObtenerPersonaPorIdAsync(usuario.Id);
        }

        public async Task<PersonaRegistradaPlataformaDto?> SuspenderPersonaAsync(
            int propietarioId,
            string nombreUsuarioPropietario,
            string nombreCompletoPropietario,
            int usuarioId,
            PeticionSuspenderPersonaPlataformaDto peticion)
        {
            var motivo = peticion.Motivo?.Trim() ?? string.Empty;
            if (motivo.Length < 5 || motivo.Length > 300)
            {
                throw new InvalidOperationException("Debe indicar un motivo de entre 5 y 300 caracteres.");
            }

            var usuario = await _contexto.UsuariosSistema
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(u =>
                    u.Id == usuarioId
                    && u.Rol != RolUsuario.SecretarioActa
                    && u.Rol != RolUsuario.PropietarioPlataforma);

            if (usuario is null)
            {
                return null;
            }

            var versionAnterior = usuario.VersionSesion;
            var ahoraOffset = DateTimeOffset.UtcNow;
            usuario.SuspendidoPorPlataforma = peticion.Suspendido;
            usuario.MotivoSuspensionPlataforma = peticion.Suspendido ? motivo : null;
            usuario.FechaSuspensionPlataforma = peticion.Suspendido ? ahoraOffset : null;
            usuario.VersionSesion = Math.Max(1, usuario.VersionSesion) + 1;
            usuario.DispositivoSesionActivaId = null;
            usuario.EtiquetaDispositivoActivo = null;
            usuario.UltimaActividadSesionUtc = null;

            var accesosRapidos = await _contexto.AccesosRapidosDispositivo
                .Where(a => a.UsuarioSistemaId == usuario.Id && !a.Revocado)
                .ToListAsync();
            foreach (var acceso in accesosRapidos)
            {
                acceso.Revocado = true;
            }

            _contexto.BitacoraPlataforma.Add(new BitacoraPlataforma
            {
                PropietarioId = propietarioId,
                NombreUsuarioPropietario = nombreUsuarioPropietario,
                NombreCompletoPropietario = nombreCompletoPropietario,
                UsuarioAfectadoId = usuario.Id,
                NombreUsuarioAfectado = usuario.NombreUsuario,
                NombrePersonaAfectada = usuario.NombreCompleto,
                TipoAccion = peticion.Suspendido ? "SuspenderCuenta" : "LevantarSuspension",
                Motivo = motivo,
                Detalle = peticion.Suspendido
                    ? "Cuenta bloqueada a nivel plataforma y sesiones activas revocadas."
                    : "Suspensión de plataforma levantada.",
                FechaRegistro = ahoraOffset
            });

            await _contexto.SaveChangesAsync();
            InvalidarCacheUsuario(usuario, versionAnterior);

            return await ObtenerPersonaPorIdAsync(usuario.Id);
        }

        public async Task<PersonaRegistradaPlataformaDto?> CambiarEstadoActivoPersonaAsync(
            int propietarioId,
            string nombreUsuarioPropietario,
            string nombreCompletoPropietario,
            int usuarioId,
            PeticionCambiarEstadoActivoPersonaDto peticion)
        {
            var motivo = peticion.Motivo?.Trim() ?? string.Empty;
            if (motivo.Length < 5 || motivo.Length > 300)
            {
                throw new InvalidOperationException("Debe indicar un motivo de entre 5 y 300 caracteres.");
            }

            var usuario = await _contexto.UsuariosSistema
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(u =>
                    u.Id == usuarioId
                    && u.Rol != RolUsuario.SecretarioActa
                    && u.Rol != RolUsuario.PropietarioPlataforma);

            if (usuario is null)
            {
                return null;
            }

            var versionAnterior = usuario.VersionSesion;
            usuario.Activo = peticion.Activo;
            if (!peticion.Activo)
            {
            usuario.VersionSesion = Math.Max(1, usuario.VersionSesion) + 1;
            usuario.DispositivoSesionActivaId = null;
            usuario.EtiquetaDispositivoActivo = null;
            usuario.UltimaActividadSesionUtc = null;

            var accesosRapidos = await _contexto.AccesosRapidosDispositivo
                .Where(a => a.UsuarioSistemaId == usuario.Id && !a.Revocado)
                .ToListAsync();
            foreach (var acceso in accesosRapidos)
            {
                acceso.Revocado = true;
            }
            }

            await SincronizarTablasDedicadasPersonaAsync(usuario);

            _contexto.BitacoraPlataforma.Add(new BitacoraPlataforma
            {
                PropietarioId = propietarioId,
                NombreUsuarioPropietario = nombreUsuarioPropietario,
                NombreCompletoPropietario = nombreCompletoPropietario,
                UsuarioAfectadoId = usuario.Id,
                NombreUsuarioAfectado = usuario.NombreUsuario,
                NombrePersonaAfectada = usuario.NombreCompleto,
                TipoAccion = peticion.Activo ? "ActivarCuenta" : "DesactivarCuenta",
                Motivo = motivo,
                Detalle = peticion.Activo ? "Cuenta habilitada." : "Cuenta deshabilitada y sesiones cerradas.",
                FechaRegistro = DateTimeOffset.UtcNow
            });

            await _contexto.SaveChangesAsync();
            InvalidarCacheUsuario(usuario, versionAnterior);

            return await ObtenerPersonaPorIdAsync(usuario.Id);
        }

        public async Task<bool> RestablecerClavePersonaAsync(
            int propietarioId,
            string nombreUsuarioPropietario,
            string nombreCompletoPropietario,
            int usuarioId,
            PeticionRestablecerClavePersonaPlataformaDto peticion)
        {
            if (string.IsNullOrWhiteSpace(peticion.NuevaClave)
                || peticion.NuevaClave.Length < 6
                || peticion.NuevaClave.Length > 128)
            {
                throw new InvalidOperationException("La nueva contraseña debe tener entre 6 y 128 caracteres.");
            }

            var usuario = await _contexto.UsuariosSistema
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(u =>
                    u.Id == usuarioId
                    && u.Rol != RolUsuario.SecretarioActa
                    && u.Rol != RolUsuario.PropietarioPlataforma);

            if (usuario is null)
            {
                return false;
            }

            var versionAnterior = usuario.VersionSesion;
            CrearHashClave(peticion.NuevaClave, out var hash, out var salt);
            usuario.ClaveHash = hash;
            usuario.ClaveSalt = salt;
            usuario.VersionSesion = Math.Max(1, usuario.VersionSesion) + 1;
            usuario.DispositivoSesionActivaId = null;
            usuario.EtiquetaDispositivoActivo = null;
            usuario.UltimaActividadSesionUtc = null;

            var accesosRapidos = await _contexto.AccesosRapidosDispositivo
                .Where(a => a.UsuarioSistemaId == usuario.Id && !a.Revocado)
                .ToListAsync();
            foreach (var acceso in accesosRapidos)
            {
                acceso.Revocado = true;
            }

            var motivo = string.IsNullOrWhiteSpace(peticion.Motivo)
                ? "Restablecimiento de contraseña desde el panel del propietario de la plataforma."
                : peticion.Motivo.Trim();

            _contexto.BitacoraPlataforma.Add(new BitacoraPlataforma
            {
                PropietarioId = propietarioId,
                NombreUsuarioPropietario = nombreUsuarioPropietario,
                NombreCompletoPropietario = nombreCompletoPropietario,
                UsuarioAfectadoId = usuario.Id,
                NombreUsuarioAfectado = usuario.NombreUsuario,
                NombrePersonaAfectada = usuario.NombreCompleto,
                TipoAccion = "RestablecerClave",
                Motivo = motivo,
                Detalle = "Contraseña local actualizada y sesiones previas revocadas.",
                FechaRegistro = DateTimeOffset.UtcNow
            });

            await _contexto.SaveChangesAsync();
            InvalidarCacheUsuario(usuario, versionAnterior);
            return true;
        }

        public async Task<RespuestaCodigoRecuperacionDto> GenerarCodigoRecuperacionPersonaAsync(
            int propietarioId,
            string nombreUsuarioPropietario,
            string nombreCompletoPropietario,
            int usuarioId)
        {
            var usuario = await _contexto.UsuariosSistema
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(u =>
                    u.Id == usuarioId
                    && u.Rol != RolUsuario.SecretarioActa
                    && u.Rol != RolUsuario.PropietarioPlataforma);

            if (usuario is null)
            {
                throw new InvalidOperationException("No se encontró la persona registrada.");
            }

            var parte1 = GenerarSegmentoSeguro(4);
            var parte2 = GenerarSegmentoSeguro(4);
            var codigoPlano = $"REC-{parte1}-{parte2}";
            var expiraUtc = DateTime.UtcNow.AddDays(30);

            CrearHashClave(codigoPlano, out var hash, out var salt);
            usuario.CodigoRecuperacionHash = hash;
            usuario.CodigoRecuperacionSalt = salt;
            usuario.CodigoRecuperacionExpira = expiraUtc;

            _contexto.BitacoraPlataforma.Add(new BitacoraPlataforma
            {
                PropietarioId = propietarioId,
                NombreUsuarioPropietario = nombreUsuarioPropietario,
                NombreCompletoPropietario = nombreCompletoPropietario,
                UsuarioAfectadoId = usuario.Id,
                NombreUsuarioAfectado = usuario.NombreUsuario,
                NombrePersonaAfectada = usuario.NombreCompleto,
                TipoAccion = "GenerarCodigoRecuperacion",
                Motivo = "Generación de código de recuperación de un solo uso por soporte de plataforma.",
                Detalle = $"Vigente hasta {expiraUtc:dd/MM/yyyy HH:mm} UTC.",
                FechaRegistro = DateTimeOffset.UtcNow
            });

            await _contexto.SaveChangesAsync();
            InvalidarCacheUsuario(usuario, usuario.VersionSesion);

            return new RespuestaCodigoRecuperacionDto
            {
                CodigoRecuperacion = codigoPlano,
                ExpiraUtc = new DateTimeOffset(expiraUtc, TimeSpan.Zero),
                Mensaje = "Código de recuperación generado para la persona seleccionada. Solo se muestra una vez."
            };
        }

        public async Task<PersonaRegistradaPlataformaDto?> RevocarSesionesPersonaAsync(
            int propietarioId,
            string nombreUsuarioPropietario,
            string nombreCompletoPropietario,
            int usuarioId,
            string? motivo)
        {
            var usuario = await _contexto.UsuariosSistema
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(u =>
                    u.Id == usuarioId
                    && u.Rol != RolUsuario.SecretarioActa
                    && u.Rol != RolUsuario.PropietarioPlataforma);

            if (usuario is null)
            {
                return null;
            }

            var versionAnterior = usuario.VersionSesion;
            usuario.VersionSesion = Math.Max(1, usuario.VersionSesion) + 1;
            usuario.DispositivoSesionActivaId = null;
            usuario.EtiquetaDispositivoActivo = null;
            usuario.UltimaActividadSesionUtc = null;

            var accesosRapidos = await _contexto.AccesosRapidosDispositivo
                .Where(a => a.UsuarioSistemaId == usuario.Id && !a.Revocado)
                .ToListAsync();
            foreach (var acceso in accesosRapidos)
            {
                acceso.Revocado = true;
            }

            var motivoLimpio = string.IsNullOrWhiteSpace(motivo)
                ? "Cierre forzado de todas las sesiones activas por seguridad."
                : motivo.Trim();

            _contexto.BitacoraPlataforma.Add(new BitacoraPlataforma
            {
                PropietarioId = propietarioId,
                NombreUsuarioPropietario = nombreUsuarioPropietario,
                NombreCompletoPropietario = nombreCompletoPropietario,
                UsuarioAfectadoId = usuario.Id,
                NombreUsuarioAfectado = usuario.NombreUsuario,
                NombrePersonaAfectada = usuario.NombreCompleto,
                TipoAccion = "RevocarSesiones",
                Motivo = motivoLimpio,
                Detalle = $"Nueva versión de sesión: v{usuario.VersionSesion}",
                FechaRegistro = DateTimeOffset.UtcNow
            });

            await _contexto.SaveChangesAsync();
            InvalidarCacheUsuario(usuario, versionAnterior);

            return await ObtenerPersonaPorIdAsync(usuario.Id);
        }

        public async Task<HistorialBitacoraPlataformaPaginadoDto> ObtenerBitacoraPaginadaAsync(
            int? usuarioAfectadoId,
            string? busqueda,
            int pagina,
            int tamanoPagina)
        {
            var paginaSegura = Math.Max(1, pagina);
            var tamanoSeguro = Math.Clamp(tamanoPagina, 5, 100);

            var consulta = _contexto.BitacoraPlataforma.AsNoTracking();

            if (usuarioAfectadoId.HasValue && usuarioAfectadoId.Value > 0)
            {
                consulta = consulta.Where(b => b.UsuarioAfectadoId == usuarioAfectadoId.Value);
            }

            if (!string.IsNullOrWhiteSpace(busqueda))
            {
                var q = busqueda.Trim().ToLowerInvariant();
                consulta = consulta.Where(b =>
                    b.NombrePersonaAfectada.ToLower().Contains(q)
                    || b.NombreUsuarioAfectado.ToLower().Contains(q)
                    || b.TipoAccion.ToLower().Contains(q)
                    || b.Motivo.ToLower().Contains(q));
            }

            var totalRegistros = await consulta.CountAsync();
            var totalPaginas = Math.Max(1, (int)Math.Ceiling(totalRegistros / (double)tamanoSeguro));
            if (paginaSegura > totalPaginas)
            {
                paginaSegura = totalPaginas;
            }

            var registros = await consulta
                .OrderByDescending(b => b.FechaRegistro)
                .ThenByDescending(b => b.Id)
                .Skip((paginaSegura - 1) * tamanoSeguro)
                .Take(tamanoSeguro)
                .Select(b => new BitacoraPlataformaDto
                {
                    Id = b.Id,
                    PropietarioId = b.PropietarioId,
                    NombreUsuarioPropietario = b.NombreUsuarioPropietario,
                    NombreCompletoPropietario = b.NombreCompletoPropietario,
                    UsuarioAfectadoId = b.UsuarioAfectadoId,
                    NombreUsuarioAfectado = b.NombreUsuarioAfectado,
                    NombrePersonaAfectada = b.NombrePersonaAfectada,
                    TipoAccion = b.TipoAccion,
                    Motivo = b.Motivo,
                    Detalle = b.Detalle,
                    FechaRegistro = b.FechaRegistro
                })
                .ToListAsync();

            return new HistorialBitacoraPlataformaPaginadoDto
            {
                Pagina = paginaSegura,
                TamanoPagina = tamanoSeguro,
                TotalRegistros = totalRegistros,
                TotalPaginas = totalPaginas,
                Registros = registros
            };
        }

        private async Task<List<PersonaRegistradaPlataformaDto>> MapearListaPersonasAsync(List<UsuarioSistema> usuarios)
        {
            if (usuarios.Count == 0)
            {
                return new List<PersonaRegistradaPlataformaDto>();
            }

            var ids = usuarios.Select(u => u.Id).ToList();

            var personales = await _contexto.PersonalEvento
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(p => ids.Contains(p.UsuarioSistemaId))
                .ToListAsync();

            var mapaPersonal = personales
                .GroupBy(p => p.UsuarioSistemaId)
                .ToDictionary(g => g.Key, g => g.First());

            var invitaciones = await _contexto.InvitacionesPersonal
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(i => ids.Contains(i.UsuarioSistemaId))
                .OrderByDescending(i => i.Id)
                .ToListAsync();

            var mapaInvitaciones = invitaciones
                .GroupBy(i => i.UsuarioSistemaId)
                .ToDictionary(g => g.Key, g => g.First());

            var ahoraUtc = DateTime.UtcNow;
            var ahoraOffset = DateTimeOffset.UtcNow;

            return usuarios.Select(u =>
            {
                var esTitular = u.Rol == RolUsuario.Duenio;
                var tieneClerk = string.Equals(u.ProveedorAutenticacion, "Clerk", StringComparison.OrdinalIgnoreCase)
                    || !string.IsNullOrWhiteSpace(u.ClerkUsuarioId);

                mapaPersonal.TryGetValue(u.Id, out var personal);
                mapaInvitaciones.TryGetValue(u.Id, out var inv);

                var origenRegistro = personal?.OrigenRegistro
                    ?? (tieneClerk
                        ? "RegistroGoogleClerk"
                        : (inv is not null ? "InvitacionCorreo" : "RegistroManual"));

                var fechaRegistroOffset = new DateTimeOffset(DateTime.SpecifyKind(u.FechaCreacion, DateTimeKind.Utc));
                var ultimoAccesoOffset = u.UltimoAcceso.HasValue
                    ? new DateTimeOffset(DateTime.SpecifyKind(u.UltimoAcceso.Value, DateTimeKind.Utc))
                    : (DateTimeOffset?)null;

                return new PersonaRegistradaPlataformaDto
                {
                    Id = u.Id,
                    NombreUsuario = u.NombreUsuario,
                    NombreCompleto = u.NombreCompleto,
                    DocumentoIdentidad = u.DocumentoIdentidad,
                    Telefono = u.Telefono,
                    CorreoElectronico = u.CorreoElectronico,
                    FotoPerfilUrl = u.FotoPerfilUrl,
                    ProveedorAutenticacion = tieneClerk ? "Clerk" : "Local",
                    TieneVinculoClerk = tieneClerk,
                    CategoriaPersona = esTitular ? "Titular" : "Operador",
                    Rol = u.Rol,
                    RolEtiqueta = esTitular ? "Titular registrado" : JerarquiaRoles.ObtenerEtiquetaRol(u.Rol),
                    NivelJerarquico = JerarquiaRoles.ObtenerNivelJerarquico(u.Rol),
                    OrigenRegistro = origenRegistro,
                    Activo = u.Activo,
                    SuspendidoPorPlataforma = u.SuspendidoPorPlataforma,
                    MotivoSuspensionPlataforma = u.MotivoSuspensionPlataforma,
                    FechaSuspensionPlataforma = u.FechaSuspensionPlataforma,
                    TieneCodigoRecuperacionVigente = !string.IsNullOrWhiteSpace(u.CodigoRecuperacionHash)
                        && u.CodigoRecuperacionExpira.HasValue
                        && u.CodigoRecuperacionExpira.Value > ahoraUtc,
                    EstadoInvitacion = inv?.Estado,
                    InvitacionPendiente = inv is not null
                        && (inv.Estado == EstadoInvitacion.Pendiente.ToString() || inv.Estado == EstadoInvitacion.Enviada.ToString())
                        && inv.FechaExpiracion > ahoraOffset,
                    FechaUltimoEnvioInvitacion = inv is not null ? (inv.FechaEnvio ?? inv.FechaCreacion) : null,
                    FechaRegistro = fechaRegistroOffset,
                    UltimoAcceso = ultimoAccesoOffset,
                    VersionSesion = Math.Max(1, u.VersionSesion)
                };
            }).ToList();
        }

        private async Task SincronizarTablasDedicadasPersonaAsync(UsuarioSistema usuario)
        {
            if (usuario.Rol == RolUsuario.Duenio)
            {
                var duenio = await _contexto.DueniosEmpresa
                    .IgnoreQueryFilters()
                    .FirstOrDefaultAsync(d => d.UsuarioSistemaId == usuario.Id);

                if (duenio is not null)
                {
                    duenio.NombreCompleto = usuario.NombreCompleto;
                    duenio.DocumentoIdentidad = usuario.DocumentoIdentidad;
                    duenio.Telefono = usuario.Telefono;
                    duenio.CorreoElectronico = usuario.CorreoElectronico;
                    duenio.Activo = usuario.Activo;
                }
            }
            else
            {
                var personal = await _contexto.PersonalEvento
                    .IgnoreQueryFilters()
                    .FirstOrDefaultAsync(p => p.UsuarioSistemaId == usuario.Id);

                if (personal is not null)
                {
                    personal.NombreCompleto = usuario.NombreCompleto;
                    personal.DocumentoIdentidad = usuario.DocumentoIdentidad;
                    personal.Telefono = usuario.Telefono;
                    personal.CorreoElectronico = usuario.CorreoElectronico;
                    personal.Activo = usuario.Activo;
                }
            }
        }

        private void InvalidarCacheUsuario(UsuarioSistema usuario, int versionSesion)
        {
            var versionSegura = versionSesion > 0 ? versionSesion : 1;
            if (_autenticacionServicio is not null)
            {
                _autenticacionServicio.InvalidarCacheSesionUsuario(
                    usuario.EmpresaId,
                    usuario.Id,
                    usuario.NombreUsuario,
                    versionSegura);
                return;
            }

            _memoria.Remove(AutenticacionServicio.ObtenerClaveCacheUsuario(
                usuario.EmpresaId,
                usuario.Id,
                usuario.NombreUsuario,
                versionSegura));
        }

        private static void ValidarContactoPeruano(
            string? documentoIdentidad,
            string? telefono,
            out string? docLimpio,
            out string? telLimpio)
        {
            docLimpio = string.IsNullOrWhiteSpace(documentoIdentidad) ? null : documentoIdentidad.Trim();
            if (docLimpio is not null && !RegexDniPeruano.IsMatch(docLimpio) && !RegexRucPeruano.IsMatch(docLimpio))
            {
                throw new InvalidOperationException("El documento debe ser un DNI de 8 dígitos o RUC de 11 dígitos.");
            }

            telLimpio = string.IsNullOrWhiteSpace(telefono) ? null : telefono.Trim();
            if (telLimpio is not null && !RegexCelularPeruano.IsMatch(telLimpio))
            {
                throw new InvalidOperationException("El celular debe tener 9 dígitos e iniciar con 9.");
            }
        }

        private static string GenerarSegmentoSeguro(int longitud)
        {
            var buffer = new char[longitud];
            for (var i = 0; i < longitud; i++)
            {
                buffer[i] = AlfabetoCodigoRecuperacion[RandomNumberGenerator.GetInt32(AlfabetoCodigoRecuperacion.Length)];
            }
            return new string(buffer);
        }

        private static void CrearHashClave(string clave, out string claveHash, out string claveSalt)
        {
            AutenticacionServicio.CrearHashClaveSeguro(clave, out claveHash, out claveSalt);
        }
    }
}
