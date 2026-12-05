using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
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

        Task<ListadoUsuariosComunesDto> ObtenerUsuariosComunesPaginadosAsync(
            string? busqueda,
            string? estado,
            int pagina,
            int tamanoPagina);
        Task<ConfiguracionContactoPlataformaDto> ObtenerContactoSoporteAsync();
        Task<ConfiguracionContactoPlataformaDto> ActualizarContactoSoporteAsync(
            int propietarioId,
            string nombreUsuarioPropietario,
            string nombreCompletoPropietario,
            PeticionActualizarContactoPlataformaDto peticion);
        Task RechazarSolicitudDuenioAsync(
            int propietarioId,
            string nombreUsuarioPropietario,
            string nombreCompletoPropietario,
            int usuarioId,
            PeticionRechazarSolicitudDuenioDto peticion);

        Task<DuenioResumenPlataformaDto> AsignarDuenioDesdeUsuarioComunAsync(
            int propietarioId,
            string nombreUsuarioPropietario,
            string nombreCompletoPropietario,
            int usuarioId,
            PeticionAsignarDuenioPlataformaDto peticion);
    }

    public sealed class AdministracionPlataformaServicio : IAdministracionPlataformaServicio
    {
        private const string AlfabetoCodigoRecuperacion = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        private static readonly Regex RegexDniPeruano = new("^\\d{8}$", RegexOptions.Compiled);
        private static readonly Regex RegexRucPeruano = new("^\\d{11}$", RegexOptions.Compiled);
        private static readonly Regex RegexCelularPeruano = new("^9\\d{8}$", RegexOptions.Compiled);
        private static readonly Regex RegexTelefonoWhatsapp = new(@"^\+?[0-9\s().-]+$", RegexOptions.Compiled);

        private readonly ApplicationDbContext _contexto;
        private readonly IMemoryCache _memoria;
        private readonly IAutenticacionServicio? _autenticacionServicio;
        private readonly IConfiguration _configuracion;

        public AdministracionPlataformaServicio(
            ApplicationDbContext contexto,
            IMemoryCache memoria,
            IConfiguration configuracion,
            IAutenticacionServicio? autenticacionServicio = null)
        {
            _contexto = contexto;
            _memoria = memoria;
            _autenticacionServicio = autenticacionServicio;
            _configuracion = configuracion;
        }

        public async Task<ConfiguracionContactoPlataformaDto> ObtenerContactoSoporteAsync()
        {
            var configuracion = await _contexto.ConfiguracionesPlataforma
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == 1);

            return new ConfiguracionContactoPlataformaDto
            {
                TelefonoWhatsapp = configuracion is null
                    ? LimpiarContacto(_configuracion["Seguridad:WhatsappSoportePlataforma"])
                    : configuracion.TelefonoWhatsapp,
                CorreoSoporte = configuracion?.CorreoSoporte,
                ActualizadoUtc = configuracion?.ActualizadoUtc
            };
        }

        public async Task<ConfiguracionContactoPlataformaDto> ActualizarContactoSoporteAsync(
            int propietarioId,
            string nombreUsuarioPropietario,
            string nombreCompletoPropietario,
            PeticionActualizarContactoPlataformaDto peticion)
        {
            var telefonoWhatsapp = NormalizarTelefonoWhatsapp(peticion.TelefonoWhatsapp);
            var correoSoporte = string.IsNullOrWhiteSpace(peticion.CorreoSoporte)
                ? null
                : peticion.CorreoSoporte.Trim().ToLowerInvariant();

            if (telefonoWhatsapp is null && correoSoporte is null)
            {
                throw new InvalidOperationException("Configura al menos un canal de contacto.");
            }

            if (correoSoporte is not null
                && (correoSoporte.Length > 254 || !new EmailAddressAttribute().IsValid(correoSoporte)))
            {
                throw new InvalidOperationException("Ingresa un correo de soporte válido.");
            }

            var configuracion = await _contexto.ConfiguracionesPlataforma
                .FirstOrDefaultAsync(c => c.Id == 1);
            if (configuracion is null)
            {
                configuracion = new ConfiguracionPlataforma { Id = 1 };
                _contexto.ConfiguracionesPlataforma.Add(configuracion);
            }

            configuracion.TelefonoWhatsapp = telefonoWhatsapp;
            configuracion.CorreoSoporte = correoSoporte;
            configuracion.ActualizadoUtc = DateTimeOffset.UtcNow;
            configuracion.ActualizadoPorPropietarioId = propietarioId;

            _contexto.BitacoraPlataforma.Add(new BitacoraPlataforma
            {
                PropietarioId = propietarioId,
                NombreUsuarioPropietario = nombreUsuarioPropietario,
                NombreCompletoPropietario = nombreCompletoPropietario,
                NombreUsuarioAfectado = "Plataforma",
                NombrePersonaAfectada = "Canales de soporte",
                TipoAccion = "ActualizarContactoSoporte",
                Motivo = "Actualización de los canales de contacto de la plataforma."
            });

            await _contexto.SaveChangesAsync();
            return await ObtenerContactoSoporteAsync();
        }

        private static string? NormalizarTelefonoWhatsapp(string? telefono)
        {
            if (string.IsNullOrWhiteSpace(telefono))
            {
                return null;
            }

            var entrada = telefono.Trim();
            if (!RegexTelefonoWhatsapp.IsMatch(entrada))
            {
                throw new InvalidOperationException("El WhatsApp debe contener solo números y separadores válidos.");
            }

            var digitos = new string(entrada.Where(char.IsDigit).ToArray());
            if (!Regex.IsMatch(digitos, @"^(?:51)?9\d{8}$"))
            {
                throw new InvalidOperationException(
                    "Ingresa un celular peruano de 9 dígitos que inicie con 9, con o sin código +51.");
            }

            return digitos.StartsWith("51", StringComparison.Ordinal)
                ? $"+{digitos}"
                : $"+51{digitos}";
        }

        private static string? LimpiarContacto(string? valor) =>
            string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();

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
            var totalComunes = usuarios.Count(u => u.Rol == RolUsuario.UsuarioComun);
            var totalOperadores = totalPersonas - totalTitulares - totalComunes;
            var totalSuspendidas = usuarios.Count(u => u.SuspendidoPorPlataforma);
            var totalActivas = usuarios.Count(u => u.Activo && !u.SuspendidoPorPlataforma);
            var totalInactivas = usuarios.Count(u => !u.Activo && !u.SuspendidoPorPlataforma);
            var totalClerk = usuarios.Count(u =>
                string.Equals(u.ProveedorAutenticacion, "Clerk", StringComparison.OrdinalIgnoreCase)
                || !string.IsNullOrWhiteSpace(u.ClerkUsuarioId));
            var totalLocal = totalPersonas - totalClerk;
            var totalActivas24h = usuarios.Count(u => u.UltimoAcceso.HasValue && u.UltimoAcceso.Value >= hace24HorasUtc);
            var totalNuevas30d = usuarios.Count(u => u.FechaCreacion >= hace30DiasUtc);

            var contactoSoporte = await ObtenerContactoSoporteAsync();
            return new ResumenPersonasPlataformaDto
            {
                TotalPersonasRegistradas = totalPersonas,
                TotalTitularesRegistrados = totalTitulares,
                TotalPersonalOperativo = totalOperadores,
                TotalUsuariosComunes = totalComunes,
                TotalPersonasActivas = totalActivas,
                TotalSuspendidasPorPlataforma = totalSuspendidas,
                TotalInactivas = totalInactivas,
                TotalAutenticacionClerk = totalClerk,
                TotalAutenticacionLocal = totalLocal,
                TotalInvitacionesPendientes = usuariosConInvitacionPendiente,
                TotalActivasUltimas24Horas = totalActivas24h,
                TotalNuevasUltimos30Dias = totalNuevas30d,
                WhatsappSoporte = contactoSoporte.TelefonoWhatsapp,
                CorreoSoporte = contactoSoporte.CorreoSoporte,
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
                var terminoNumerico = new string(busqueda.Where(char.IsDigit).ToArray());
                var buscarPorNumero =
                    terminoNumerico.Length > 0 && !busqueda.Any(char.IsLetter);
                filtrados = filtrados.Where(d =>
                    d.NombreCompleto.ToLowerInvariant().Contains(termino)
                    || d.NombreUsuario.ToLowerInvariant().Contains(termino)
                    || d.NombreColiseo.ToLowerInvariant().Contains(termino)
                    || d.Ciudad.ToLowerInvariant().Contains(termino)
                    || (d.CorreoElectronico != null && d.CorreoElectronico.ToLowerInvariant().Contains(termino))
                    || (d.Telefono != null && d.Telefono.ToLowerInvariant().Contains(termino))
                    || (buscarPorNumero &&
                        ((d.Telefono != null &&
                          new string(d.Telefono.Where(char.IsDigit).ToArray()).Contains(terminoNumerico))
                         || d.CodigoAccesoEmpresa.Contains(terminoNumerico)
                         || d.UsuarioId.ToString().Contains(terminoNumerico)
                         || d.CantidadPersonasEmpresa.ToString().Contains(terminoNumerico)
                         || d.CantidadOperadoresEmpresa.ToString().Contains(terminoNumerico))));
            }

            var contactoSoporte = await ObtenerContactoSoporteAsync();
            return new ListadoDueniosPlataformaDto
            {
                TotalDuenios = totalDuenios,
                TotalPersonasEnEmpresas = totalPersonasEnEmpresas,
                TotalDueniosSuspendidos = totalSuspendidos,
                WhatsappSoporte = contactoSoporte.TelefonoWhatsapp,
                CorreoSoporte = contactoSoporte.CorreoSoporte,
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
                var terminoNumerico = new string(busqueda.Where(char.IsDigit).ToArray());
                var buscarPorNumero =
                    terminoNumerico.Length > 0 && !busqueda.Any(char.IsLetter);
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

        // ── Usuarios Comunes ─────────────────────────────────────────────────────

        public async Task<ListadoUsuariosComunesDto> ObtenerUsuariosComunesPaginadosAsync(
            string? busqueda,
            string? estado,
            int pagina,
            int tamanoPagina)
        {
            pagina = Math.Max(1, pagina);
            tamanoPagina = Math.Clamp(tamanoPagina, 1, 100);

            var consulta = _contexto.UsuariosSistema
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(u => u.Rol == RolUsuario.UsuarioComun);

            if (!string.IsNullOrWhiteSpace(busqueda))
            {
                var termino = busqueda.Trim().ToLowerInvariant().TrimStart('@');
                var terminoNumerico = new string(busqueda.Where(char.IsDigit).ToArray());
                var buscarPorNumero =
                    terminoNumerico.Length > 0 && !busqueda.Any(char.IsLetter);
                consulta = consulta.Where(u =>
                    u.NombreUsuario.ToLower().Contains(termino) ||
                    u.NombreCompleto.ToLower().Contains(termino) ||
                    (u.CorreoElectronico != null && u.CorreoElectronico.ToLower().Contains(termino)) ||
                    (u.Telefono != null && u.Telefono.ToLower().Contains(termino)) ||
                    (u.DocumentoIdentidad != null && u.DocumentoIdentidad.Contains(termino)) ||
                    (u.NombreComercialSolicitudDuenio != null &&
                     u.NombreComercialSolicitudDuenio.ToLower().Contains(termino)) ||
                    (u.CiudadSolicitudDuenio != null &&
                     u.CiudadSolicitudDuenio.ToLower().Contains(termino)) ||
                    (u.RucSolicitudDuenio != null && u.RucSolicitudDuenio.Contains(termino)) ||
                    (u.TelefonoEmpresaSolicitudDuenio != null &&
                     u.TelefonoEmpresaSolicitudDuenio.Contains(termino)) ||
                    (buscarPorNumero &&
                     (
                         (u.Telefono != null &&
                          u.Telefono.Replace("+", "").Replace(" ", "").Replace("-", "")
                              .Replace("(", "").Replace(")", "").Contains(terminoNumerico)) ||
                         (u.TelefonoEmpresaSolicitudDuenio != null &&
                          u.TelefonoEmpresaSolicitudDuenio.Replace("+", "").Replace(" ", "")
                              .Replace("-", "").Replace("(", "").Replace(")", "")
                              .Contains(terminoNumerico))
                     )));
            }

            if (!string.IsNullOrWhiteSpace(estado))
            {
                switch (estado.ToLower())
                {
                    case "solicitante":
                        consulta = consulta.Where(u => u.QuiereSerDuenio);
                        break;
                    case "suspendido":
                        consulta = consulta.Where(u => u.SuspendidoPorPlataforma);
                        break;
                    case "activo":
                        consulta = consulta.Where(u => u.Activo && !u.SuspendidoPorPlataforma);
                        break;
                }
            }

            var total = await consulta.CountAsync();
            var totalSolicitantes = await _contexto.UsuariosSistema
                .IgnoreQueryFilters()
                .AsNoTracking()
                .CountAsync(u => u.Rol == RolUsuario.UsuarioComun && u.QuiereSerDuenio);

            var usuarios = await consulta
                .OrderByDescending(u => u.QuiereSerDuenio)
                .ThenByDescending(u => u.FechaSolicitudDuenioUtc)
                .ThenByDescending(u => u.FechaCreacion)
                .Skip((pagina - 1) * tamanoPagina)
                .Take(tamanoPagina)
                .ToListAsync();

            var dtos = usuarios.Select(u =>
            {
                var fechaRegistro = new DateTimeOffset(DateTime.SpecifyKind(u.FechaCreacion, DateTimeKind.Utc));
                DateTimeOffset? ultimoAcceso = u.UltimoAcceso.HasValue
                    ? new DateTimeOffset(DateTime.SpecifyKind(u.UltimoAcceso.Value, DateTimeKind.Utc))
                    : null;

                return new UsuarioComunResumenDto
                {
                    Id = u.Id,
                    NombreUsuario = u.NombreUsuario,
                    NombreCompleto = u.NombreCompleto,
                    CorreoElectronico = u.CorreoElectronico,
                    Telefono = u.Telefono,
                    FotoPerfilUrl = u.FotoPerfilUrl,
                    ProveedorAutenticacion = string.IsNullOrWhiteSpace(u.ProveedorAutenticacion) ? "Clerk" : u.ProveedorAutenticacion,
                    QuiereSerDuenio = u.QuiereSerDuenio,
                    NotaSolicitudDuenio = u.NotaSolicitudDuenio,
                    FechaSolicitudDuenioUtc = u.FechaSolicitudDuenioUtc,
                    NombreComercialSolicitudDuenio = u.NombreComercialSolicitudDuenio,
                    CiudadSolicitudDuenio = u.CiudadSolicitudDuenio,
                    RucSolicitudDuenio = u.RucSolicitudDuenio,
                    TelefonoEmpresaSolicitudDuenio = u.TelefonoEmpresaSolicitudDuenio,
                    MotivoRechazoSolicitudDuenio = u.MotivoRechazoSolicitudDuenio,
                    DocumentoIdentidad = u.DocumentoIdentidad,
                    Activo = u.Activo,
                    SuspendidoPorPlataforma = u.SuspendidoPorPlataforma,
                    FechaRegistro = fechaRegistro,
                    UltimoAcceso = ultimoAcceso
                };
            }).ToList();

            var contactoSoporte = await ObtenerContactoSoporteAsync();
            return new ListadoUsuariosComunesDto
            {
                TotalUsuariosComunes = total,
                TotalSolicitantes = totalSolicitantes,
                Pagina = pagina,
                TamanoPagina = tamanoPagina,
                TotalPaginas = (int)Math.Ceiling((double)total / tamanoPagina),
                WhatsappSoporte = contactoSoporte.TelefonoWhatsapp,
                CorreoSoporte = contactoSoporte.CorreoSoporte,
                Usuarios = dtos
            };
        }

        public async Task RechazarSolicitudDuenioAsync(
            int propietarioId,
            string nombreUsuarioPropietario,
            string nombreCompletoPropietario,
            int usuarioId,
            PeticionRechazarSolicitudDuenioDto peticion)
        {
            var motivo = peticion.Motivo?.Trim() ?? string.Empty;
            if (motivo.Length < 5 || motivo.Length > 300)
            {
                throw new InvalidOperationException("El motivo debe tener entre 5 y 300 caracteres.");
            }

            var usarTransaccion = _contexto.Database.IsRelational()
                && _contexto.Database.CurrentTransaction is null;
            await using var transaccion = usarTransaccion
                ? await _contexto.Database.BeginTransactionAsync()
                : null;

            try
            {
                var solicitudesActualizadas = await _contexto.UsuariosSistema
                    .IgnoreQueryFilters()
                    .Where(u =>
                        u.Id == usuarioId
                        && u.Rol == RolUsuario.UsuarioComun
                        && u.QuiereSerDuenio)
                    .ExecuteUpdateAsync(actualizar => actualizar
                        .SetProperty(u => u.QuiereSerDuenio, false)
                        .SetProperty(u => u.MotivoRechazoSolicitudDuenio, motivo));

                if (solicitudesActualizadas != 1)
                {
                    throw new InvalidOperationException("La solicitud ya fue atendida o no existe.");
                }

                var usuario = await _contexto.UsuariosSistema
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .FirstAsync(u => u.Id == usuarioId);

                _contexto.BitacoraPlataforma.Add(new BitacoraPlataforma
                {
                    PropietarioId = propietarioId,
                    NombreUsuarioPropietario = nombreUsuarioPropietario,
                    NombreCompletoPropietario = nombreCompletoPropietario,
                    UsuarioAfectadoId = usuario.Id,
                    NombreUsuarioAfectado = usuario.NombreUsuario,
                    NombrePersonaAfectada = usuario.NombreCompleto,
                    TipoAccion = "RechazarSolicitudDuenio",
                    Motivo = motivo,
                    FechaRegistro = DateTimeOffset.UtcNow
                });
                await _contexto.SaveChangesAsync();

                if (transaccion is not null)
                {
                    await transaccion.CommitAsync();
                }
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

        public async Task<DuenioResumenPlataformaDto> AsignarDuenioDesdeUsuarioComunAsync(
            int propietarioId,
            string nombreUsuarioPropietario,
            string nombreCompletoPropietario,
            int usuarioId,
            PeticionAsignarDuenioPlataformaDto peticion)
        {
            // Cargar usuario
            var usuario = await _contexto.UsuariosSistema
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(u => u.Id == usuarioId && u.Rol == RolUsuario.UsuarioComun);

            if (usuario is null)
                throw new InvalidOperationException("Usuario común no encontrado o ya fue asignado.");

            if (!usuario.QuiereSerDuenio)
                throw new InvalidOperationException("El usuario no tiene una solicitud pendiente de aprobación.");

            if (usuario.SuspendidoPorPlataforma)
                throw new InvalidOperationException("El usuario está suspendido y no puede recibir un coliseo.");

            var empresaIdAnterior = usuario.EmpresaId;
            var versionSesionAnterior = Math.Max(1, usuario.VersionSesion);

            var nombreComercial = usuario.NombreComercialSolicitudDuenio?.Trim();
            if (string.IsNullOrWhiteSpace(nombreComercial))
                throw new InvalidOperationException("La solicitud no contiene un nombre de coliseo válido.");

            var ciudad = string.IsNullOrWhiteSpace(usuario.CiudadSolicitudDuenio)
                ? "Lima"
                : usuario.CiudadSolicitudDuenio.Trim();
            var ruc = string.IsNullOrWhiteSpace(usuario.RucSolicitudDuenio)
                ? null
                : usuario.RucSolicitudDuenio.Trim();
            var telefonoEmpresa = string.IsNullOrWhiteSpace(usuario.TelefonoEmpresaSolicitudDuenio)
                ? null
                : usuario.TelefonoEmpresaSolicitudDuenio.Trim();

            if (!string.Equals(peticion.NombreComercial?.Trim(), nombreComercial, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(
                    string.IsNullOrWhiteSpace(peticion.Ciudad) ? "Lima" : peticion.Ciudad.Trim(),
                    ciudad,
                    StringComparison.OrdinalIgnoreCase)
                || !string.Equals(
                    string.IsNullOrWhiteSpace(peticion.Ruc) ? null : peticion.Ruc.Trim(),
                    ruc,
                    StringComparison.Ordinal)
                || !string.Equals(
                    string.IsNullOrWhiteSpace(peticion.TelefonoEmpresa) ? null : peticion.TelefonoEmpresa.Trim(),
                    telefonoEmpresa,
                    StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Los datos de aprobación no coinciden con la solicitud enviada.");
            }

            if (ruc is not null && !RegexRucPeruano.IsMatch(ruc))
                throw new InvalidOperationException("El RUC de la solicitud no tiene 11 dígitos.");
            if (telefonoEmpresa is not null && !RegexCelularPeruano.IsMatch(telefonoEmpresa))
                throw new InvalidOperationException("El celular de contacto de la solicitud no es válido.");
            if (usuario.DocumentoIdentidad is null || !RegexDniPeruano.IsMatch(usuario.DocumentoIdentidad))
                throw new InvalidOperationException("El DNI de la solicitud está incompleto o no es válido.");
            if (usuario.Telefono is null || !RegexCelularPeruano.IsMatch(usuario.Telefono))
                throw new InvalidOperationException("El celular personal de la solicitud está incompleto o no es válido.");

            // Generar código de acceso único
            string codigoAcceso = string.Empty;
            for (var intento = 0; intento < 20; intento++)
            {
                var buffer = new char[5];
                for (var i = 0; i < buffer.Length; i++)
                    buffer[i] = AlfabetoCodigoRecuperacion[RandomNumberGenerator.GetInt32(AlfabetoCodigoRecuperacion.Length)];
                var candidato = $"COL-{new string(buffer)}";
                var existe = await _contexto.EmpresasColiseo
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .AnyAsync(e => e.CodigoAcceso == candidato);
                if (!existe)
                {
                    codigoAcceso = candidato;
                    break;
                }
            }

            if (string.IsNullOrEmpty(codigoAcceso))
                throw new InvalidOperationException("No se pudo generar un código de coliseo único. Intente nuevamente.");

            var usarTransaccion = _contexto.Database.IsRelational()
                && _contexto.Database.CurrentTransaction is null;
            await using var transaccion = usarTransaccion
                ? await _contexto.Database.BeginTransactionAsync()
                : null;

            try
            {
                var solicitudActualizada = await _contexto.UsuariosSistema
                    .IgnoreQueryFilters()
                    .Where(u =>
                        u.Id == usuarioId
                        && u.Rol == RolUsuario.UsuarioComun
                        && u.QuiereSerDuenio
                        && !u.SuspendidoPorPlataforma
                        && u.DocumentoIdentidad == usuario.DocumentoIdentidad
                        && u.Telefono == usuario.Telefono
                        && u.NombreComercialSolicitudDuenio == usuario.NombreComercialSolicitudDuenio
                        && u.CiudadSolicitudDuenio == usuario.CiudadSolicitudDuenio
                        && u.RucSolicitudDuenio == usuario.RucSolicitudDuenio
                        && u.TelefonoEmpresaSolicitudDuenio == usuario.TelefonoEmpresaSolicitudDuenio
                        && u.NotaSolicitudDuenio == usuario.NotaSolicitudDuenio)
                    .ExecuteUpdateAsync(actualizar => actualizar
                        .SetProperty(u => u.QuiereSerDuenio, false));

                if (solicitudActualizada != 1)
                {
                    throw new InvalidOperationException("La solicitud cambió o fue atendida por otra persona. Actualiza el panel e inténtalo nuevamente.");
                }

                var nuevaEmpresa = new EmpresaColiseo
                {
                    CodigoAcceso = codigoAcceso,
                    NombreComercial = nombreComercial,
                    RazonSocial = nombreComercial,
                    Ruc = ruc,
                    Ciudad = ciudad,
                    Telefono = telefonoEmpresa,
                    CorreoContacto = usuario.CorreoElectronico,
                    Activa = true,
                    FechaRegistro = DateTimeOffset.UtcNow
                };

                _contexto.EmpresasColiseo.Add(nuevaEmpresa);
                await _contexto.SaveChangesAsync();

                // Crear registro DuenioEmpresa
                var nuevoDuenio = new DuenioEmpresa
                {
                    EmpresaId = nuevaEmpresa.Id,
                    UsuarioSistemaId = usuario.Id,
                    NombreUsuario = usuario.NombreUsuario,
                    NombreCompleto = usuario.NombreCompleto,
                    Telefono = usuario.Telefono,
                    CorreoElectronico = usuario.CorreoElectronico,
                    DocumentoIdentidad = usuario.DocumentoIdentidad,
                    ClerkUsuarioId = usuario.ClerkUsuarioId,
                    ProveedorAutenticacion = string.IsNullOrWhiteSpace(usuario.ProveedorAutenticacion) ? "Clerk" : usuario.ProveedorAutenticacion,
                    FotoPerfilUrl = usuario.FotoPerfilUrl,
                    Activo = true,
                    FechaRegistro = DateTimeOffset.UtcNow
                };
                _contexto.DueniosEmpresa.Add(nuevoDuenio);
                await _contexto.SaveChangesAsync();

                // Actualizar usuario: promover a Dueño
                usuario.EmpresaId = nuevaEmpresa.Id;
                usuario.Rol = RolUsuario.Duenio;
                usuario.QuiereSerDuenio = false;
                usuario.NotaSolicitudDuenio = null;
                usuario.NombreComercialSolicitudDuenio = null;
                usuario.CiudadSolicitudDuenio = null;
                usuario.RucSolicitudDuenio = null;
                usuario.TelefonoEmpresaSolicitudDuenio = null;
                usuario.MotivoRechazoSolicitudDuenio = null;
                usuario.VersionSesion = versionSesionAnterior + 1;

                await _contexto.SaveChangesAsync();

                // Registrar en bitácora
                _contexto.BitacoraPlataforma.Add(new BitacoraPlataforma
                {
                    PropietarioId = propietarioId,
                    NombreUsuarioPropietario = nombreUsuarioPropietario,
                    NombreCompletoPropietario = nombreCompletoPropietario,
                    UsuarioAfectadoId = usuario.Id,
                    NombreUsuarioAfectado = usuario.NombreUsuario,
                    NombrePersonaAfectada = usuario.NombreCompleto,
                    TipoAccion = "AsignarDuenioDesdeComun",
                    Motivo = $"Usuario común promovido a Dueño del coliseo \"{nombreComercial}\" ({codigoAcceso}).",
                    FechaRegistro = DateTimeOffset.UtcNow
                });
                await _contexto.SaveChangesAsync();

                if (transaccion is not null)
                    await transaccion.CommitAsync();

                if (_autenticacionServicio is not null)
                {
                    _autenticacionServicio.InvalidarCacheSesionUsuario(
                        empresaIdAnterior,
                        usuario.Id,
                        usuario.NombreUsuario,
                        versionSesionAnterior);
                }
                else
                {
                    _memoria.Remove(AutenticacionServicio.ObtenerClaveCacheUsuario(
                        empresaIdAnterior,
                        usuario.Id,
                        usuario.NombreUsuario,
                        versionSesionAnterior));
                }

                return new DuenioResumenPlataformaDto
                {
                    UsuarioId = usuario.Id,
                    NombreUsuario = usuario.NombreUsuario,
                    NombreCompleto = usuario.NombreCompleto,
                    CorreoElectronico = usuario.CorreoElectronico,
                    NombreColiseo = nuevaEmpresa.NombreComercial,
                    Ciudad = nuevaEmpresa.Ciudad ?? "Lima",
                    EmpresaId = nuevaEmpresa.Id,
                    Activo = usuario.Activo,
                    SuspendidoPorPlataforma = usuario.SuspendidoPorPlataforma,
                    CantidadPersonasEmpresa = 0,
                    CantidadOperadoresEmpresa = 0,
                    FechaRegistro = new DateTimeOffset(DateTime.SpecifyKind(usuario.FechaCreacion, DateTimeKind.Utc)),
                    UltimoAcceso = usuario.UltimoAcceso.HasValue
                        ? new DateTimeOffset(DateTime.SpecifyKind(usuario.UltimoAcceso.Value, DateTimeKind.Utc))
                        : null
                };
            }
            catch
            {
                if (transaccion is not null)
                    await transaccion.RollbackAsync();
                throw;
            }
        }
    }
}
