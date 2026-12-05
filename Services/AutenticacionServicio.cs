using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;
using SilogisApi.Data;
using SilogisApi.Models;

namespace SilogisApi.Services
{
    public sealed class CuentaSuspendidaPlataformaException : Exception
    {
        public string? Motivo { get; }
        public string? WhatsappSoporte { get; }
        public string? CorreoSoporte { get; }

        public CuentaSuspendidaPlataformaException(
            string? motivo,
            string? whatsappSoporte,
            string? correoSoporte)
            : base("Tu cuenta ha sido suspendida por la administración de la plataforma. Comunícate con soporte para regularizar tu acceso.")
        {
            Motivo = string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim();
            WhatsappSoporte = whatsappSoporte;
            CorreoSoporte = correoSoporte;
        }
    }

    public sealed class SesionActivaEnOtroDispositivoException : Exception
    {
        public string? EtiquetaDispositivoActivo { get; }
        public DateTimeOffset? UltimaActividadUtc { get; }

        public SesionActivaEnOtroDispositivoException(
            string? etiquetaDispositivoActivo,
            DateTimeOffset? ultimaActividadUtc)
            : base(string.IsNullOrWhiteSpace(etiquetaDispositivoActivo)
                ? "Esta cuenta ya tiene una sesión activa en otro dispositivo. Cierra sesión en ese equipo o solicita al Dueño o Administrador cerrar la sesión."
                : $"Esta cuenta ya tiene una sesión activa en otro dispositivo ({etiquetaDispositivoActivo}). Cierra sesión en ese equipo o solicita al Dueño o Administrador cerrar la sesión.")
        {
            EtiquetaDispositivoActivo = string.IsNullOrWhiteSpace(etiquetaDispositivoActivo)
                ? null
                : etiquetaDispositivoActivo.Trim();
            UltimaActividadUtc = ultimaActividadUtc;
        }
    }

    public sealed class SeleccionColiseoRequeridaException : Exception
    {
        public IReadOnlyList<OpcionColiseoAccesoDto> ColiseosDisponibles { get; }

        public SeleccionColiseoRequeridaException(IReadOnlyList<OpcionColiseoAccesoDto> coliseosDisponibles)
            : base("Tus credenciales coinciden en más de un coliseo. Elige a cuál deseas ingresar.")
        {
            ColiseosDisponibles = coliseosDisponibles;
        }
    }

    public class AutenticacionServicio : IAutenticacionServicio
    {
        private const string AlfabetoCodigoColiseo = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        private static readonly Regex RegexNombreUsuario = new("^[a-zA-Z0-9._-]{3,40}$", RegexOptions.Compiled);
        private static readonly Regex RegexRucPeruano = new("^\\d{11}$", RegexOptions.Compiled);
        private static readonly Regex RegexDniPeruano = new("^\\d{8}$", RegexOptions.Compiled);
        private static readonly Regex RegexCelularPeruano = new("^9\\d{8}$", RegexOptions.Compiled);
        private static readonly Regex RegexCaracteresNoUsuario = new("[^a-z0-9._-]+", RegexOptions.Compiled);
        private static readonly System.Threading.SemaphoreSlim SemaforoJwks = new(1, 1);

        private readonly ApplicationDbContext _contexto;
        private readonly IDataProtector _protectorToken;
        private readonly IMemoryCache _memoria;
        private readonly IConfiguration _configuracion;
        private readonly IHttpClientFactory _fabricaHttp;
        private readonly IHostEnvironment _entorno;
        private readonly IServicioCorreoElectronico _servicioCorreo;

        public AutenticacionServicio(
            ApplicationDbContext contexto,
            IDataProtectionProvider proveedorProteccion,
            IMemoryCache memoria,
            IConfiguration configuracion,
            IHttpClientFactory fabricaHttp,
            IHostEnvironment entorno,
            IServicioCorreoElectronico servicioCorreo)
        {
            _contexto = contexto;
            _protectorToken = proveedorProteccion.CreateProtector("SilogisApi.Autenticacion.Sesion.v1");
            _memoria = memoria;
            _configuracion = configuracion;
            _fabricaHttp = fabricaHttp;
            _entorno = entorno;
            _servicioCorreo = servicioCorreo;
        }

        private static (string Identificador, string? DniCandidato, string? CelularCandidato) ExtraerIdentificadoresAcceso(string entrada)
        {
            var limpio = entrada.Trim().ToLowerInvariant();
            var soloDigitos = new string(entrada.Where(char.IsDigit).ToArray());

            string? dniCandidato = soloDigitos.Length == 8 ? soloDigitos : null;
            string? celularCandidato = null;
            if (soloDigitos.Length == 9 && soloDigitos.StartsWith('9'))
            {
                celularCandidato = soloDigitos;
            }
            else if (soloDigitos.Length == 11 && soloDigitos.StartsWith("519", StringComparison.Ordinal))
            {
                celularCandidato = soloDigitos[2..];
            }

            return (limpio, dniCandidato, celularCandidato);
        }

        public async Task<RespuestaLoginDto?> IniciarSesionAsync(
            string nombreUsuario,
            string clave,
            string? codigoColiseo = null,
            string? dispositivoId = null,
            string? etiquetaDispositivo = null)
        {
            if (string.IsNullOrWhiteSpace(nombreUsuario) || string.IsNullOrEmpty(clave) || clave.Length > 128)
            {
                return null;
            }

            var codigoNormalizado = string.IsNullOrWhiteSpace(codigoColiseo)
                ? null
                : codigoColiseo.Trim().ToUpperInvariant();
            var (identificador, dniCandidato, celularCandidato) = ExtraerIdentificadoresAcceso(nombreUsuario);
            var dispositivoNormalizado = NormalizarDispositivoId(dispositivoId);
            var etiquetaNormalizada = NormalizarEtiquetaDispositivo(etiquetaDispositivo);
            var ahoraOffsetUtc = DateTimeOffset.UtcNow;

            // 1. Acceso del Propietario de la Plataforma
            var esCodigoExclusivoPlataforma = codigoNormalizado == "PLATAFORMA" || codigoNormalizado == "PROPIETARIO";
            var evaluarPropietario = codigoNormalizado is null
                || esCodigoExclusivoPlataforma
                || (codigoNormalizado == "COL-PRINCIPAL" && identificador == "propietario");

            if (evaluarPropietario)
            {
                var propietario = await _contexto.PropietariosPlataforma
                    .FirstOrDefaultAsync(p =>
                        p.NombreUsuario.ToLower() == identificador
                        || (p.CorreoElectronico != null && p.CorreoElectronico.ToLower() == identificador)
                        || (dniCandidato != null && p.DocumentoIdentidad == dniCandidato)
                        || (celularCandidato != null && p.Telefono == celularCandidato));

                if (propietario is not null)
                {
                    if (propietario.Activo && VerificarClave(clave, propietario.ClaveHash, propietario.ClaveSalt))
                    {
                        ValidarDispositivoUnicoPropietario(propietario, dispositivoNormalizado, ahoraOffsetUtc);
                        var versionPropietarioAnterior = propietario.VersionSesion;
                        propietario.VersionSesion = Math.Max(1, propietario.VersionSesion) + 1;
                        propietario.DispositivoSesionActivaId = dispositivoNormalizado;
                        propietario.EtiquetaDispositivoActivo = etiquetaNormalizada;
                        propietario.UltimaActividadSesionUtc = ahoraOffsetUtc;
                        propietario.UltimoAcceso = ahoraOffsetUtc;
                        await _contexto.SaveChangesAsync();

                        _memoria.Remove(ObtenerClaveCachePropietario(propietario.Id, propietario.NombreUsuario, versionPropietarioAnterior));
                        PrecalentarCachePropietarioSesion(propietario);
                        var tokenPropietario = GenerarTokenSesionPropietario(propietario);
                        return ConstruirRespuestaLoginPropietario(propietario, tokenPropietario);
                    }

                    if (esCodigoExclusivoPlataforma)
                    {
                        return null;
                    }
                }
                else if (esCodigoExclusivoPlataforma)
                {
                    return null;
                }
            }

            // 2. Búsqueda automática o filtrada en coliseos activos (por usuario, correo, DNI o celular)
            var consultaCandidatos = _contexto.UsuariosSistema
                .IgnoreQueryFilters()
                .Include(u => u.Empresa)
                .Where(u =>
                    u.Activo
                    && u.Rol != RolUsuario.SecretarioActa
                    && u.Empresa != null
                    && (u.Empresa.Activa || (u.Rol == RolUsuario.UsuarioComun && u.EmpresaId == 0))
                    && (u.NombreUsuario.ToLower() == identificador
                        || (u.CorreoElectronico != null && u.CorreoElectronico.ToLower() == identificador)
                        || (dniCandidato != null && u.DocumentoIdentidad == dniCandidato)
                        || (celularCandidato != null && u.Telefono == celularCandidato)));

            if (codigoNormalizado is not null)
            {
                consultaCandidatos = consultaCandidatos.Where(u => u.Empresa!.CodigoAcceso == codigoNormalizado);
            }

            var candidatos = await consultaCandidatos.ToListAsync();
            if (candidatos.Count == 0)
            {
                return null;
            }

            var coincidenciasClave = candidatos
                .Where(u => VerificarClave(clave, u.ClaveHash, u.ClaveSalt))
                .ToList();

            if (coincidenciasClave.Count == 0)
            {
                return null;
            }

            var noSuspendidos = coincidenciasClave
                .Where(u => !u.SuspendidoPorPlataforma)
                .ToList();

            if (noSuspendidos.Count == 0)
            {
                var suspendido = coincidenciasClave[0];
                var contactoSoporte = await ObtenerContactoSoporteAsync();
                throw new CuentaSuspendidaPlataformaException(
                    suspendido.MotivoSuspensionPlataforma,
                    contactoSoporte.TelefonoWhatsapp,
                    contactoSoporte.CorreoSoporte);
            }

            // Si coincide con usuario + contraseña en más de un coliseo activo, pedir elección de 1 toque
            if (noSuspendidos.Count > 1)
            {
                var opciones = noSuspendidos
                    .OrderBy(u => u.Empresa!.NombreComercial)
                    .Select(u => new OpcionColiseoAccesoDto
                    {
                        CodigoColiseo = u.Empresa!.CodigoAcceso,
                        NombreEmpresa = u.Empresa!.NombreComercial,
                        Ciudad = u.Empresa!.Ciudad ?? string.Empty,
                        RolEtiqueta = JerarquiaRoles.ObtenerEtiquetaRol(u.Rol)
                    })
                    .ToList();

                throw new SeleccionColiseoRequeridaException(opciones);
            }

            var usuario = noSuspendidos[0];
            var empresa = usuario.Empresa!;

            ValidarDispositivoUnicoUsuario(usuario, dispositivoNormalizado, ahoraOffsetUtc);

            var ahoraUtc = ahoraOffsetUtc.UtcDateTime;
            var versionAnterior = usuario.VersionSesion;
            usuario.VersionSesion = Math.Max(1, usuario.VersionSesion) + 1;
            usuario.DispositivoSesionActivaId = dispositivoNormalizado;
            usuario.EtiquetaDispositivoActivo = etiquetaNormalizada;
            usuario.UltimaActividadSesionUtc = ahoraOffsetUtc;
            usuario.UltimoAcceso = ahoraUtc;
            await SincronizarUltimoAccesoTablaDedicadaAsync(usuario, ahoraOffsetUtc);
            await _contexto.SaveChangesAsync();

            _memoria.Remove(ObtenerClaveCacheUsuario(usuario.EmpresaId, usuario.Id, usuario.NombreUsuario, versionAnterior));
            PrecalentarCacheUsuarioSesion(usuario, empresa);
            var token = GenerarTokenSesion(usuario);
            return ConstruirRespuestaLogin(usuario, empresa, token);
        }

        public async Task CerrarSesionAsync(int empresaId, int usuarioId, RolUsuario? rol = null)
        {
            if (empresaId == 0 && (rol is null || rol == RolUsuario.PropietarioPlataforma))
            {
                var propietario = await _contexto.PropietariosPlataforma
                    .FirstOrDefaultAsync(p => p.Id == usuarioId);

                if (propietario is not null)
                {
                    var versionPropAnterior = propietario.VersionSesion;
                    propietario.VersionSesion = Math.Max(1, propietario.VersionSesion) + 1;
                    propietario.DispositivoSesionActivaId = null;
                    propietario.EtiquetaDispositivoActivo = null;
                    propietario.UltimaActividadSesionUtc = null;
                    await _contexto.SaveChangesAsync();
                    _memoria.Remove(ObtenerClaveCachePropietario(propietario.Id, propietario.NombreUsuario, versionPropAnterior));
                    return;
                }

                if (rol == RolUsuario.PropietarioPlataforma)
                {
                    return;
                }
            }

            var usuario = await _contexto.UsuariosSistema
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(u => u.Id == usuarioId && u.EmpresaId == empresaId);

            if (usuario is null)
            {
                return;
            }

            var versionAnterior = usuario.VersionSesion;
            usuario.VersionSesion = Math.Max(1, usuario.VersionSesion) + 1;
            usuario.DispositivoSesionActivaId = null;
            usuario.EtiquetaDispositivoActivo = null;
            usuario.UltimaActividadSesionUtc = null;
            await _contexto.SaveChangesAsync();
            _memoria.Remove(ObtenerClaveCacheUsuario(usuario.EmpresaId, usuario.Id, usuario.NombreUsuario, versionAnterior));
        }

        public async Task<bool> CerrarSesionesUsuarioEmpresaAsync(int empresaId, int usuarioIdActual, int usuarioDestinoId)
        {
            var usuario = await _contexto.UsuariosSistema
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(u => u.Id == usuarioDestinoId && u.EmpresaId == empresaId);

            if (usuario is null)
            {
                return false;
            }

            if (usuario.Id == usuarioIdActual)
            {
                throw new InvalidOperationException("Usa el botón Cerrar sesión para cerrar tu propia sesión.");
            }

            var usuarioActual = await _contexto.UsuariosSistema
                .IgnoreQueryFilters()
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == usuarioIdActual && u.EmpresaId == empresaId);

            if (usuarioActual is null || (usuario.Rol == RolUsuario.Duenio && usuarioActual.Rol != RolUsuario.Duenio))
            {
                throw new InvalidOperationException("Solo otro Dueño puede cerrar las sesiones del Dueño de la empresa.");
            }

            var versionAnterior = usuario.VersionSesion;
            usuario.VersionSesion = Math.Max(1, usuario.VersionSesion) + 1;
            usuario.DispositivoSesionActivaId = null;
            usuario.EtiquetaDispositivoActivo = null;
            usuario.UltimaActividadSesionUtc = null;
            await RevocarAccesosRapidosUsuarioAsync(usuario.Id);
            await _contexto.SaveChangesAsync();
            _memoria.Remove(ObtenerClaveCacheUsuario(usuario.EmpresaId, usuario.Id, usuario.NombreUsuario, versionAnterior));
            return true;
        }

        public async Task<RespuestaAccesoRapidoDto> RegistrarAccesoRapidoAsync(
            int empresaId,
            int usuarioId,
            PeticionRegistrarAccesoRapidoDto peticion)
        {
            var dispositivoNormalizado = NormalizarDispositivoId(peticion.DispositivoId);
            var etiquetaNormalizada = NormalizarEtiquetaDispositivo(peticion.EtiquetaDispositivo);
            var ahoraUtc = DateTimeOffset.UtcNow;
            var fechaExpiracionUtc = ahoraUtc.AddDays(30);

            var tokenPlano = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
                .Replace('+', '-')
                .Replace('/', '_')
                .TrimEnd('=');
            var tokenHash = CalcularHashSha256(tokenPlano);

            if (empresaId == 0)
            {
                var propietario = await _contexto.PropietariosPlataforma
                    .AsNoTracking()
                    .FirstOrDefaultAsync(p => p.Id == usuarioId && p.Activo);

                if (propietario is null)
                {
                    throw new InvalidOperationException("No se encontró una cuenta activa para guardar el acceso rápido.");
                }

                var previos = await _contexto.AccesosRapidosDispositivo
                    .Where(a => a.PropietarioPlataformaId == propietario.Id && a.DispositivoId == dispositivoNormalizado && !a.Revocado)
                    .ToListAsync();
                foreach (var previo in previos)
                {
                    previo.Revocado = true;
                }

                _contexto.AccesosRapidosDispositivo.Add(new AccesoRapidoDispositivo
                {
                    PropietarioPlataformaId = propietario.Id,
                    EmpresaId = 0,
                    DispositivoId = dispositivoNormalizado,
                    TokenAccesoHash = tokenHash,
                    EtiquetaDispositivo = etiquetaNormalizada,
                    FechaCreacionUtc = ahoraUtc,
                    FechaUltimoUsoUtc = ahoraUtc,
                    FechaExpiracionUtc = fechaExpiracionUtc,
                    Revocado = false
                });

                await _contexto.SaveChangesAsync();
                return new RespuestaAccesoRapidoDto
                {
                    TokenAccesoRapido = tokenPlano,
                    FechaExpiracionUtc = fechaExpiracionUtc
                };
            }

            var usuario = await _contexto.UsuariosSistema
                .IgnoreQueryFilters()
                .Include(u => u.Empresa)
                .AsNoTracking()
                .FirstOrDefaultAsync(u =>
                    u.Id == usuarioId
                    && u.EmpresaId == empresaId
                    && u.Activo
                    && !u.SuspendidoPorPlataforma
                    && u.Empresa != null
                    && u.Empresa.Activa);

            if (usuario is null)
            {
                throw new InvalidOperationException("No se encontró una cuenta activa para guardar el acceso rápido.");
            }

            if (usuario.Rol != RolUsuario.Duenio)
            {
                var puestosCongelados = SilogisApi.Controllers.GobiernoController
                    .ParsearPuestosCongelados(usuario.Empresa?.PuestosCongeladosJson);
                if (puestosCongelados.Contains(usuario.Rol))
                {
                    var nombrePuesto = JerarquiaRoles.ObtenerEtiquetaRol(usuario.Rol);
                    throw new InvalidOperationException(
                        $"El puesto {nombrePuesto} se encuentra congelado y no puede habilitar acceso rápido.");
                }
            }

            var anterioresUsuario = await _contexto.AccesosRapidosDispositivo
                .Where(a => a.UsuarioSistemaId == usuario.Id && a.DispositivoId == dispositivoNormalizado && !a.Revocado)
                .ToListAsync();
            foreach (var previo in anterioresUsuario)
            {
                previo.Revocado = true;
            }

            _contexto.AccesosRapidosDispositivo.Add(new AccesoRapidoDispositivo
            {
                UsuarioSistemaId = usuario.Id,
                EmpresaId = usuario.EmpresaId,
                DispositivoId = dispositivoNormalizado,
                TokenAccesoHash = tokenHash,
                EtiquetaDispositivo = etiquetaNormalizada,
                FechaCreacionUtc = ahoraUtc,
                FechaUltimoUsoUtc = ahoraUtc,
                FechaExpiracionUtc = fechaExpiracionUtc,
                Revocado = false
            });

            await _contexto.SaveChangesAsync();
            return new RespuestaAccesoRapidoDto
            {
                TokenAccesoRapido = tokenPlano,
                FechaExpiracionUtc = fechaExpiracionUtc
            };
        }

        public async Task<RespuestaLoginDto?> IniciarSesionRapidaAsync(PeticionIniciarSesionRapidaDto peticion)
        {
            if (string.IsNullOrWhiteSpace(peticion.DispositivoId)
                || string.IsNullOrWhiteSpace(peticion.TokenAccesoRapido))
            {
                return null;
            }

            var dispositivoNormalizado = NormalizarDispositivoId(peticion.DispositivoId);
            var etiquetaNormalizada = NormalizarEtiquetaDispositivo(peticion.EtiquetaDispositivo);
            var tokenHash = CalcularHashSha256(peticion.TokenAccesoRapido.Trim());
            var ahoraOffsetUtc = DateTimeOffset.UtcNow;

            var registro = await _contexto.AccesosRapidosDispositivo
                .FirstOrDefaultAsync(a =>
                    a.TokenAccesoHash == tokenHash
                    && a.DispositivoId == dispositivoNormalizado
                    && !a.Revocado
                    && a.FechaExpiracionUtc > ahoraOffsetUtc);

            if (registro is null)
            {
                return null;
            }

            if (registro.PropietarioPlataformaId.HasValue)
            {
                var propietario = await _contexto.PropietariosPlataforma
                    .FirstOrDefaultAsync(p => p.Id == registro.PropietarioPlataformaId.Value && p.Activo);

                if (propietario is null)
                {
                    registro.Revocado = true;
                    await _contexto.SaveChangesAsync();
                    return null;
                }

                ValidarDispositivoUnicoPropietario(propietario, dispositivoNormalizado, ahoraOffsetUtc);

                var versionPropAnterior = propietario.VersionSesion;
                propietario.VersionSesion = Math.Max(1, propietario.VersionSesion) + 1;
                propietario.DispositivoSesionActivaId = dispositivoNormalizado;
                propietario.EtiquetaDispositivoActivo = etiquetaNormalizada;
                propietario.UltimaActividadSesionUtc = ahoraOffsetUtc;
                propietario.UltimoAcceso = ahoraOffsetUtc;
                registro.FechaUltimoUsoUtc = ahoraOffsetUtc;
                registro.FechaExpiracionUtc = ahoraOffsetUtc.AddDays(30);
                registro.EtiquetaDispositivo = etiquetaNormalizada;

                await _contexto.SaveChangesAsync();
                _memoria.Remove(ObtenerClaveCachePropietario(propietario.Id, propietario.NombreUsuario, versionPropAnterior));
                PrecalentarCachePropietarioSesion(propietario);
                var tokenProp = GenerarTokenSesionPropietario(propietario);
                return ConstruirRespuestaLoginPropietario(propietario, tokenProp);
            }

            if (!registro.UsuarioSistemaId.HasValue)
            {
                return null;
            }

            var usuario = await _contexto.UsuariosSistema
                .IgnoreQueryFilters()
                .Include(u => u.Empresa)
                .FirstOrDefaultAsync(u => u.Id == registro.UsuarioSistemaId.Value);

            if (usuario is null
                || usuario.Empresa is null
                || !usuario.Empresa.Activa
                || !usuario.Activo
                || usuario.Rol == RolUsuario.SecretarioActa)
            {
                registro.Revocado = true;
                await _contexto.SaveChangesAsync();
                return null;
            }

            if (usuario.SuspendidoPorPlataforma)
            {
                var contactoSoporte = await ObtenerContactoSoporteAsync();
                throw new CuentaSuspendidaPlataformaException(
                    usuario.MotivoSuspensionPlataforma,
                    contactoSoporte.TelefonoWhatsapp,
                    contactoSoporte.CorreoSoporte);
            }

            ValidarDispositivoUnicoUsuario(usuario, dispositivoNormalizado, ahoraOffsetUtc);

            var versionAnterior = usuario.VersionSesion;
            usuario.VersionSesion = Math.Max(1, usuario.VersionSesion) + 1;
            usuario.DispositivoSesionActivaId = dispositivoNormalizado;
            usuario.EtiquetaDispositivoActivo = etiquetaNormalizada;
            usuario.UltimaActividadSesionUtc = ahoraOffsetUtc;
            usuario.UltimoAcceso = ahoraOffsetUtc.UtcDateTime;
            registro.FechaUltimoUsoUtc = ahoraOffsetUtc;
            registro.FechaExpiracionUtc = ahoraOffsetUtc.AddDays(30);
            registro.EtiquetaDispositivo = etiquetaNormalizada;

            await SincronizarUltimoAccesoTablaDedicadaAsync(usuario, ahoraOffsetUtc);
            await _contexto.SaveChangesAsync();

            _memoria.Remove(ObtenerClaveCacheUsuario(usuario.EmpresaId, usuario.Id, usuario.NombreUsuario, versionAnterior));
            PrecalentarCacheUsuarioSesion(usuario, usuario.Empresa);
            var token = GenerarTokenSesion(usuario);
            return ConstruirRespuestaLogin(usuario, usuario.Empresa, token);
        }

        public async Task RevocarAccesoRapidoAsync(PeticionRevocarAccesoRapidoDto peticion)
        {
            if (string.IsNullOrWhiteSpace(peticion.DispositivoId)
                || string.IsNullOrWhiteSpace(peticion.TokenAccesoRapido))
            {
                return;
            }

            var dispositivoNormalizado = NormalizarDispositivoId(peticion.DispositivoId);
            var tokenHash = CalcularHashSha256(peticion.TokenAccesoRapido.Trim());

            var registro = await _contexto.AccesosRapidosDispositivo
                .FirstOrDefaultAsync(a =>
                    a.TokenAccesoHash == tokenHash
                    && a.DispositivoId == dispositivoNormalizado
                    && !a.Revocado);

            if (registro is null)
            {
                return;
            }

            registro.Revocado = true;
            await _contexto.SaveChangesAsync();
        }

        public async Task<RespuestaLoginDto> RegistrarEmpresaAsync(PeticionRegistrarEmpresaDto peticion)
        {
            var datosValidados = ValidarDatosEmpresaYDuenio(
                peticion.NombreComercial,
                peticion.Ciudad,
                peticion.Ruc,
                peticion.TelefonoEmpresa,
                peticion.NombreCompletoDuenio,
                peticion.DocumentoIdentidadDuenio,
                peticion.TelefonoDuenio);

            var nombreUsuarioDuenio = peticion.NombreUsuarioDuenio?.Trim().ToLowerInvariant() ?? string.Empty;
            if (!RegexNombreUsuario.IsMatch(nombreUsuarioDuenio))
            {
                throw new InvalidOperationException("El nombre de usuario del dueño debe tener entre 3 y 40 caracteres (letras, números, punto o guion) sin espacios.");
            }

            if (string.IsNullOrWhiteSpace(peticion.ClaveDuenio) || peticion.ClaveDuenio.Length < 6)
            {
                throw new InvalidOperationException("La contraseña debe tener al menos 6 caracteres.");
            }

            return await CrearEmpresaYDuenioAsync(
                datosValidados,
                NormalizarOpcional(peticion.RazonSocial),
                NormalizarOpcional(peticion.Direccion),
                NormalizarOpcional(peticion.CorreoEmpresa),
                nombreUsuarioDuenio,
                peticion.ClaveDuenio,
                clerkUsuarioId: null,
                proveedorAutenticacion: "Local",
                fotoPerfilUrl: null);
        }

        public async Task<RespuestaSincronizarClerkDto> SincronizarSesionClerkAsync(
            PeticionSincronizarClerkDto peticion)
        {
            if (string.IsNullOrWhiteSpace(peticion.TokenClerk))
            {
                throw new UnauthorizedAccessException("No se recibió el token de sesión de Clerk.");
            }

            var principal = await ValidarTokenClerkAsync(peticion.TokenClerk.Trim());
            var clerkId = ObtenerValorClaim(principal, "sub", ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(clerkId))
            {
                throw new UnauthorizedAccessException("El token de Clerk no contiene el identificador del usuario.");
            }

            var emailVerificadoClaim = ObtenerValorClaim(principal, "email_verified");
            var correoCandidatoJwt = NormalizarCorreo(
                ObtenerValorClaim(principal, "email", ClaimTypes.Email, "primary_email_address"));
            var correoVerificadoJwt = !string.Equals(emailVerificadoClaim, "false", StringComparison.OrdinalIgnoreCase)
                && (string.Equals(emailVerificadoClaim, "true", StringComparison.OrdinalIgnoreCase)
                    || string.IsNullOrWhiteSpace(emailVerificadoClaim))
                ? correoCandidatoJwt
                : null;
            var nombreJwt = ObtenerValorClaim(principal, "name", "full_name", ClaimTypes.Name);
            var fotoJwt = NormalizarUrlFoto(ObtenerValorClaim(principal, "picture", "image_url"));

            // El JWT estándar de Clerk suele omitir el email salvo template personalizado.
            // Si falta correo verificado o nombre/foto en el token, consultamos Clerk Backend API (cacheada)
            // para identificar con certeza invitaciones pendientes y evitar crear empresas duplicadas.
            PerfilUsuarioClerkApi? perfilClerkApi = null;
            if (correoVerificadoJwt is null
                || !string.Equals(emailVerificadoClaim, "true", StringComparison.OrdinalIgnoreCase)
                || string.IsNullOrWhiteSpace(nombreJwt)
                || fotoJwt is null)
            {
                perfilClerkApi = await ConsultarPerfilUsuarioClerkApiAsync(clerkId);
            }

            if (!string.Equals(emailVerificadoClaim, "true", StringComparison.OrdinalIgnoreCase)
                && perfilClerkApi is not null)
            {
                // Si la API de Clerk está disponible y el claim email_verified no venía explícito en true,
                // se confía únicamente en los correos con verificación confirmada por Clerk API.
                correoVerificadoJwt = string.Equals(correoVerificadoJwt, perfilClerkApi.CorreoVerificado, StringComparison.OrdinalIgnoreCase)
                    ? correoVerificadoJwt
                    : null;
            }

            var correoVerificadoToken = correoVerificadoJwt ?? perfilClerkApi?.CorreoVerificado;
            var correoRespaldo = NormalizarCorreo(peticion.CorreoRespaldo);
            var correoEfectivo = correoVerificadoToken ?? correoRespaldo;

            var nombreDetectado = !string.IsNullOrWhiteSpace(nombreJwt)
                ? (nombreJwt.Length > 120 ? nombreJwt[..120] : nombreJwt)
                : !string.IsNullOrWhiteSpace(perfilClerkApi?.NombreCompleto)
                    ? perfilClerkApi.NombreCompleto
                    : ObtenerNombreDesdeClaims(principal, correoEfectivo);

            if (nombreDetectado == "Propietario de Coliseo" && !string.IsNullOrWhiteSpace(peticion.NombreCompletoDuenio))
            {
                nombreDetectado = peticion.NombreCompletoDuenio.Trim();
            }

            var fotoUrl = fotoJwt
                ?? NormalizarUrlFoto(perfilClerkApi?.FotoPerfilUrl)
                ?? NormalizarUrlFoto(peticion.FotoPerfilUrlRespaldo);

            var codigoColiseoNormalizado = peticion.CodigoColiseo?.Trim().ToUpperInvariant();

            // 0. Verificar si la cuenta Clerk autenticada corresponde al Propietario de la Plataforma
            var propietarioPlataforma = await ResolverPropietarioPlataformaPorClerkAsync(
                clerkId,
                correoVerificadoToken,
                nombreDetectado,
                fotoUrl);

            if (propietarioPlataforma is not null)
            {
                if (!propietarioPlataforma.Activo)
                {
                    throw new InvalidOperationException("La cuenta de propietario de plataforma se encuentra inactiva.");
                }

                var dispProp = NormalizarDispositivoId(peticion.DispositivoId);
                var etiqProp = NormalizarEtiquetaDispositivo(peticion.EtiquetaDispositivo);
                var ahoraPropUtc = DateTimeOffset.UtcNow;
                ValidarDispositivoUnicoPropietario(propietarioPlataforma, dispProp, ahoraPropUtc);
                var versionPropAnt = propietarioPlataforma.VersionSesion;
                propietarioPlataforma.VersionSesion = Math.Max(1, propietarioPlataforma.VersionSesion) + 1;
                propietarioPlataforma.DispositivoSesionActivaId = dispProp;
                propietarioPlataforma.EtiquetaDispositivoActivo = etiqProp;
                propietarioPlataforma.UltimaActividadSesionUtc = ahoraPropUtc;
                propietarioPlataforma.UltimoAcceso = ahoraPropUtc;
                await _contexto.SaveChangesAsync();

                _memoria.Remove(ObtenerClaveCachePropietario(propietarioPlataforma.Id, propietarioPlataforma.NombreUsuario, versionPropAnt));
                PrecalentarCachePropietarioSesion(propietarioPlataforma);
                var tokenPropietario = GenerarTokenSesionPropietario(propietarioPlataforma);
                return new RespuestaSincronizarClerkDto
                {
                    RequiereCompletarEmpresa = false,
                    EsUsuarioNuevo = false,
                    ClerkUsuarioId = clerkId,
                    CorreoDetectado = propietarioPlataforma.CorreoElectronico ?? correoEfectivo,
                    NombreDetectado = propietarioPlataforma.NombreCompleto,
                    FotoPerfilUrl = propietarioPlataforma.FotoPerfilUrl,
                    Sesion = ConstruirRespuestaLoginPropietario(propietarioPlataforma, tokenPropietario)
                };
            }

            UsuarioSistema? usuarioExistente = null;
            InvitacionPersonal? invitacionPendienteParaAceptar = null;

            // 1. Si llega un token explícito desde /aceptar-invitacion, vinculamos exactamente esa invitación.
            if (!string.IsNullOrWhiteSpace(peticion.TokenInvitacion))
            {
                var invitacionToken = await BuscarInvitacionPorTokenAsync(peticion.TokenInvitacion.Trim());
                if (invitacionToken is null || invitacionToken.UsuarioSistema is null || invitacionToken.Empresa is null)
                {
                    throw new InvalidOperationException("El enlace de invitación no es válido o ya fue utilizado.");
                }

                if (invitacionToken.FechaExpiracion <= DateTimeOffset.UtcNow)
                {
                    invitacionToken.Estado = EstadoInvitacion.Expirada.ToString();
                    await _contexto.SaveChangesAsync();
                    throw new InvalidOperationException("Este enlace de invitación ha expirado. Solicita al administrador un nuevo reenvío.");
                }

                var otroUsuarioConMismoClerk = await _contexto.UsuariosSistema
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(u => u.ClerkUsuarioId == clerkId && u.Id != invitacionToken.UsuarioSistemaId);

                if (otroUsuarioConMismoClerk is not null)
                {
                    throw new InvalidOperationException(
                        "Esta cuenta de Google / Clerk ya está vinculada a otro usuario del sistema. Cierra sesión en Google e intenta con la cuenta del trabajador invitado.");
                }

                usuarioExistente = invitacionToken.UsuarioSistema;
                usuarioExistente.Empresa = invitacionToken.Empresa;
                invitacionPendienteParaAceptar = invitacionToken;
            }

            // 2. Búsqueda rápida por ClerkUsuarioId ya vinculado previamente.
            if (usuarioExistente is null)
            {
                usuarioExistente = await _contexto.UsuariosSistema
                    .IgnoreQueryFilters()
                    .Include(u => u.Empresa)
                    .FirstOrDefaultAsync(u => u.ClerkUsuarioId == clerkId);
            }

            // 3. Si es primer ingreso con Google de un trabajador invitado o cuenta previa,
            // vinculamos solo usando un correo verificado por Clerk (JWT o Clerk Backend API).
            if (usuarioExistente is null && correoVerificadoToken is not null)
            {
                var ahoraCheck = DateTimeOffset.UtcNow;
                var consultaInvitaciones = _contexto.InvitacionesPersonal
                    .IgnoreQueryFilters()
                    .Include(i => i.UsuarioSistema)
                    .Include(i => i.Empresa)
                    .Where(i =>
                        (i.Estado == EstadoInvitacion.Pendiente.ToString() || i.Estado == EstadoInvitacion.Enviada.ToString())
                        && i.FechaExpiracion > ahoraCheck
                        && i.CorreoDestino.ToLower() == correoVerificadoToken);

                if (!string.IsNullOrWhiteSpace(codigoColiseoNormalizado))
                {
                    consultaInvitaciones = consultaInvitaciones.Where(
                        i => i.Empresa != null && i.Empresa.CodigoAcceso == codigoColiseoNormalizado);
                }

                invitacionPendienteParaAceptar = await consultaInvitaciones
                    .OrderByDescending(i => i.Id)
                    .FirstOrDefaultAsync();

                if (invitacionPendienteParaAceptar?.UsuarioSistema is not null && invitacionPendienteParaAceptar.Empresa is not null)
                {
                    usuarioExistente = invitacionPendienteParaAceptar.UsuarioSistema;
                    usuarioExistente.Empresa = invitacionPendienteParaAceptar.Empresa;
                }
                else
                {
                    var consultaCorreo = _contexto.UsuariosSistema
                        .IgnoreQueryFilters()
                        .Include(u => u.Empresa)
                        .Where(u =>
                            u.ClerkUsuarioId == null
                            && u.CorreoElectronico != null
                            && u.CorreoElectronico.ToLower() == correoVerificadoToken);

                    if (!string.IsNullOrWhiteSpace(codigoColiseoNormalizado))
                    {
                        consultaCorreo = consultaCorreo.Where(
                            u => u.Empresa != null && u.Empresa.CodigoAcceso == codigoColiseoNormalizado);
                    }

                    usuarioExistente = await consultaCorreo
                        .OrderBy(u => u.Rol == RolUsuario.Duenio ? 0 : 1)
                        .ThenBy(u => u.Id)
                        .FirstOrDefaultAsync();
                }
            }

            if (usuarioExistente is not null)
            {
                var empresaSesionExistente = usuarioExistente.Empresa
                    ?? await _contexto.EmpresasColiseo
                        .IgnoreQueryFilters()
                        .FirstOrDefaultAsync(e => e.Id == usuarioExistente.EmpresaId)
                    ?? throw new InvalidOperationException("No se encontró la empresa asociada a esta cuenta.");
                usuarioExistente.Empresa = empresaSesionExistente;

                if (usuarioExistente.SuspendidoPorPlataforma)
                {
                    var contactoSoporte = await ObtenerContactoSoporteAsync();
                    throw new CuentaSuspendidaPlataformaException(
                        usuarioExistente.MotivoSuspensionPlataforma,
                        contactoSoporte.TelefonoWhatsapp,
                        contactoSoporte.CorreoSoporte);
                }

                if (!usuarioExistente.Activo)
                {
                    throw new InvalidOperationException("Tu cuenta se encuentra desactivada. Contacta al administrador de tu coliseo.");
                }

                var esUsuarioComunSinColiseo = usuarioExistente.Rol == RolUsuario.UsuarioComun && usuarioExistente.EmpresaId == 0;
                if (!esUsuarioComunSinColiseo && (usuarioExistente.Empresa is null || !usuarioExistente.Empresa.Activa))
                {
                    throw new InvalidOperationException("El coliseo asociado a esta cuenta se encuentra inactivo.");
                }

                if (usuarioExistente.Rol == RolUsuario.SecretarioActa)
                {
                    throw new InvalidOperationException("Este rol no tiene acceso interactivo a la plataforma.");
                }

                if (usuarioExistente.ClerkUsuarioId is not null
                    && !string.Equals(usuarioExistente.ClerkUsuarioId, clerkId, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("Esta cuenta ya se encuentra vinculada a otro acceso de Google / Clerk.");
                }

                if (usuarioExistente.ClerkUsuarioId is null)
                {
                    usuarioExistente.ClerkUsuarioId = clerkId;
                }
                if (fotoUrl is not null && !string.Equals(usuarioExistente.FotoPerfilUrl, fotoUrl, StringComparison.Ordinal))
                {
                    usuarioExistente.FotoPerfilUrl = fotoUrl;
                }
                if (string.IsNullOrWhiteSpace(usuarioExistente.CorreoElectronico) && correoEfectivo is not null)
                {
                    usuarioExistente.CorreoElectronico = correoEfectivo;
                }
                if (!string.Equals(usuarioExistente.ProveedorAutenticacion, "Clerk", StringComparison.OrdinalIgnoreCase))
                {
                    usuarioExistente.ProveedorAutenticacion = "Clerk";
                }

                var ahoraUtc = DateTime.UtcNow;
                var ahoraOffsetUtc = new DateTimeOffset(ahoraUtc, TimeSpan.Zero);
                usuarioExistente.UltimoAcceso = ahoraUtc;

                if (invitacionPendienteParaAceptar is not null)
                {
                    invitacionPendienteParaAceptar.Estado = EstadoInvitacion.Aceptada.ToString();
                    invitacionPendienteParaAceptar.FechaAceptacion = ahoraOffsetUtc;
                }
                else if (usuarioExistente.Rol != RolUsuario.Duenio)
                {
                    var invitacionesAbiertas = await _contexto.InvitacionesPersonal
                        .IgnoreQueryFilters()
                        .Where(i =>
                            i.EmpresaId == usuarioExistente.EmpresaId
                            && i.UsuarioSistemaId == usuarioExistente.Id
                            && (i.Estado == EstadoInvitacion.Pendiente.ToString() || i.Estado == EstadoInvitacion.Enviada.ToString()))
                        .OrderByDescending(i => i.Id)
                        .ToListAsync();

                    if (invitacionesAbiertas.Count > 0)
                    {
                        invitacionPendienteParaAceptar = invitacionesAbiertas[0];
                        foreach (var inv in invitacionesAbiertas)
                        {
                            inv.Estado = EstadoInvitacion.Aceptada.ToString();
                            inv.FechaAceptacion = ahoraOffsetUtc;
                        }
                    }
                }

                if (usuarioExistente.Rol == RolUsuario.Duenio)
                {
                    await AsegurarYSincronizarDuenioEmpresaAsync(usuarioExistente, ahoraOffsetUtc);
                }
                else if (usuarioExistente.Rol != RolUsuario.UsuarioComun)
                {
                    await AsegurarYSincronizarPersonalEventoAsync(
                        usuarioExistente,
                        invitacionPendienteParaAceptar,
                        ahoraOffsetUtc,
                        vinculadoPorClerk: true);
                }

                var dispExistente = NormalizarDispositivoId(peticion.DispositivoId);
                var etiqExistente = NormalizarEtiquetaDispositivo(peticion.EtiquetaDispositivo);
                ValidarDispositivoUnicoUsuario(usuarioExistente, dispExistente, ahoraOffsetUtc);
                var versionExistenteAnt = usuarioExistente.VersionSesion;
                usuarioExistente.VersionSesion = Math.Max(1, usuarioExistente.VersionSesion) + 1;
                usuarioExistente.DispositivoSesionActivaId = dispExistente;
                usuarioExistente.EtiquetaDispositivoActivo = etiqExistente;
                usuarioExistente.UltimaActividadSesionUtc = ahoraOffsetUtc;

                await _contexto.SaveChangesAsync();

                _memoria.Remove(ObtenerClaveCacheUsuario(usuarioExistente.EmpresaId, usuarioExistente.Id, usuarioExistente.NombreUsuario, versionExistenteAnt));
                PrecalentarCacheUsuarioSesion(usuarioExistente, empresaSesionExistente);

                var tokenSesion = GenerarTokenSesion(usuarioExistente);
                return new RespuestaSincronizarClerkDto
                {
                    RequiereCompletarEmpresa = false,
                    EsUsuarioNuevo = false,
                    ClerkUsuarioId = clerkId,
                    CorreoDetectado = usuarioExistente.CorreoElectronico ?? correoEfectivo,
                    NombreDetectado = usuarioExistente.NombreCompleto,
                    FotoPerfilUrl = usuarioExistente.FotoPerfilUrl,
                    Sesion = ConstruirRespuestaLogin(usuarioExistente, empresaSesionExistente, tokenSesion)
                };
            }

            // Primer acceso con Clerk sin invitación: registrar como Usuario común pendiente de asignación por el Dueño de la plataforma.
            var nombreCompletoFinal = string.IsNullOrWhiteSpace(peticion.NombreCompletoDuenio)
                ? nombreDetectado
                : peticion.NombreCompletoDuenio.Trim();

            var nombreUsuarioGenerado = GenerarNombreUsuarioClerk(correoEfectivo, nombreCompletoFinal, clerkId);
            var claveInternaAleatoria = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
            CrearHashClave(claveInternaAleatoria, out var claveHashComun, out var claveSaltComun);

            var ahoraComunUtc = DateTime.UtcNow;
            var ahoraComunOffset = new DateTimeOffset(ahoraComunUtc, TimeSpan.Zero);
            var dispNuevo = !string.IsNullOrWhiteSpace(peticion.DispositivoId)
                ? NormalizarDispositivoId(peticion.DispositivoId)
                : null;
            var etiqNuevo = !string.IsNullOrWhiteSpace(dispNuevo)
                ? NormalizarEtiquetaDispositivo(peticion.EtiquetaDispositivo)
                : null;

            var nuevoUsuarioComun = new UsuarioSistema
            {
                EmpresaId = 0,
                NombreUsuario = nombreUsuarioGenerado,
                NombreCompleto = string.IsNullOrWhiteSpace(nombreCompletoFinal) ? "Usuario registrado" : nombreCompletoFinal,
                CorreoElectronico = correoEfectivo,
                ClerkUsuarioId = clerkId,
                ProveedorAutenticacion = "Clerk",
                FotoPerfilUrl = fotoUrl,
                ClaveHash = claveHashComun,
                ClaveSalt = claveSaltComun,
                Rol = RolUsuario.UsuarioComun,
                Activo = true,
                QuiereSerDuenio = false,
                VersionSesion = 1,
                DispositivoSesionActivaId = dispNuevo,
                EtiquetaDispositivoActivo = etiqNuevo,
                UltimaActividadSesionUtc = ahoraComunOffset,
                FechaCreacion = ahoraComunUtc,
                UltimoAcceso = ahoraComunUtc
            };

            try
            {
                _contexto.UsuariosSistema.Add(nuevoUsuarioComun);
                await _contexto.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                _contexto.ChangeTracker.Clear();
                var yaCreado = await _contexto.UsuariosSistema
                    .IgnoreQueryFilters()
                    .Include(u => u.Empresa)
                    .FirstOrDefaultAsync(u => u.ClerkUsuarioId == clerkId);

                if (yaCreado is null)
                {
                    throw;
                }

                if (yaCreado.Rol == RolUsuario.Duenio)
                {
                    await AsegurarYSincronizarDuenioEmpresaAsync(yaCreado, DateTimeOffset.UtcNow);
                    await _contexto.SaveChangesAsync();
                }

                var empresaYaCreada = yaCreado.Empresa
                    ?? await _contexto.EmpresasColiseo
                        .IgnoreQueryFilters()
                        .FirstOrDefaultAsync(e => e.Id == yaCreado.EmpresaId)
                    ?? throw new InvalidOperationException("No se encontró la empresa asociada a esta cuenta.");
                yaCreado.Empresa = empresaYaCreada;
                PrecalentarCacheUsuarioSesion(yaCreado, empresaYaCreada);
                var tokenExistente = GenerarTokenSesion(yaCreado);
                return new RespuestaSincronizarClerkDto
                {
                    RequiereCompletarEmpresa = false,
                    EsUsuarioNuevo = false,
                    ClerkUsuarioId = clerkId,
                    CorreoDetectado = yaCreado.CorreoElectronico ?? correoEfectivo,
                    NombreDetectado = yaCreado.NombreCompleto,
                    FotoPerfilUrl = yaCreado.FotoPerfilUrl,
                    Sesion = ConstruirRespuestaLogin(yaCreado, empresaYaCreada, tokenExistente)
                };
            }

            var empresaPlaceholder = await _contexto.EmpresasColiseo
                .IgnoreQueryFilters()
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == 0)
                ?? throw new InvalidOperationException("No se encontró la empresa base para registrar la cuenta.");
            PrecalentarCacheUsuarioSesion(nuevoUsuarioComun, empresaPlaceholder);
            var tokenNuevoComun = GenerarTokenSesion(nuevoUsuarioComun);
            var sesionCreada = ConstruirRespuestaLogin(nuevoUsuarioComun, empresaPlaceholder, tokenNuevoComun);

            return new RespuestaSincronizarClerkDto
            {
                RequiereCompletarEmpresa = false,
                EsUsuarioNuevo = true,
                ClerkUsuarioId = clerkId,
                CorreoDetectado = correoEfectivo,
                NombreDetectado = sesionCreada.NombreCompleto,
                FotoPerfilUrl = sesionCreada.FotoPerfilUrl,
                Sesion = sesionCreada
            };
        }

        public async Task<UsuarioSistema?> ValidarTokenAsync(string token)
        {
            const string prefijoToken = "v1.";
            if (!token.StartsWith(prefijoToken, StringComparison.Ordinal))
            {
                return null;
            }

            DatosTokenSesion? datosToken;
            try
            {
                datosToken = JsonSerializer.Deserialize<DatosTokenSesion>(
                    _protectorToken.Unprotect(token[prefijoToken.Length..]));
            }
            catch (CryptographicException)
            {
                return null;
            }
            catch (JsonException)
            {
                return null;
            }

            if (datosToken is null
                || datosToken.UsuarioId <= 0
                || datosToken.ExpiraUnix <= DateTimeOffset.UtcNow.ToUnixTimeSeconds())
            {
                return null;
            }

            // Validación de sesión del Propietario de la Plataforma (exclusiva cuando EsPropietarioPlataforma == true)
            if (datosToken.EsPropietarioPlataforma)
            {
                var versionPropietario = datosToken.VersionSesion > 0 ? datosToken.VersionSesion : 1;
                var claveCachePropietario = ObtenerClaveCachePropietario(
                    datosToken.UsuarioId,
                    datosToken.NombreUsuario,
                    versionPropietario);
                if (_memoria.TryGetValue(claveCachePropietario, out UsuarioSistema? propietarioCache)
                    && propietarioCache is not null
                    && propietarioCache.Activo
                    && (datosToken.VersionSesion <= 0 || propietarioCache.VersionSesion == datosToken.VersionSesion)
                    && (string.IsNullOrWhiteSpace(datosToken.DispositivoId)
                        || string.Equals(propietarioCache.DispositivoSesionActivaId, datosToken.DispositivoId, StringComparison.Ordinal)))
                {
                    return propietarioCache;
                }

                var propietario = await _contexto.PropietariosPlataforma
                    .AsNoTracking()
                    .FirstOrDefaultAsync(p =>
                        p.Id == datosToken.UsuarioId
                        && p.NombreUsuario == datosToken.NombreUsuario
                        && p.Activo);

                if (propietario is null
                    || (datosToken.VersionSesion > 0 && propietario.VersionSesion != datosToken.VersionSesion)
                    || (!string.IsNullOrWhiteSpace(datosToken.DispositivoId)
                        && !string.Equals(propietario.DispositivoSesionActivaId, datosToken.DispositivoId, StringComparison.Ordinal)))
                {
                    return null;
                }

                var virtualPropietario = ConstruirUsuarioVirtualPropietario(propietario);
                _memoria.Set(
                    ObtenerClaveCachePropietario(propietario.Id, propietario.NombreUsuario, propietario.VersionSesion),
                    virtualPropietario,
                    TimeSpan.FromSeconds(60));
                return virtualPropietario;
            }

            if (datosToken.EmpresaId < 0)
            {
                return null;
            }

            var versionUsuario = datosToken.VersionSesion > 0 ? datosToken.VersionSesion : 1;
            var claveCache = ObtenerClaveCacheUsuario(
                datosToken.EmpresaId,
                datosToken.UsuarioId,
                datosToken.NombreUsuario,
                versionUsuario);
            if (_memoria.TryGetValue(claveCache, out UsuarioSistema? usuarioEnCache)
                && usuarioEnCache is not null
                && usuarioEnCache.Activo
                && !usuarioEnCache.SuspendidoPorPlataforma
                && (datosToken.VersionSesion <= 0 || usuarioEnCache.VersionSesion == datosToken.VersionSesion)
                && (string.IsNullOrWhiteSpace(datosToken.DispositivoId)
                    || string.Equals(usuarioEnCache.DispositivoSesionActivaId, datosToken.DispositivoId, StringComparison.Ordinal)))
            {
                return usuarioEnCache;
            }

            var usuario = await _contexto.UsuariosSistema
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(usuario =>
                    usuario.Id == datosToken.UsuarioId
                    && usuario.EmpresaId == datosToken.EmpresaId
                    && usuario.NombreUsuario == datosToken.NombreUsuario
                    && usuario.Activo
                    && !usuario.SuspendidoPorPlataforma
                    && (datosToken.VersionSesion <= 0 || usuario.VersionSesion == datosToken.VersionSesion)
                    && (string.IsNullOrWhiteSpace(datosToken.DispositivoId)
                        || usuario.DispositivoSesionActivaId == datosToken.DispositivoId)
                    && ((usuario.Rol == RolUsuario.UsuarioComun && usuario.EmpresaId == 0)
                        || (usuario.Empresa != null && usuario.Empresa.Activa)))
                .Select(usuario => new UsuarioSistema
                {
                    Id = usuario.Id,
                    EmpresaId = usuario.EmpresaId,
                    NombreUsuario = usuario.NombreUsuario,
                    NombreCompleto = usuario.NombreCompleto,
                    DocumentoIdentidad = usuario.DocumentoIdentidad,
                    Telefono = usuario.Telefono,
                    CorreoElectronico = usuario.CorreoElectronico,
                    ClerkUsuarioId = usuario.ClerkUsuarioId,
                    ProveedorAutenticacion = usuario.ProveedorAutenticacion,
                    FotoPerfilUrl = usuario.FotoPerfilUrl,
                    Rol = usuario.Rol,
                    Activo = usuario.Activo,
                    SuspendidoPorPlataforma = usuario.SuspendidoPorPlataforma,
                    VersionSesion = usuario.VersionSesion,
                    DispositivoSesionActivaId = usuario.DispositivoSesionActivaId,
                    NombreEmpresa = usuario.Empresa != null ? usuario.Empresa.NombreComercial : "Sin coliseo asignado",
                    CodigoAccesoEmpresa = usuario.Empresa != null ? usuario.Empresa.CodigoAcceso : string.Empty
                })
                .FirstOrDefaultAsync();

            if (usuario is not null)
            {
                _memoria.Set(
                    ObtenerClaveCacheUsuario(usuario.EmpresaId, usuario.Id, usuario.NombreUsuario, usuario.VersionSesion),
                    usuario,
                    TimeSpan.FromSeconds(60));
            }

            return usuario;
        }

        public async Task<RespuestaCrearUsuarioConInvitacionDto> CrearUsuarioAsync(
            int empresaId,
            int usuarioIdActual,
            PeticionCrearUsuarioDto peticion)
        {
            if (!JerarquiaRoles.EsRolSubordinadoValido(peticion.Rol))
            {
                throw new InvalidOperationException("Solo se pueden asignar los 7 roles subordinados de la empresa.");
            }

            var nombreUsuario = peticion.NombreUsuario?.Trim().ToLowerInvariant() ?? string.Empty;
            if (!RegexNombreUsuario.IsMatch(nombreUsuario))
            {
                throw new InvalidOperationException("El nombre de usuario debe tener entre 3 y 40 caracteres válidos sin espacios.");
            }

            var nombreCompleto = peticion.NombreCompleto?.Trim() ?? string.Empty;
            if (nombreCompleto.Length < 2 || nombreCompleto.Length > 120)
            {
                throw new InvalidOperationException("El nombre completo es obligatorio (máximo 120 caracteres).");
            }

            EventoGallera? eventoAsignado = null;
            if (peticion.EventoId.HasValue)
            {
                eventoAsignado = await _contexto.EventosGallera
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(e => e.Id == peticion.EventoId.Value && e.EmpresaId == empresaId);

                if (eventoAsignado is null)
                {
                    throw new InvalidOperationException("El evento seleccionado no existe o no pertenece a tu empresa.");
                }
            }

            string claveParaGuardar;
            if (peticion.EnviarInvitacionCorreo)
            {
                if (string.IsNullOrWhiteSpace(peticion.CorreoElectronico) || !peticion.CorreoElectronico.Contains('@'))
                {
                    throw new InvalidOperationException("Debe ingresar un correo electrónico válido para enviar la invitación.");
                }

                claveParaGuardar = string.IsNullOrWhiteSpace(peticion.Clave) || peticion.Clave.Length < 6
                    ? Convert.ToHexString(RandomNumberGenerator.GetBytes(16))
                    : peticion.Clave;
            }
            else
            {
                if (string.IsNullOrWhiteSpace(peticion.Clave) || peticion.Clave.Length < 6)
                {
                    throw new InvalidOperationException("La contraseña debe tener al menos 6 caracteres.");
                }
                claveParaGuardar = peticion.Clave;
            }

            ValidarContactoUsuario(peticion.DocumentoIdentidad, peticion.Telefono, out var docLimpio, out var telLimpio);

            var existente = await _contexto.UsuariosSistema
                .IgnoreQueryFilters()
                .AnyAsync(u => u.EmpresaId == empresaId && u.NombreUsuario.ToLower() == nombreUsuario);

            if (existente)
            {
                throw new InvalidOperationException("Ya existe un trabajador con ese nombre de usuario en tu empresa.");
            }

            CrearHashClave(claveParaGuardar, out var claveHash, out var claveSalt);

            var correoNormalizado = NormalizarCorreo(peticion.CorreoElectronico);
            var ahoraUtc = DateTime.UtcNow;
            var ahoraOffsetUtc = new DateTimeOffset(ahoraUtc, TimeSpan.Zero);

            var nuevoUsuario = new UsuarioSistema
            {
                EmpresaId = empresaId,
                NombreUsuario = nombreUsuario,
                NombreCompleto = nombreCompleto,
                DocumentoIdentidad = docLimpio,
                Telefono = telLimpio,
                CorreoElectronico = correoNormalizado,
                ClaveHash = claveHash,
                ClaveSalt = claveSalt,
                Rol = peticion.Rol,
                Activo = true,
                FechaCreacion = ahoraUtc
            };

            _contexto.UsuariosSistema.Add(nuevoUsuario);
            try
            {
                await _contexto.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException pgEx && pgEx.SqlState == "23505")
            {
                throw new InvalidOperationException("Ya existe un trabajador con ese nombre de usuario en tu empresa.");
            }

            var proveedorActivo = _servicioCorreo.ObtenerProveedorActivo();
            var origenRegistro = peticion.EnviarInvitacionCorreo
                ? (string.Equals(proveedorActivo, "Clerk", StringComparison.OrdinalIgnoreCase)
                    ? OrigenesPersonalEvento.InvitacionClerk
                    : OrigenesPersonalEvento.InvitacionCorreo)
                : OrigenesPersonalEvento.Manual;

            if (!peticion.EnviarInvitacionCorreo)
            {
                var personalManual = new PersonalEvento
                {
                    EmpresaId = empresaId,
                    EventoId = eventoAsignado?.Id,
                    UsuarioSistemaId = nuevoUsuario.Id,
                    InvitacionPersonalId = null,
                    OrigenRegistro = origenRegistro,
                    Rol = nuevoUsuario.Rol,
                    NombreUsuario = nuevoUsuario.NombreUsuario,
                    NombreCompleto = nuevoUsuario.NombreCompleto,
                    CorreoElectronico = nuevoUsuario.CorreoElectronico,
                    DocumentoIdentidad = nuevoUsuario.DocumentoIdentidad,
                    Telefono = nuevoUsuario.Telefono,
                    ClerkUsuarioId = null,
                    ProveedorAutenticacion = "Local",
                    Activo = true,
                    RegistradoPorUsuarioId = usuarioIdActual,
                    FechaRegistro = ahoraOffsetUtc
                };

                _contexto.PersonalEvento.Add(personalManual);
                await _contexto.SaveChangesAsync();

                var dtoManual = MapearUsuarioDto(nuevoUsuario);
                dtoManual.EventoId = personalManual.EventoId;
                dtoManual.NombreEvento = eventoAsignado?.Nombre;
                dtoManual.OrigenRegistro = personalManual.OrigenRegistro;

                return new RespuestaCrearUsuarioConInvitacionDto
                {
                    Usuario = dtoManual,
                    InvitacionEnviada = false,
                    ErrorCorreo = null
                };
            }

            var bytesToken = RandomNumberGenerator.GetBytes(32);
            var tokenPlano = Convert.ToBase64String(bytesToken).Replace("+", "-").Replace("/", "_").TrimEnd('=');
            CrearHashClave(tokenPlano, out var tokenHash, out var tokenSalt);

            var invitacion = new InvitacionPersonal
            {
                EmpresaId = empresaId,
                EventoId = eventoAsignado?.Id,
                UsuarioSistemaId = nuevoUsuario.Id,
                CorreoDestino = nuevoUsuario.CorreoElectronico!,
                TokenHash = tokenHash,
                TokenSalt = tokenSalt,
                TokenIndiceSha256 = CalcularHashSha256(tokenPlano),
                Estado = EstadoInvitacion.Pendiente.ToString(),
                IntentosEnvio = 1,
                FechaCreacion = ahoraOffsetUtc,
                FechaExpiracion = ahoraOffsetUtc.AddHours(48),
                EnviadoPorUsuarioId = usuarioIdActual
            };

            _contexto.InvitacionesPersonal.Add(invitacion);
            await _contexto.SaveChangesAsync();

            var personalInvitado = new PersonalEvento
            {
                EmpresaId = empresaId,
                EventoId = eventoAsignado?.Id,
                UsuarioSistemaId = nuevoUsuario.Id,
                InvitacionPersonalId = invitacion.Id,
                OrigenRegistro = origenRegistro,
                Rol = nuevoUsuario.Rol,
                NombreUsuario = nuevoUsuario.NombreUsuario,
                NombreCompleto = nuevoUsuario.NombreCompleto,
                CorreoElectronico = nuevoUsuario.CorreoElectronico,
                DocumentoIdentidad = nuevoUsuario.DocumentoIdentidad,
                Telefono = nuevoUsuario.Telefono,
                ClerkUsuarioId = null,
                ProveedorAutenticacion = "Local",
                Activo = true,
                RegistradoPorUsuarioId = usuarioIdActual,
                FechaRegistro = ahoraOffsetUtc
            };

            _contexto.PersonalEvento.Add(personalInvitado);
            await _contexto.SaveChangesAsync();

            var empresa = await _contexto.EmpresasColiseo
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == empresaId);

            var urlBaseFrontend = _configuracion["Aplicacion:UrlFrontend"] ?? "http://localhost:3000";
            var urlActivacion = $"{urlBaseFrontend.TrimEnd('/')}/aceptar-invitacion?token={tokenPlano}";
            var nombreColiseo = empresa?.NombreComercial ?? "Coliseo Gallero";
            var codigoColiseo = empresa?.CodigoAcceso ?? "COL-GENERAL";
            var etiquetaRol = JerarquiaRoles.ObtenerEtiquetaRol(nuevoUsuario.Rol);

            bool envioExitoso = false;
            string? errorEnvio = null;

            try
            {
                var resultadoEnvio = await _servicioCorreo.EnviarInvitacionDetalladaAsync(
                    nuevoUsuario.CorreoElectronico!,
                    nuevoUsuario.NombreCompleto,
                    nombreColiseo,
                    codigoColiseo,
                    etiquetaRol,
                    nuevoUsuario.NombreUsuario,
                    urlActivacion,
                    invitacion.FechaExpiracion,
                    eventoAsignado?.Nombre);

                envioExitoso = resultadoEnvio.Exitoso;
                if (envioExitoso)
                {
                    invitacion.Estado = EstadoInvitacion.Enviada.ToString();
                    invitacion.FechaEnvio = DateTimeOffset.UtcNow;
                }
                else
                {
                    invitacion.Estado = EstadoInvitacion.Fallida.ToString();
                    invitacion.UltimoErrorEnvio = resultadoEnvio.ErrorDetalle
                        ?? "El proveedor de correo no pudo entregar el mensaje.";
                    errorEnvio = string.IsNullOrWhiteSpace(resultadoEnvio.ErrorDetalle)
                        ? "El usuario se creó, pero no se pudo enviar el correo de invitación. Puedes reenviarlo desde la lista de personal."
                        : $"El usuario se creó, pero falló el envío: {resultadoEnvio.ErrorDetalle}";
                }
            }
            catch (Exception ex)
            {
                invitacion.Estado = EstadoInvitacion.Fallida.ToString();
                invitacion.UltimoErrorEnvio = ex.Message;
                errorEnvio = "El usuario se creó, pero ocurrió un error al despachar el correo de invitación.";
            }

            await _contexto.SaveChangesAsync();

            var usuarioDto = MapearUsuarioDto(nuevoUsuario);
            usuarioDto.EventoId = personalInvitado.EventoId;
            usuarioDto.NombreEvento = eventoAsignado?.Nombre;
            usuarioDto.OrigenRegistro = personalInvitado.OrigenRegistro;
            usuarioDto.EstadoInvitacion = invitacion.Estado;
            usuarioDto.FechaUltimoEnvioInvitacion = invitacion.FechaEnvio ?? invitacion.FechaCreacion;
            usuarioDto.InvitacionPendiente = invitacion.Estado == EstadoInvitacion.Enviada.ToString() ||
                                             invitacion.Estado == EstadoInvitacion.Pendiente.ToString();

            return new RespuestaCrearUsuarioConInvitacionDto
            {
                Usuario = usuarioDto,
                InvitacionEnviada = envioExitoso,
                ErrorCorreo = errorEnvio
            };
        }

        public async Task<UsuarioDto?> ActualizarUsuarioAsync(
            int empresaId,
            int usuarioIdActual,
            int id,
            PeticionActualizarUsuarioDto peticion)
        {
            var usuario = await _contexto.UsuariosSistema
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(u => u.Id == id && u.EmpresaId == empresaId);

            if (usuario is null)
            {
                return null;
            }

            if (usuario.Id == usuarioIdActual || usuario.Rol == RolUsuario.Duenio)
            {
                throw new InvalidOperationException("La cuenta del Dueño no puede ser modificada ni reasignada desde el listado de personal.");
            }

            if (!JerarquiaRoles.EsRolSubordinadoValido(peticion.Rol))
            {
                throw new InvalidOperationException("El rol seleccionado no corresponde a un puesto válido.");
            }

            var nombreCompleto = peticion.NombreCompleto?.Trim() ?? string.Empty;
            if (nombreCompleto.Length < 2 || nombreCompleto.Length > 120)
            {
                throw new InvalidOperationException("El nombre completo es obligatorio (máximo 120 caracteres).");
            }

            EventoGallera? eventoAsignado = null;
            if (peticion.EventoId.HasValue)
            {
                eventoAsignado = await _contexto.EventosGallera
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(e => e.Id == peticion.EventoId.Value && e.EmpresaId == empresaId);

                if (eventoAsignado is null)
                {
                    throw new InvalidOperationException("El evento seleccionado no existe o no pertenece a tu empresa.");
                }
            }

            ValidarContactoUsuario(peticion.DocumentoIdentidad, peticion.Telefono, out var docLimpio, out var telLimpio);

            usuario.NombreCompleto = nombreCompleto;
            usuario.Rol = peticion.Rol;
            usuario.DocumentoIdentidad = docLimpio;
            usuario.Telefono = telLimpio;
            usuario.CorreoElectronico = NormalizarCorreo(peticion.CorreoElectronico);

            var personal = await _contexto.PersonalEvento
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(p => p.UsuarioSistemaId == usuario.Id && p.EmpresaId == empresaId);

            if (personal is null)
            {
                personal = new PersonalEvento
                {
                    EmpresaId = empresaId,
                    EventoId = eventoAsignado?.Id,
                    UsuarioSistemaId = usuario.Id,
                    OrigenRegistro = string.Equals(usuario.ProveedorAutenticacion, "Clerk", StringComparison.OrdinalIgnoreCase)
                        ? OrigenesPersonalEvento.InvitacionClerk
                        : OrigenesPersonalEvento.Manual,
                    Rol = usuario.Rol,
                    NombreUsuario = usuario.NombreUsuario,
                    NombreCompleto = usuario.NombreCompleto,
                    CorreoElectronico = usuario.CorreoElectronico,
                    DocumentoIdentidad = usuario.DocumentoIdentidad,
                    Telefono = usuario.Telefono,
                    ClerkUsuarioId = usuario.ClerkUsuarioId,
                    ProveedorAutenticacion = usuario.ProveedorAutenticacion,
                    FotoPerfilUrl = usuario.FotoPerfilUrl,
                    Activo = usuario.Activo,
                    RegistradoPorUsuarioId = usuarioIdActual,
                    FechaRegistro = new DateTimeOffset(DateTime.SpecifyKind(usuario.FechaCreacion, DateTimeKind.Utc))
                };
                _contexto.PersonalEvento.Add(personal);
            }
            else
            {
                personal.EventoId = peticion.EventoId;
                personal.NombreCompleto = usuario.NombreCompleto;
                personal.Rol = usuario.Rol;
                personal.DocumentoIdentidad = usuario.DocumentoIdentidad;
                personal.Telefono = usuario.Telefono;
                personal.CorreoElectronico = usuario.CorreoElectronico;
            }

            await _contexto.SaveChangesAsync();
            _memoria.Remove(ObtenerClaveCacheUsuario(usuario.EmpresaId, usuario.Id, usuario.NombreUsuario, usuario.VersionSesion));

            var dto = MapearUsuarioDto(usuario);
            dto.EventoId = personal.EventoId;
            dto.NombreEvento = eventoAsignado?.Nombre;
            dto.OrigenRegistro = personal.OrigenRegistro;
            dto.FechaVinculacionClerk = personal.FechaVinculacionClerk;
            return dto;
        }

        public async Task<bool> RestablecerClaveUsuarioAsync(int empresaId, int id, string nuevaClave)
        {
            if (string.IsNullOrWhiteSpace(nuevaClave) || nuevaClave.Length < 6)
            {
                throw new InvalidOperationException("La nueva contraseña debe tener al menos 6 caracteres.");
            }

            var usuario = await _contexto.UsuariosSistema
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(u => u.Id == id && u.EmpresaId == empresaId);

            if (usuario is null)
            {
                return false;
            }

            if (usuario.Rol == RolUsuario.Duenio)
            {
                throw new InvalidOperationException("No se puede restablecer la clave del Dueño desde este módulo.");
            }

            var versionAnterior = usuario.VersionSesion;
            CrearHashClave(nuevaClave, out var claveHash, out var claveSalt);
            usuario.ClaveHash = claveHash;
            usuario.ClaveSalt = claveSalt;
            usuario.VersionSesion = (usuario.VersionSesion > 0 ? usuario.VersionSesion : 1) + 1;
            usuario.DispositivoSesionActivaId = null;
            usuario.EtiquetaDispositivoActivo = null;
            usuario.UltimaActividadSesionUtc = null;
            await RevocarAccesosRapidosUsuarioAsync(usuario.Id);
            await _contexto.SaveChangesAsync();
            _memoria.Remove(ObtenerClaveCacheUsuario(usuario.EmpresaId, usuario.Id, usuario.NombreUsuario, versionAnterior));
            return true;
        }

        public async Task<List<UsuarioDto>> ObtenerUsuariosAsync(int empresaId)
        {
            var usuarios = await _contexto.UsuariosSistema
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(u => u.EmpresaId == empresaId && u.Rol != RolUsuario.SecretarioActa)
                .ToListAsync();

            var registrosPersonal = await _contexto.PersonalEvento
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Include(p => p.Evento)
                .Where(p => p.EmpresaId == empresaId)
                .ToListAsync();

            var mapaPersonal = registrosPersonal
                .GroupBy(p => p.UsuarioSistemaId)
                .ToDictionary(g => g.Key, g => g.First());

            var ultimasInvitaciones = await _contexto.InvitacionesPersonal
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(i => i.EmpresaId == empresaId)
                .OrderByDescending(i => i.Id)
                .ToListAsync();

            var mapaInvitaciones = ultimasInvitaciones
                .GroupBy(i => i.UsuarioSistemaId)
                .ToDictionary(g => g.Key, g => g.First());

            return usuarios
                .Select(u =>
                {
                    var dto = MapearUsuarioDto(u);
                    if (mapaPersonal.TryGetValue(u.Id, out var personal))
                    {
                        dto.EventoId = personal.EventoId;
                        dto.NombreEvento = personal.Evento?.Nombre;
                        dto.OrigenRegistro = personal.OrigenRegistro;
                        dto.FechaVinculacionClerk = personal.FechaVinculacionClerk;
                    }
                    if (mapaInvitaciones.TryGetValue(u.Id, out var inv))
                    {
                        dto.EstadoInvitacion = inv.Estado;
                        dto.FechaUltimoEnvioInvitacion = inv.FechaEnvio ?? inv.FechaCreacion;
                        dto.InvitacionPendiente = (inv.Estado == EstadoInvitacion.Pendiente.ToString() ||
                                                   inv.Estado == EstadoInvitacion.Enviada.ToString()) &&
                                                  inv.FechaExpiracion > DateTimeOffset.UtcNow;
                    }
                    return dto;
                })
                .OrderBy(u => u.NivelJerarquico)
                .ThenBy(u => u.NombreCompleto)
                .ToList();
        }

        public async Task<bool> ReenviarInvitacionAsync(
            int empresaId,
            int usuarioIdActual,
            int usuarioDestinoId)
        {
            var usuario = await _contexto.UsuariosSistema
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(u => u.Id == usuarioDestinoId && u.EmpresaId == empresaId);

            if (usuario is null)
            {
                throw new InvalidOperationException("No se encontró el trabajador especificado.");
            }

            if (string.IsNullOrWhiteSpace(usuario.CorreoElectronico))
            {
                throw new InvalidOperationException("El trabajador no tiene un correo electrónico configurado para el reenvío.");
            }

            var invitacionesPrevias = await _contexto.InvitacionesPersonal
                .IgnoreQueryFilters()
                .Where(i => i.EmpresaId == empresaId && i.UsuarioSistemaId == usuarioDestinoId)
                .OrderByDescending(i => i.Id)
                .ToListAsync();

            var personal = await _contexto.PersonalEvento
                .IgnoreQueryFilters()
                .Include(p => p.Evento)
                .FirstOrDefaultAsync(p => p.UsuarioSistemaId == usuario.Id && p.EmpresaId == empresaId);

            var eventoIdInvitacion = personal?.EventoId ?? invitacionesPrevias.FirstOrDefault()?.EventoId;
            string? nombreEvento = personal?.Evento?.Nombre;
            if (eventoIdInvitacion.HasValue && string.IsNullOrWhiteSpace(nombreEvento))
            {
                nombreEvento = await _contexto.EventosGallera
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Where(e => e.Id == eventoIdInvitacion.Value && e.EmpresaId == empresaId)
                    .Select(e => e.Nombre)
                    .FirstOrDefaultAsync();
            }

            foreach (var invVieja in invitacionesPrevias.Where(i =>
                i.Estado == EstadoInvitacion.Pendiente.ToString()
                || i.Estado == EstadoInvitacion.Enviada.ToString()))
            {
                invVieja.Estado = EstadoInvitacion.Revocada.ToString();
            }

            var bytesToken = RandomNumberGenerator.GetBytes(32);
            var tokenPlano = Convert.ToBase64String(bytesToken).Replace("+", "-").Replace("/", "_").TrimEnd('=');
            CrearHashClave(tokenPlano, out var tokenHash, out var tokenSalt);

            var nuevaInvitacion = new InvitacionPersonal
            {
                EmpresaId = empresaId,
                EventoId = eventoIdInvitacion,
                UsuarioSistemaId = usuario.Id,
                CorreoDestino = usuario.CorreoElectronico,
                TokenHash = tokenHash,
                TokenSalt = tokenSalt,
                TokenIndiceSha256 = CalcularHashSha256(tokenPlano),
                Estado = EstadoInvitacion.Pendiente.ToString(),
                IntentosEnvio = 1,
                FechaCreacion = DateTimeOffset.UtcNow,
                FechaExpiracion = DateTimeOffset.UtcNow.AddHours(48),
                EnviadoPorUsuarioId = usuarioIdActual
            };

            _contexto.InvitacionesPersonal.Add(nuevaInvitacion);
            await _contexto.SaveChangesAsync();

            if (personal is not null)
            {
                personal.InvitacionPersonalId = nuevaInvitacion.Id;
                if (personal.OrigenRegistro == OrigenesPersonalEvento.Manual)
                {
                    var proveedorActivo = _servicioCorreo.ObtenerProveedorActivo();
                    personal.OrigenRegistro = string.Equals(proveedorActivo, "Clerk", StringComparison.OrdinalIgnoreCase)
                        ? OrigenesPersonalEvento.InvitacionClerk
                        : OrigenesPersonalEvento.InvitacionCorreo;
                }
            }

            var empresa = await _contexto.EmpresasColiseo
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == empresaId);

            var urlBaseFrontend = _configuracion["Aplicacion:UrlFrontend"] ?? "http://localhost:3000";
            var urlActivacion = $"{urlBaseFrontend.TrimEnd('/')}/aceptar-invitacion?token={tokenPlano}";
            var nombreColiseo = empresa?.NombreComercial ?? "Coliseo Gallero";
            var codigoColiseo = empresa?.CodigoAcceso ?? "COL-GENERAL";
            var etiquetaRol = JerarquiaRoles.ObtenerEtiquetaRol(usuario.Rol);

            bool envioExitoso;
            try
            {
                var resultadoEnvio = await _servicioCorreo.EnviarInvitacionDetalladaAsync(
                    usuario.CorreoElectronico,
                    usuario.NombreCompleto,
                    nombreColiseo,
                    codigoColiseo,
                    etiquetaRol,
                    usuario.NombreUsuario,
                    urlActivacion,
                    nuevaInvitacion.FechaExpiracion,
                    nombreEvento);

                envioExitoso = resultadoEnvio.Exitoso;
                if (envioExitoso)
                {
                    nuevaInvitacion.Estado = EstadoInvitacion.Enviada.ToString();
                    nuevaInvitacion.FechaEnvio = DateTimeOffset.UtcNow;
                }
                else
                {
                    nuevaInvitacion.Estado = EstadoInvitacion.Fallida.ToString();
                    nuevaInvitacion.UltimoErrorEnvio = resultadoEnvio.ErrorDetalle
                        ?? "El proveedor de correo no pudo entregar el mensaje.";
                }
            }
            catch (Exception ex)
            {
                nuevaInvitacion.Estado = EstadoInvitacion.Fallida.ToString();
                nuevaInvitacion.UltimoErrorEnvio = ex.Message;
                envioExitoso = false;
            }

            await _contexto.SaveChangesAsync();
            return envioExitoso;
        }

        public async Task<DetalleInvitacionPublicaDto?> ObtenerDetalleInvitacionAsync(string token)
        {
            var invitacionCoincidente = await BuscarInvitacionPorTokenAsync(token);
            if (invitacionCoincidente is null || invitacionCoincidente.UsuarioSistema is null || invitacionCoincidente.Empresa is null)
            {
                return null;
            }

            var estaVigente = invitacionCoincidente.FechaExpiracion > DateTimeOffset.UtcNow;

            return new DetalleInvitacionPublicaDto
            {
                NombreColiseo = invitacionCoincidente.Empresa.NombreComercial,
                CodigoColiseo = invitacionCoincidente.Empresa.CodigoAcceso,
                EventoId = invitacionCoincidente.EventoId,
                NombreEvento = invitacionCoincidente.Evento?.Nombre,
                RolEtiqueta = JerarquiaRoles.ObtenerEtiquetaRol(invitacionCoincidente.UsuarioSistema.Rol),
                NombreUsuario = invitacionCoincidente.UsuarioSistema.NombreUsuario,
                NombreCompleto = invitacionCoincidente.UsuarioSistema.NombreCompleto,
                FechaExpiracion = invitacionCoincidente.FechaExpiracion,
                EstaVigente = estaVigente
            };
        }

        public async Task<RespuestaLoginDto> AceptarInvitacionAsync(PeticionAceptarInvitacionDto peticion)
        {
            if (string.IsNullOrWhiteSpace(peticion.Token))
            {
                throw new InvalidOperationException("El token de invitación es requerido.");
            }

            if (string.IsNullOrWhiteSpace(peticion.NuevaClave) || peticion.NuevaClave.Length < 6 || peticion.NuevaClave.Length > 128)
            {
                throw new InvalidOperationException("La nueva contraseña debe tener entre 6 y 128 caracteres.");
            }

            var invitacionCoincidente = await BuscarInvitacionPorTokenAsync(peticion.Token);
            if (invitacionCoincidente is null || invitacionCoincidente.UsuarioSistema is null || invitacionCoincidente.Empresa is null)
            {
                throw new InvalidOperationException("El enlace de invitación no es válido o ya fue utilizado.");
            }

            if (invitacionCoincidente.FechaExpiracion <= DateTimeOffset.UtcNow)
            {
                invitacionCoincidente.Estado = EstadoInvitacion.Expirada.ToString();
                await _contexto.SaveChangesAsync();
                throw new InvalidOperationException("Este enlace de invitación ha expirado. Solicita al administrador un nuevo reenvío.");
            }

            var usuario = invitacionCoincidente.UsuarioSistema;
            var empresa = invitacionCoincidente.Empresa;

            if (!usuario.Activo || usuario.SuspendidoPorPlataforma)
            {
                throw new InvalidOperationException("Esta cuenta se encuentra desactivada o suspendida. Contacta al administrador de tu coliseo.");
            }

            if (!empresa.Activa)
            {
                throw new InvalidOperationException("El coliseo asociado a esta invitación se encuentra inactivo.");
            }

            var ahoraUtc = DateTime.UtcNow;
            var ahoraOffsetUtc = new DateTimeOffset(ahoraUtc, TimeSpan.Zero);
            var versionAnterior = usuario.VersionSesion;

            var dispInv = NormalizarDispositivoId(peticion.DispositivoId);
            var etiqInv = NormalizarEtiquetaDispositivo(peticion.EtiquetaDispositivo);
            CrearHashClave(peticion.NuevaClave, out var claveHash, out var claveSalt);
            usuario.ClaveHash = claveHash;
            usuario.ClaveSalt = claveSalt;
            usuario.VersionSesion = (usuario.VersionSesion > 0 ? usuario.VersionSesion : 1) + 1;
            usuario.DispositivoSesionActivaId = dispInv;
            usuario.EtiquetaDispositivoActivo = etiqInv;
            usuario.UltimaActividadSesionUtc = ahoraOffsetUtc;
            usuario.UltimoAcceso = ahoraUtc;

            invitacionCoincidente.Estado = EstadoInvitacion.Aceptada.ToString();
            invitacionCoincidente.FechaAceptacion = ahoraOffsetUtc;

            if (usuario.Rol != RolUsuario.Duenio)
            {
                await AsegurarYSincronizarPersonalEventoAsync(
                    usuario,
                    invitacionCoincidente,
                    ahoraOffsetUtc,
                    vinculadoPorClerk: false);
            }

            await _contexto.SaveChangesAsync();

            _memoria.Remove(ObtenerClaveCacheUsuario(usuario.EmpresaId, usuario.Id, usuario.NombreUsuario, versionAnterior));

            PrecalentarCacheUsuarioSesion(usuario, empresa);
            var tokenSesion = GenerarTokenSesion(usuario);
            return ConstruirRespuestaLogin(usuario, empresa, tokenSesion);
        }

        public async Task<bool> CambiarEstadoUsuarioAsync(
            int empresaId,
            int usuarioIdActual,
            int id,
            bool activo)
        {
            var usuario = await _contexto.UsuariosSistema
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(u => u.Id == id && u.EmpresaId == empresaId);

            if (usuario is null)
            {
                return false;
            }

            if (usuario.Id == usuarioIdActual || usuario.Rol == RolUsuario.Duenio)
            {
                throw new InvalidOperationException("No es posible desactivar la cuenta del Dueño de la empresa.");
            }

            var versionAnterior = usuario.VersionSesion;
            usuario.Activo = activo;
            usuario.VersionSesion = (usuario.VersionSesion > 0 ? usuario.VersionSesion : 1) + 1;
            if (!activo)
            {
                usuario.DispositivoSesionActivaId = null;
                usuario.EtiquetaDispositivoActivo = null;
                usuario.UltimaActividadSesionUtc = null;
                await RevocarAccesosRapidosUsuarioAsync(usuario.Id);
            }

            var personal = await _contexto.PersonalEvento
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(p => p.UsuarioSistemaId == usuario.Id && p.EmpresaId == empresaId);

            if (personal is not null)
            {
                personal.Activo = activo;
            }

            if (!activo)
            {
                var invitacionesAbiertas = await _contexto.InvitacionesPersonal
                    .IgnoreQueryFilters()
                    .Where(i =>
                        i.EmpresaId == empresaId
                        && i.UsuarioSistemaId == usuario.Id
                        && (i.Estado == EstadoInvitacion.Pendiente.ToString() || i.Estado == EstadoInvitacion.Enviada.ToString()))
                    .ToListAsync();

                foreach (var inv in invitacionesAbiertas)
                {
                    inv.Estado = EstadoInvitacion.Revocada.ToString();
                }
            }

            await _contexto.SaveChangesAsync();
            _memoria.Remove(ObtenerClaveCacheUsuario(usuario.EmpresaId, usuario.Id, usuario.NombreUsuario, versionAnterior));
            return true;
        }

        public async Task<UsuarioDto?> ObtenerMiPerfilAsync(int empresaId, int usuarioId)
        {
            if (empresaId == 0)
            {
                var propietario = await _contexto.PropietariosPlataforma
                    .AsNoTracking()
                    .FirstOrDefaultAsync(p => p.Id == usuarioId);

                return propietario is null ? null : MapearPropietarioAUsuarioDto(propietario);
            }

            var usuario = await _contexto.UsuariosSistema
                .IgnoreQueryFilters()
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == usuarioId && u.EmpresaId == empresaId);

            if (usuario is null)
            {
                return null;
            }

            var perfil = MapearUsuarioDto(usuario);
            if (usuario.Rol != RolUsuario.Duenio)
            {
                var personal = await _contexto.PersonalEvento
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Include(p => p.Evento)
                    .FirstOrDefaultAsync(p => p.UsuarioSistemaId == usuario.Id && p.EmpresaId == empresaId);

                if (personal is not null)
                {
                    perfil.EventoId = personal.EventoId;
                    perfil.NombreEvento = personal.Evento?.Nombre;
                    perfil.OrigenRegistro = personal.OrigenRegistro;
                    perfil.FechaVinculacionClerk = personal.FechaVinculacionClerk;
                }
            }

            var invitacionAceptada = await _contexto.InvitacionesPersonal
                .IgnoreQueryFilters()
                .AsNoTracking()
                .AnyAsync(i =>
                    i.UsuarioSistemaId == usuario.Id &&
                    i.Estado == EstadoInvitacion.Aceptada.ToString());
            if (invitacionAceptada)
            {
                perfil.EstadoInvitacion = EstadoInvitacion.Aceptada.ToString();
            }

            return perfil;
        }

        public async Task<UsuarioDto?> ActualizarMiPerfilAsync(
            int empresaId,
            int usuarioId,
            PeticionActualizarMiPerfilDto peticion)
        {
            if (empresaId == 0)
            {
                var propietario = await _contexto.PropietariosPlataforma
                    .FirstOrDefaultAsync(p => p.Id == usuarioId);

                if (propietario is null)
                {
                    return null;
                }

                var nombrePropietario = peticion.NombreCompleto?.Trim() ?? string.Empty;
                if (nombrePropietario.Length < 2 || nombrePropietario.Length > 120)
                {
                    throw new InvalidOperationException("El nombre completo debe tener entre 2 y 120 caracteres.");
                }

                ValidarContactoUsuario(
                    peticion.DocumentoIdentidad,
                    peticion.Telefono,
                    out var docPropietario,
                    out var telPropietario);

                var correoPropietario = NormalizarCorreo(peticion.CorreoElectronico);
                if (correoPropietario is not null &&
                    (correoPropietario.Length > 150 || !correoPropietario.Contains('@') || !correoPropietario.Contains('.')))
                {
                    throw new InvalidOperationException("Ingrese un correo electrónico válido.");
                }

                propietario.NombreCompleto = nombrePropietario;
                propietario.DocumentoIdentidad = docPropietario;
                propietario.Telefono = telPropietario;
                propietario.CorreoElectronico = correoPropietario;

                await _contexto.SaveChangesAsync();
                _memoria.Remove(ObtenerClaveCachePropietario(propietario.Id, propietario.NombreUsuario, propietario.VersionSesion));
                return MapearPropietarioAUsuarioDto(propietario);
            }

            var usuario = await _contexto.UsuariosSistema
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(u => u.Id == usuarioId && u.EmpresaId == empresaId);

            if (usuario is null)
            {
                return null;
            }

            if (usuario.Rol != RolUsuario.Duenio)
            {
                throw new InvalidOperationException(
                    "La identidad del personal solo puede ser modificada por el Dueño.");
            }

            var nombreCompleto = peticion.NombreCompleto?.Trim() ?? string.Empty;
            if (nombreCompleto.Length < 2 || nombreCompleto.Length > 120)
            {
                throw new InvalidOperationException("El nombre completo debe tener entre 2 y 120 caracteres.");
            }

            usuario.NombreCompleto = nombreCompleto;
            ValidarContactoUsuario(
                peticion.DocumentoIdentidad,
                peticion.Telefono,
                out var docLimpio,
                out var telLimpio);

            var correo = NormalizarCorreo(peticion.CorreoElectronico);
            if (correo is not null &&
                (correo.Length > 150 || !correo.Contains('@') || !correo.Contains('.')))
            {
                throw new InvalidOperationException("Ingrese un correo electrónico válido.");
            }

            usuario.DocumentoIdentidad = docLimpio;
            usuario.Telefono = telLimpio;
            usuario.CorreoElectronico = correo;

            await AsegurarYSincronizarDuenioEmpresaAsync(usuario, ultimoAcceso: null);

            await _contexto.SaveChangesAsync();
            _memoria.Remove(ObtenerClaveCacheUsuario(usuario.EmpresaId, usuario.Id, usuario.NombreUsuario, usuario.VersionSesion));
            return MapearUsuarioDto(usuario);
        }

        public async Task CambiarMiClaveAsync(
            int empresaId,
            int usuarioId,
            PeticionCambiarMiClaveDto peticion)
        {
            if (empresaId == 0)
            {
                var propietario = await _contexto.PropietariosPlataforma
                    .FirstOrDefaultAsync(p => p.Id == usuarioId);

                if (propietario is null)
                {
                    throw new InvalidOperationException("No se encontró la cuenta del propietario.");
                }

                if (string.IsNullOrEmpty(peticion.ClaveActual)
                    || !VerificarClave(peticion.ClaveActual, propietario.ClaveHash, propietario.ClaveSalt))
                {
                    throw new InvalidOperationException("La contraseña actual ingresada es incorrecta.");
                }

                if (string.IsNullOrWhiteSpace(peticion.NuevaClave) || peticion.NuevaClave.Length < 6)
                {
                    throw new InvalidOperationException("La nueva contraseña debe tener al menos 6 caracteres.");
                }

                if (peticion.ClaveActual == peticion.NuevaClave)
                {
                    throw new InvalidOperationException("La nueva contraseña debe ser diferente a la actual.");
                }

                var versionPropAnterior = propietario.VersionSesion;
                CrearHashClave(peticion.NuevaClave, out var hashProp, out var saltProp);
                propietario.ClaveHash = hashProp;
                propietario.ClaveSalt = saltProp;
                propietario.VersionSesion = (propietario.VersionSesion > 0 ? propietario.VersionSesion : 1) + 1;
                propietario.DispositivoSesionActivaId = null;
                propietario.EtiquetaDispositivoActivo = null;
                propietario.UltimaActividadSesionUtc = null;
                await RevocarAccesosRapidosPropietarioAsync(propietario.Id);
                await _contexto.SaveChangesAsync();
                _memoria.Remove(ObtenerClaveCachePropietario(propietario.Id, propietario.NombreUsuario, versionPropAnterior));
                return;
            }

            var usuario = await _contexto.UsuariosSistema
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(u => u.Id == usuarioId && u.EmpresaId == empresaId);

            if (usuario is null)
            {
                throw new InvalidOperationException("No se encontró la cuenta del usuario.");
            }

            if (string.Equals(usuario.ProveedorAutenticacion, "Clerk", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "Esta cuenta inicia sesión con Google / Clerk. Gestiona tu contraseña desde la opción de cuenta Google / Clerk.");
            }

            if (string.IsNullOrEmpty(peticion.ClaveActual)
                || !VerificarClave(peticion.ClaveActual, usuario.ClaveHash, usuario.ClaveSalt))
            {
                throw new InvalidOperationException("La contraseña actual ingresada es incorrecta.");
            }

            if (string.IsNullOrWhiteSpace(peticion.NuevaClave) || peticion.NuevaClave.Length < 6 || peticion.NuevaClave.Length > 128)
            {
                throw new InvalidOperationException("La nueva contraseña debe tener entre 6 y 128 caracteres.");
            }

            if (peticion.ClaveActual == peticion.NuevaClave)
            {
                throw new InvalidOperationException("La nueva contraseña debe ser diferente a la actual.");
            }

            var versionUsuarioAnterior = usuario.VersionSesion;
            CrearHashClave(peticion.NuevaClave, out var claveHash, out var claveSalt);
            usuario.ClaveHash = claveHash;
            usuario.ClaveSalt = claveSalt;
            usuario.VersionSesion = (usuario.VersionSesion > 0 ? usuario.VersionSesion : 1) + 1;
            usuario.DispositivoSesionActivaId = null;
            usuario.EtiquetaDispositivoActivo = null;
            usuario.UltimaActividadSesionUtc = null;
            await RevocarAccesosRapidosUsuarioAsync(usuario.Id);
            await _contexto.SaveChangesAsync();
            _memoria.Remove(ObtenerClaveCacheUsuario(usuario.EmpresaId, usuario.Id, usuario.NombreUsuario, versionUsuarioAnterior));
        }

        public async Task<RespuestaCodigoRecuperacionDto> GenerarCodigoRecuperacionAsync(
            int empresaId,
            int usuarioId)
        {
            if (empresaId == 0)
            {
                var propietario = await _contexto.PropietariosPlataforma
                    .FirstOrDefaultAsync(p => p.Id == usuarioId);

                if (propietario is null)
                {
                    throw new InvalidOperationException("No se encontró la cuenta del propietario.");
                }

                var seg1 = GenerarSegmentoSeguro(4);
                var seg2 = GenerarSegmentoSeguro(4);
                var codigoProp = $"REC-{seg1}-{seg2}";
                var expiraProp = DateTimeOffset.UtcNow.AddDays(30);

                CrearHashClave(codigoProp, out var hashProp, out var saltProp);
                propietario.CodigoRecuperacionHash = hashProp;
                propietario.CodigoRecuperacionSalt = saltProp;
                propietario.CodigoRecuperacionExpira = expiraProp;

                await _contexto.SaveChangesAsync();
                _memoria.Remove(ObtenerClaveCachePropietario(propietario.Id, propietario.NombreUsuario, propietario.VersionSesion));

                return new RespuestaCodigoRecuperacionDto
                {
                    CodigoRecuperacion = codigoProp,
                    ExpiraUtc = expiraProp,
                    Mensaje = "Guarda este código en un lugar seguro. Solo se muestra una vez y sirve para recuperar tu contraseña."
                };
            }

            var usuario = await _contexto.UsuariosSistema
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(u => u.Id == usuarioId && u.EmpresaId == empresaId);

            if (usuario is null)
            {
                throw new InvalidOperationException("No se encontró la cuenta del usuario.");
            }

            if (string.Equals(usuario.ProveedorAutenticacion, "Clerk", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "Esta cuenta utiliza acceso con Google / Clerk. La recuperación se gestiona desde Google / Clerk.");
            }

            var parte1 = GenerarSegmentoSeguro(4);
            var parte2 = GenerarSegmentoSeguro(4);
            var codigoPlano = $"REC-{parte1}-{parte2}";
            var expiraUtc = DateTime.UtcNow.AddDays(30);

            CrearHashClave(codigoPlano, out var hash, out var salt);
            usuario.CodigoRecuperacionHash = hash;
            usuario.CodigoRecuperacionSalt = salt;
            usuario.CodigoRecuperacionExpira = expiraUtc;

            await _contexto.SaveChangesAsync();
            _memoria.Remove(ObtenerClaveCacheUsuario(usuario.EmpresaId, usuario.Id, usuario.NombreUsuario, usuario.VersionSesion));

            return new RespuestaCodigoRecuperacionDto
            {
                CodigoRecuperacion = codigoPlano,
                ExpiraUtc = new DateTimeOffset(expiraUtc, TimeSpan.Zero),
                Mensaje = "Guarda este código en un lugar seguro. Solo se muestra una vez y sirve para recuperar tu contraseña."
            };
        }

        public async Task RecuperarClaveConCodigoAsync(PeticionRecuperarClaveDto peticion)
        {
            var codigoColiseo = string.IsNullOrWhiteSpace(peticion.CodigoColiseo)
                ? null
                : peticion.CodigoColiseo.Trim().ToUpperInvariant();
            var (identificador, dniCandidato, celularCandidato) = ExtraerIdentificadoresAcceso(peticion.NombreUsuario ?? string.Empty);
            var codigoRecuperacion = peticion.CodigoRecuperacion?.Trim().ToUpperInvariant() ?? string.Empty;

            if (string.IsNullOrWhiteSpace(identificador) || string.IsNullOrWhiteSpace(codigoRecuperacion))
            {
                throw new InvalidOperationException("Completa el usuario y el código de recuperación.");
            }

            var claveBloqueoRec = $"recuperacion-fallida:{identificador}";
            if (_memoria.TryGetValue(claveBloqueoRec, out int intentosFallidosRec) && intentosFallidosRec >= 5)
            {
                throw new InvalidOperationException("Demasiados intentos fallidos de recuperación. Espera 15 minutos antes de volver a intentar.");
            }

            if (string.IsNullOrWhiteSpace(peticion.NuevaClave) || peticion.NuevaClave.Length < 6 || peticion.NuevaClave.Length > 128)
            {
                throw new InvalidOperationException("La nueva contraseña debe tener entre 6 y 128 caracteres.");
            }

            var ahoraUtc = DateTime.UtcNow;
            var consulta = _contexto.UsuariosSistema
                .IgnoreQueryFilters()
                .Include(u => u.Empresa)
                .Where(u =>
                    u.Activo
                    && !u.SuspendidoPorPlataforma
                    && u.Rol == RolUsuario.Duenio
                    && u.Empresa != null
                    && u.Empresa.Activa
                    && u.CodigoRecuperacionHash != null
                    && u.CodigoRecuperacionSalt != null
                    && u.CodigoRecuperacionExpira.HasValue
                    && u.CodigoRecuperacionExpira.Value >= ahoraUtc
                    && (u.NombreUsuario.ToLower() == identificador
                        || (u.CorreoElectronico != null && u.CorreoElectronico.ToLower() == identificador)
                        || (dniCandidato != null && u.DocumentoIdentidad == dniCandidato)
                        || (celularCandidato != null && u.Telefono == celularCandidato)));

            if (codigoColiseo is not null)
            {
                consulta = consulta.Where(u => u.Empresa!.CodigoAcceso == codigoColiseo);
            }

            var candidatos = await consulta.ToListAsync();
            var coincidencias = candidatos
                .Where(u => VerificarClave(codigoRecuperacion, u.CodigoRecuperacionHash!, u.CodigoRecuperacionSalt!))
                .ToList();

            if (coincidencias.Count != 1)
            {
                _memoria.Set(claveBloqueoRec, intentosFallidosRec + 1, TimeSpan.FromMinutes(15));
                throw new InvalidOperationException("Los datos de recuperación no son válidos o el código expiró.");
            }

            _memoria.Remove(claveBloqueoRec);

            var usuario = coincidencias[0];

            var versionAnterior = usuario.VersionSesion;
            CrearHashClave(peticion.NuevaClave, out var claveHash, out var claveSalt);
            usuario.ClaveHash = claveHash;
            usuario.ClaveSalt = claveSalt;
            usuario.VersionSesion = (usuario.VersionSesion > 0 ? usuario.VersionSesion : 1) + 1;
            usuario.DispositivoSesionActivaId = null;
            usuario.EtiquetaDispositivoActivo = null;
            usuario.UltimaActividadSesionUtc = null;
            usuario.CodigoRecuperacionHash = null;
            usuario.CodigoRecuperacionSalt = null;
            usuario.CodigoRecuperacionExpira = null;
            await RevocarAccesosRapidosUsuarioAsync(usuario.Id);

            await _contexto.SaveChangesAsync();
            _memoria.Remove(ObtenerClaveCacheUsuario(usuario.EmpresaId, usuario.Id, usuario.NombreUsuario, versionAnterior));
        }

        public async Task InicializarUsuariosPredeterminadosAsync()
        {
            var empresaBase = await _contexto.EmpresasColiseo
                .FirstOrDefaultAsync(e => e.CodigoAcceso == "COL-PRINCIPAL" || e.Id == 1);

            if (empresaBase is null)
            {
                empresaBase = new EmpresaColiseo
                {
                    CodigoAcceso = "COL-PRINCIPAL",
                    NombreComercial = "Coliseo Principal",
                    Ciudad = "Lima",
                    Activa = true,
                    FechaRegistro = DateTimeOffset.UtcNow
                };
                _contexto.EmpresasColiseo.Add(empresaBase);
                await _contexto.SaveChangesAsync();
            }

            var cuentasDemo = new[]
            {
                new { Usuario = "duenio", Correo = "duenio@coliseo.local", Nombre = "Dueño del Coliseo", Clave = "duenio123", Rol = RolUsuario.Duenio },
                new { Usuario = "admin", Correo = "admin@coliseo.local", Nombre = "Administrador de Plataforma", Clave = "admin123", Rol = RolUsuario.Administrador },
                new { Usuario = "taquilla", Correo = "taquilla@coliseo.local", Nombre = "Control Puerta y Taquilla", Clave = "taquilla123", Rol = RolUsuario.Taquilla },
                new { Usuario = "mesa", Correo = "mesa@coliseo.local", Nombre = "Operador de Inscripción y Balanza", Clave = "mesa123", Rol = RolUsuario.MesaInscripcionBalanza },
                new { Usuario = "juez", Correo = "juez@coliseo.local", Nombre = "Juez de Pelea 1", Clave = "juez123", Rol = RolUsuario.JuezPelea },
                new { Usuario = "juez2", Correo = "juez2@coliseo.local", Nombre = "Juez de Pelea 2", Clave = "juez2123", Rol = RolUsuario.JuezPelea },
                new { Usuario = "juez3", Correo = "juez3@coliseo.local", Nombre = "Juez de Pelea 3", Clave = "juez3123", Rol = RolUsuario.JuezPelea },
                new { Usuario = "juez4", Correo = "juez4@coliseo.local", Nombre = "Juez de Pelea 4", Clave = "juez4123", Rol = RolUsuario.JuezPelea },
                new { Usuario = "operador", Correo = "operador@coliseo.local", Nombre = "Operador de Emparejamientos y Pactos", Clave = "operador123", Rol = RolUsuario.OperadorEmparejamientosPactos },
                new { Usuario = "tesoreria", Correo = "tesoreria@coliseo.local", Nombre = "Tesorero", Clave = "tesoreria123", Rol = RolUsuario.Tesorero },
                new { Usuario = "apuestas", Correo = "apuestas@coliseo.local", Nombre = "Operador de Apuestas", Clave = "apuestas123", Rol = RolUsuario.OperadorApuestas }
            };

            var creadosAhora = new List<UsuarioSistema>();
            foreach (var cuenta in cuentasDemo)
            {
                var yaExiste = await _contexto.UsuariosSistema
                    .IgnoreQueryFilters()
                    .AnyAsync(u => u.EmpresaId == empresaBase.Id && u.NombreUsuario == cuenta.Usuario);

                if (!yaExiste)
                {
                    CrearHashClave(cuenta.Clave, out var hash, out var salt);
                    var nuevo = new UsuarioSistema
                    {
                        EmpresaId = empresaBase.Id,
                        NombreUsuario = cuenta.Usuario,
                        NombreCompleto = cuenta.Nombre,
                        CorreoElectronico = cuenta.Correo,
                        ClaveHash = hash,
                        ClaveSalt = salt,
                        Rol = cuenta.Rol,
                        Activo = true,
                        FechaCreacion = DateTime.UtcNow
                    };
                    _contexto.UsuariosSistema.Add(nuevo);
                    creadosAhora.Add(nuevo);
                }
            }

            if (creadosAhora.Count > 0)
            {
                await _contexto.SaveChangesAsync();

                var ahoraOffset = DateTimeOffset.UtcNow;
                foreach (var usuario in creadosAhora)
                {
                    if (usuario.Rol == RolUsuario.Duenio)
                    {
                        await AsegurarYSincronizarDuenioEmpresaAsync(usuario, ahoraOffset);
                    }
                    else
                    {
                        await AsegurarYSincronizarPersonalEventoAsync(usuario, null, ahoraOffset, vinculadoPorClerk: false);
                    }
                }

                await _contexto.SaveChangesAsync();
            }

            var existeEmpresaSinAsignar = await _contexto.EmpresasColiseo
                .AsNoTracking()
                .AnyAsync(e => e.Id == 0);
            if (existeEmpresaSinAsignar)
            {
                var existeUsuarioComun = await _contexto.UsuariosSistema
                    .IgnoreQueryFilters()
                    .AnyAsync(u => u.EmpresaId == 0 && u.NombreUsuario == "usuario");

                if (!existeUsuarioComun)
                {
                    CrearHashClave("usuario123", out var hashUsuarioComun, out var saltUsuarioComun);
                    _contexto.UsuariosSistema.Add(new UsuarioSistema
                    {
                        EmpresaId = 0,
                        NombreUsuario = "usuario",
                        NombreCompleto = "Usuario Común de Prueba",
                        CorreoElectronico = "usuario@coliseo.local",
                        ProveedorAutenticacion = "Local",
                        ClaveHash = hashUsuarioComun,
                        ClaveSalt = saltUsuarioComun,
                        Rol = RolUsuario.UsuarioComun,
                        Activo = true,
                        QuiereSerDuenio = false,
                        VersionSesion = 1,
                        FechaCreacion = DateTime.UtcNow
                    });
                    await _contexto.SaveChangesAsync();
                }
            }

            await InicializarPropietarioPlataformaAsync();
        }

        private async Task InicializarPropietarioPlataformaAsync()
        {
            var usuarioConfig = (_configuracion["Plataforma:UsuarioPropietario"] ?? "propietario").Trim().ToLowerInvariant();
            var claveConfig = _configuracion["Plataforma:ClavePropietario"] ?? "propietario123";
            var nombreConfig = _configuracion["Plataforma:NombrePropietario"] ?? "Propietario de la Plataforma";
            var correoConfig = NormalizarCorreo(_configuracion["Plataforma:CorreoPropietario"]) ?? "propietario@coliseo.local";

            var existente = await _contexto.PropietariosPlataforma
                .FirstOrDefaultAsync(p => p.NombreUsuario.ToLower() == usuarioConfig);

            if (existente is null)
            {
                CrearHashClave(claveConfig, out var hash, out var salt);
                var propietario = new PropietarioPlataforma
                {
                    NombreUsuario = usuarioConfig,
                    NombreCompleto = nombreConfig,
                    CorreoElectronico = correoConfig,
                    ProveedorAutenticacion = "Local",
                    ClaveHash = hash,
                    ClaveSalt = salt,
                    Activo = true,
                    VersionSesion = 1,
                    FechaCreacion = DateTimeOffset.UtcNow
                };
                _contexto.PropietariosPlataforma.Add(propietario);
                await _contexto.SaveChangesAsync();
            }
        }

        public async Task CrearPropietarioProduccionDesdeEntornoAsync()
        {
            var usuarioConfig = (_configuracion["Plataforma:UsuarioPropietario"] ?? "propietario").Trim().ToLowerInvariant();
            var claveConfig = _configuracion["Plataforma:ClavePropietario"]?.Trim();
            var nombreConfig = _configuracion["Plataforma:NombrePropietario"]?.Trim();
            var correoConfig = NormalizarCorreo(_configuracion["Plataforma:CorreoPropietario"]);

            if (string.IsNullOrWhiteSpace(claveConfig) || claveConfig.Length < 10)
            {
                throw new InvalidOperationException(
                    "Defina la variable Plataforma__ClavePropietario con al menos 10 caracteres para inicializar el propietario en producción.");
            }

            if (string.Equals(claveConfig, "propietario123", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "No se permite la contraseña predeterminada de desarrollo para el propietario en producción.");
            }

            var existente = await _contexto.PropietariosPlataforma
                .FirstOrDefaultAsync(p => p.NombreUsuario.ToLower() == usuarioConfig);

            if (existente is not null)
            {
                return;
            }

            CrearHashClave(claveConfig, out var hash, out var salt);
            var propietario = new PropietarioPlataforma
            {
                NombreUsuario = usuarioConfig,
                NombreCompleto = string.IsNullOrWhiteSpace(nombreConfig) ? "Propietario de la Plataforma" : nombreConfig,
                CorreoElectronico = correoConfig,
                ProveedorAutenticacion = "Local",
                ClaveHash = hash,
                ClaveSalt = salt,
                Activo = true,
                VersionSesion = 1,
                FechaCreacion = DateTimeOffset.UtcNow
            };
            _contexto.PropietariosPlataforma.Add(propietario);
            await _contexto.SaveChangesAsync();
        }

        private async Task<PropietarioPlataforma?> ResolverPropietarioPlataformaPorClerkAsync(
            string clerkId,
            string? correoVerificado,
            string nombreDetectado,
            string? fotoUrl)
        {
            var propietarioPorClerk = await _contexto.PropietariosPlataforma
                .FirstOrDefaultAsync(p => p.ClerkUsuarioId == clerkId);

            if (propietarioPorClerk is not null)
            {
                if (fotoUrl is not null && !string.Equals(propietarioPorClerk.FotoPerfilUrl, fotoUrl, StringComparison.Ordinal))
                {
                    propietarioPorClerk.FotoPerfilUrl = fotoUrl;
                }
                if (string.IsNullOrWhiteSpace(propietarioPorClerk.CorreoElectronico) && correoVerificado is not null)
                {
                    propietarioPorClerk.CorreoElectronico = correoVerificado;
                }
                propietarioPorClerk.UltimoAcceso = DateTimeOffset.UtcNow;
                await _contexto.SaveChangesAsync();
                return propietarioPorClerk;
            }

            var correosAutorizados = (_configuracion["Plataforma:CorreosPropietario"] ?? _configuracion["Plataforma:CorreoPropietario"] ?? string.Empty)
                .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(c => NormalizarCorreo(c))
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var clerkIdsAutorizados = (_configuracion["Plataforma:ClerkIdsPropietario"] ?? string.Empty)
                .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(c => c.Trim())
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .ToHashSet(StringComparer.Ordinal);

            var estaAutorizadoPorLista = clerkIdsAutorizados.Contains(clerkId)
                || (correoVerificado is not null && correosAutorizados.Contains(correoVerificado));

            PropietarioPlataforma? propietarioPorCorreo = null;
            if (correoVerificado is not null)
            {
                propietarioPorCorreo = await _contexto.PropietariosPlataforma
                    .FirstOrDefaultAsync(p => p.CorreoElectronico != null && p.CorreoElectronico.ToLower() == correoVerificado);
            }

            if (propietarioPorCorreo is null && !estaAutorizadoPorLista)
            {
                return null;
            }

            var objetivo = propietarioPorCorreo
                ?? await _contexto.PropietariosPlataforma.OrderBy(p => p.Id).FirstOrDefaultAsync();

            if (objetivo is null)
            {
                var claveAleatoria = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
                CrearHashClave(claveAleatoria, out var hash, out var salt);
                objetivo = new PropietarioPlataforma
                {
                    NombreUsuario = "propietario",
                    NombreCompleto = string.IsNullOrWhiteSpace(nombreDetectado) ? "Propietario de la Plataforma" : nombreDetectado,
                    CorreoElectronico = correoVerificado,
                    ClerkUsuarioId = clerkId,
                    ProveedorAutenticacion = "Clerk",
                    FotoPerfilUrl = fotoUrl,
                    ClaveHash = hash,
                    ClaveSalt = salt,
                    Activo = true,
                    VersionSesion = 1,
                    FechaCreacion = DateTimeOffset.UtcNow,
                    UltimoAcceso = DateTimeOffset.UtcNow
                };
                _contexto.PropietariosPlataforma.Add(objetivo);
            }
            else
            {
                if (!string.IsNullOrWhiteSpace(objetivo.ClerkUsuarioId)
                    && !string.Equals(objetivo.ClerkUsuarioId, clerkId, StringComparison.Ordinal))
                {
                    throw new UnauthorizedAccessException(
                        "La cuenta de propietario ya se encuentra vinculada a otra identidad de Clerk.");
                }

                objetivo.ClerkUsuarioId ??= clerkId;
                objetivo.CorreoElectronico ??= correoVerificado;
                objetivo.FotoPerfilUrl = fotoUrl ?? objetivo.FotoPerfilUrl;
                objetivo.ProveedorAutenticacion = "Clerk";
                objetivo.UltimoAcceso = DateTimeOffset.UtcNow;
            }

            await _contexto.SaveChangesAsync();
            return objetivo;
        }

        private string GenerarTokenSesion(UsuarioSistema usuario)
        {
            var datosToken = new DatosTokenSesion
            {
                UsuarioId = usuario.Id,
                EmpresaId = usuario.EmpresaId,
                NombreUsuario = usuario.NombreUsuario,
                VersionSesion = usuario.VersionSesion > 0 ? usuario.VersionSesion : 1,
                DispositivoId = usuario.DispositivoSesionActivaId,
                EsPropietarioPlataforma = false,
                ExpiraUnix = DateTimeOffset.UtcNow.AddHours(20).ToUnixTimeSeconds()
            };
            return $"v1.{_protectorToken.Protect(JsonSerializer.Serialize(datosToken))}";
        }

        private string GenerarTokenSesionPropietario(PropietarioPlataforma propietario)
        {
            var datosToken = new DatosTokenSesion
            {
                UsuarioId = propietario.Id,
                EmpresaId = 0,
                NombreUsuario = propietario.NombreUsuario,
                VersionSesion = propietario.VersionSesion > 0 ? propietario.VersionSesion : 1,
                DispositivoId = propietario.DispositivoSesionActivaId,
                EsPropietarioPlataforma = true,
                ExpiraUnix = DateTimeOffset.UtcNow.AddHours(20).ToUnixTimeSeconds()
            };
            return $"v1.{_protectorToken.Protect(JsonSerializer.Serialize(datosToken))}";
        }

        private static string NormalizarDispositivoId(string? dispositivoId)
        {
            var limpio = dispositivoId?.Trim();
            if (string.IsNullOrWhiteSpace(limpio))
            {
                return $"disp-{Guid.NewGuid():N}"[..32];
            }
            return limpio.Length > 64 ? limpio[..64] : limpio;
        }

        private static string NormalizarEtiquetaDispositivo(string? etiqueta)
        {
            var limpio = etiqueta?.Trim();
            if (string.IsNullOrWhiteSpace(limpio))
            {
                return "Navegador web";
            }
            return limpio.Length > 120 ? limpio[..120] : limpio;
        }

        private static void ValidarDispositivoUnicoUsuario(
            UsuarioSistema usuario,
            string dispositivoIdEntrante,
            DateTimeOffset ahoraUtc)
        {
            if (string.IsNullOrWhiteSpace(usuario.DispositivoSesionActivaId))
            {
                return;
            }

            if (string.Equals(usuario.DispositivoSesionActivaId, dispositivoIdEntrante, StringComparison.Ordinal))
            {
                return;
            }

            if (usuario.UltimaActividadSesionUtc.HasValue
                && (ahoraUtc - usuario.UltimaActividadSesionUtc.Value) < TimeSpan.FromHours(20))
            {
                throw new SesionActivaEnOtroDispositivoException(
                    usuario.EtiquetaDispositivoActivo,
                    usuario.UltimaActividadSesionUtc);
            }
        }

        private static void ValidarDispositivoUnicoPropietario(
            PropietarioPlataforma propietario,
            string dispositivoIdEntrante,
            DateTimeOffset ahoraUtc)
        {
            if (string.IsNullOrWhiteSpace(propietario.DispositivoSesionActivaId))
            {
                return;
            }

            if (string.Equals(propietario.DispositivoSesionActivaId, dispositivoIdEntrante, StringComparison.Ordinal))
            {
                return;
            }

            if (propietario.UltimaActividadSesionUtc.HasValue
                && (ahoraUtc - propietario.UltimaActividadSesionUtc.Value) < TimeSpan.FromHours(20))
            {
                throw new SesionActivaEnOtroDispositivoException(
                    propietario.EtiquetaDispositivoActivo,
                    propietario.UltimaActividadSesionUtc);
            }
        }

        private static string CalcularHashSha256(string texto)
        {
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(texto));
            return Convert.ToHexString(bytes);
        }

        private async Task RevocarAccesosRapidosUsuarioAsync(int usuarioSistemaId)
        {
            var activos = await _contexto.AccesosRapidosDispositivo
                .Where(a => a.UsuarioSistemaId == usuarioSistemaId && !a.Revocado)
                .ToListAsync();
            foreach (var acceso in activos)
            {
                acceso.Revocado = true;
            }
        }

        private async Task RevocarAccesosRapidosPropietarioAsync(int propietarioId)
        {
            var activos = await _contexto.AccesosRapidosDispositivo
                .Where(a => a.PropietarioPlataformaId == propietarioId && !a.Revocado)
                .ToListAsync();
            foreach (var acceso in activos)
            {
                acceso.Revocado = true;
            }
        }

        private static RespuestaLoginDto ConstruirRespuestaLoginPropietario(
            PropietarioPlataforma propietario,
            string token)
        {
            return new RespuestaLoginDto
            {
                Token = token,
                Id = propietario.Id,
                EmpresaId = 0,
                NombreEmpresa = string.Empty,
                CodigoColiseo = string.Empty,
                NombreUsuario = propietario.NombreUsuario,
                NombreCompleto = propietario.NombreCompleto,
                CorreoElectronico = propietario.CorreoElectronico,
                FotoPerfilUrl = propietario.FotoPerfilUrl,
                ProveedorAutenticacion = propietario.ProveedorAutenticacion,
                Rol = RolUsuario.PropietarioPlataforma
            };
        }

        private static UsuarioSistema ConstruirUsuarioVirtualPropietario(PropietarioPlataforma propietario)
        {
            return new UsuarioSistema
            {
                Id = propietario.Id,
                EmpresaId = 0,
                NombreUsuario = propietario.NombreUsuario,
                NombreCompleto = propietario.NombreCompleto,
                DocumentoIdentidad = propietario.DocumentoIdentidad,
                Telefono = propietario.Telefono,
                CorreoElectronico = propietario.CorreoElectronico,
                ClerkUsuarioId = propietario.ClerkUsuarioId,
                ProveedorAutenticacion = propietario.ProveedorAutenticacion,
                FotoPerfilUrl = propietario.FotoPerfilUrl,
                Rol = RolUsuario.PropietarioPlataforma,
                Activo = propietario.Activo,
                VersionSesion = propietario.VersionSesion,
                DispositivoSesionActivaId = propietario.DispositivoSesionActivaId,
                NombreEmpresa = string.Empty,
                CodigoAccesoEmpresa = string.Empty
            };
        }

        private static UsuarioDto MapearPropietarioAUsuarioDto(PropietarioPlataforma propietario)
        {
            return new UsuarioDto
            {
                Id = propietario.Id,
                EmpresaId = 0,
                NombreUsuario = propietario.NombreUsuario,
                NombreCompleto = propietario.NombreCompleto,
                DocumentoIdentidad = propietario.DocumentoIdentidad,
                Telefono = propietario.Telefono,
                CorreoElectronico = propietario.CorreoElectronico,
                FotoPerfilUrl = propietario.FotoPerfilUrl,
                ProveedorAutenticacion = propietario.ProveedorAutenticacion,
                Rol = RolUsuario.PropietarioPlataforma,
                Activo = propietario.Activo,
                FechaCreacion = propietario.FechaCreacion.UtcDateTime,
                UltimoAcceso = propietario.UltimoAcceso?.UtcDateTime,
                TieneCodigoRecuperacionVigente = !string.IsNullOrWhiteSpace(propietario.CodigoRecuperacionHash)
                    && propietario.CodigoRecuperacionExpira.HasValue
                    && propietario.CodigoRecuperacionExpira.Value > DateTimeOffset.UtcNow
            };
        }

        private void PrecalentarCachePropietarioSesion(PropietarioPlataforma propietario)
        {
            var clave = ObtenerClaveCachePropietario(propietario.Id, propietario.NombreUsuario, propietario.VersionSesion);
            _memoria.Set(clave, ConstruirUsuarioVirtualPropietario(propietario), TimeSpan.FromSeconds(45));
        }

        private static string ObtenerClaveCachePropietario(int propietarioId, string nombreUsuario, int versionSesion)
        {
            return $"sesion-propietario-plataforma:{propietarioId}:{nombreUsuario}:v{versionSesion}";
        }

        private static RespuestaLoginDto ConstruirRespuestaLogin(
            UsuarioSistema usuario,
            EmpresaColiseo? empresa,
            string token)
        {
            return new RespuestaLoginDto
            {
                Token = token,
                Id = usuario.Id,
                EmpresaId = empresa?.Id ?? usuario.EmpresaId,
                NombreEmpresa = empresa?.NombreComercial ?? "Sin coliseo asignado",
                CodigoColiseo = empresa?.CodigoAcceso ?? string.Empty,
                NombreUsuario = usuario.NombreUsuario,
                NombreCompleto = usuario.NombreCompleto,
                CorreoElectronico = usuario.CorreoElectronico,
                FotoPerfilUrl = usuario.FotoPerfilUrl,
                ProveedorAutenticacion = usuario.ProveedorAutenticacion,
                Rol = usuario.Rol
            };
        }

        public async Task<object?> ObtenerEstadoUsuarioComunAsync(int usuarioId)
        {
            var usuario = await _contexto.UsuariosSistema
                .IgnoreQueryFilters()
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == usuarioId);

            if (usuario is null)
            {
                return null;
            }

            var contactoSoporte = await ObtenerContactoSoporteAsync();

            return new
            {
                usuario.Id,
                usuario.NombreUsuario,
                usuario.NombreCompleto,
                usuario.CorreoElectronico,
                usuario.DocumentoIdentidad,
                usuario.Telefono,
                Rol = usuario.Rol.ToString(),
                RolEtiqueta = JerarquiaRoles.ObtenerEtiquetaRol(usuario.Rol),
                EsUsuarioComun = usuario.Rol == RolUsuario.UsuarioComun,
                usuario.QuiereSerDuenio,
                usuario.NotaSolicitudDuenio,
                usuario.FechaSolicitudDuenioUtc,
                usuario.NombreComercialSolicitudDuenio,
                usuario.CiudadSolicitudDuenio,
                usuario.RucSolicitudDuenio,
                usuario.TelefonoEmpresaSolicitudDuenio,
                usuario.MotivoRechazoSolicitudDuenio,
                WhatsappSoporte = contactoSoporte.TelefonoWhatsapp,
                CorreoSoporte = contactoSoporte.CorreoSoporte
            };
        }

        public async Task<object?> ActualizarSolicitudDuenioAsync(
            int usuarioId,
            PeticionActualizarSolicitudDuenioDto peticion)
        {
            var usuario = await _contexto.UsuariosSistema
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(u => u.Id == usuarioId);

            if (usuario is null)
            {
                return null;
            }

            if (usuario.Rol != RolUsuario.UsuarioComun)
            {
                throw new InvalidOperationException("Tu cuenta ya cuenta con un rol asignado dentro de un coliseo.");
            }

            var documento = peticion.DocumentoIdentidad.Trim();
            if (!RegexDniPeruano.IsMatch(documento))
            {
                throw new InvalidOperationException("El DNI debe tener exactamente 8 dígitos.");
            }

            var telefono = peticion.Telefono.Trim();
            if (!RegexCelularPeruano.IsMatch(telefono))
            {
                throw new InvalidOperationException("El celular debe tener 9 dígitos e iniciar con 9.");
            }

            var nombreComercial = peticion.NombreComercial.Trim();
            if (nombreComercial.Length < 3 || nombreComercial.Length > 150)
            {
                throw new InvalidOperationException("El nombre del coliseo debe tener entre 3 y 150 caracteres.");
            }

            var ciudad = string.IsNullOrWhiteSpace(peticion.Ciudad) ? "Lima" : peticion.Ciudad.Trim();
            if (ciudad.Length > 80)
            {
                throw new InvalidOperationException("La ciudad no puede superar los 80 caracteres.");
            }

            var ruc = string.IsNullOrWhiteSpace(peticion.Ruc) ? null : peticion.Ruc.Trim();
            if (ruc is not null && !RegexRucPeruano.IsMatch(ruc))
            {
                throw new InvalidOperationException("El RUC debe tener exactamente 11 dígitos.");
            }

            var telefonoEmpresa = string.IsNullOrWhiteSpace(peticion.TelefonoEmpresa)
                ? null
                : peticion.TelefonoEmpresa.Trim();
            if (telefonoEmpresa is not null && !RegexCelularPeruano.IsMatch(telefonoEmpresa))
            {
                throw new InvalidOperationException("El celular de contacto debe tener 9 dígitos e iniciar con 9.");
            }

            var notaLimpia = string.IsNullOrWhiteSpace(peticion.NotaSolicitudDuenio)
                ? null
                : peticion.NotaSolicitudDuenio.Trim();

            usuario.DocumentoIdentidad = documento;
            usuario.Telefono = telefono;
            usuario.QuiereSerDuenio = true;
            usuario.NotaSolicitudDuenio = notaLimpia;
            usuario.FechaSolicitudDuenioUtc = DateTimeOffset.UtcNow;
            usuario.NombreComercialSolicitudDuenio = nombreComercial;
            usuario.CiudadSolicitudDuenio = ciudad;
            usuario.RucSolicitudDuenio = ruc;
            usuario.TelefonoEmpresaSolicitudDuenio = telefonoEmpresa;
            usuario.MotivoRechazoSolicitudDuenio = null;
            await _contexto.SaveChangesAsync();

            return await ObtenerEstadoUsuarioComunAsync(usuarioId);
        }

        private async Task<(string? TelefonoWhatsapp, string? CorreoSoporte)> ObtenerContactoSoporteAsync()
        {
            var configuracion = await _contexto.ConfiguracionesPlataforma
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == 1);

            var telefonoWhatsapp = configuracion is null
                ? _configuracion["Seguridad:WhatsappSoportePlataforma"]?.Trim()
                : configuracion.TelefonoWhatsapp;

            return (
                string.IsNullOrWhiteSpace(telefonoWhatsapp) ? null : telefonoWhatsapp,
                string.IsNullOrWhiteSpace(configuracion?.CorreoSoporte)
                    ? null
                    : configuracion.CorreoSoporte);
        }

        private static UsuarioDto MapearUsuarioDto(UsuarioSistema usuario)
        {
            return new UsuarioDto
            {
                Id = usuario.Id,
                EmpresaId = usuario.EmpresaId,
                NombreUsuario = usuario.NombreUsuario,
                NombreCompleto = usuario.NombreCompleto,
                DocumentoIdentidad = usuario.DocumentoIdentidad,
                Telefono = usuario.Telefono,
                CorreoElectronico = usuario.CorreoElectronico,
                FotoPerfilUrl = usuario.FotoPerfilUrl,
                ProveedorAutenticacion = usuario.ProveedorAutenticacion,
                Rol = usuario.Rol,
                Activo = usuario.Activo,
                FechaCreacion = usuario.FechaCreacion,
                UltimoAcceso = usuario.UltimoAcceso,
                TieneCodigoRecuperacionVigente = !string.IsNullOrWhiteSpace(usuario.CodigoRecuperacionHash)
                    && usuario.CodigoRecuperacionExpira.HasValue
                    && usuario.CodigoRecuperacionExpira.Value > DateTime.UtcNow
            };
        }

        private async Task<RespuestaLoginDto> CrearEmpresaYDuenioAsync(
            DatosEmpresaDuenioValidados datos,
            string? razonSocial,
            string? direccion,
            string? correoEmpresa,
            string nombreUsuarioDuenio,
            string claveDuenio,
            string? clerkUsuarioId,
            string proveedorAutenticacion,
            string? fotoPerfilUrl,
            string? dispositivoId = null,
            string? etiquetaDispositivo = null)
        {
            CrearHashClave(claveDuenio, out var claveHash, out var claveSalt);
            var dispositivoNormalizado = !string.IsNullOrWhiteSpace(dispositivoId)
                ? NormalizarDispositivoId(dispositivoId)
                : null;
            var etiquetaNormalizada = !string.IsNullOrWhiteSpace(dispositivoNormalizado)
                ? NormalizarEtiquetaDispositivo(etiquetaDispositivo)
                : null;

            for (var intento = 0; intento < 3; intento++)
            {
                var codigoAcceso = await GenerarCodigoAccesoUnicoAsync();
                var usarTransaccion = _contexto.Database.IsRelational()
                    && _contexto.Database.CurrentTransaction is null;
                await using var transaccion = usarTransaccion
                    ? await _contexto.Database.BeginTransactionAsync()
                    : null;

                try
                {
                    var nuevaEmpresa = new EmpresaColiseo
                    {
                        CodigoAcceso = codigoAcceso,
                        NombreComercial = datos.NombreComercial,
                        RazonSocial = razonSocial,
                        Ruc = datos.Ruc,
                        Ciudad = datos.Ciudad,
                        Direccion = direccion,
                        Telefono = datos.TelefonoEmpresa,
                        CorreoContacto = correoEmpresa,
                        Activa = true,
                        FechaRegistro = DateTimeOffset.UtcNow
                    };

                    _contexto.EmpresasColiseo.Add(nuevaEmpresa);
                    await _contexto.SaveChangesAsync();

                    var ahoraUtc = DateTime.UtcNow;
                    var ahoraOffsetUtc = new DateTimeOffset(ahoraUtc, TimeSpan.Zero);

                    var nuevoDuenio = new UsuarioSistema
                    {
                        EmpresaId = nuevaEmpresa.Id,
                        NombreUsuario = nombreUsuarioDuenio,
                        NombreCompleto = datos.NombreCompletoDuenio,
                        DocumentoIdentidad = datos.DocumentoDuenio,
                        Telefono = datos.TelefonoDuenio,
                        CorreoElectronico = correoEmpresa,
                        ClerkUsuarioId = clerkUsuarioId,
                        ProveedorAutenticacion = proveedorAutenticacion,
                        FotoPerfilUrl = fotoPerfilUrl,
                        ClaveHash = claveHash,
                        ClaveSalt = claveSalt,
                        Rol = RolUsuario.Duenio,
                        Activo = true,
                        DispositivoSesionActivaId = dispositivoNormalizado,
                        EtiquetaDispositivoActivo = etiquetaNormalizada,
                        UltimaActividadSesionUtc = dispositivoNormalizado is not null ? ahoraOffsetUtc : null,
                        FechaCreacion = ahoraUtc,
                        UltimoAcceso = ahoraUtc
                    };

                    _contexto.UsuariosSistema.Add(nuevoDuenio);
                    await _contexto.SaveChangesAsync();

                    var registroDuenioEmpresa = new DuenioEmpresa
                    {
                        EmpresaId = nuevaEmpresa.Id,
                        UsuarioSistemaId = nuevoDuenio.Id,
                        NombreUsuario = nuevoDuenio.NombreUsuario,
                        NombreCompleto = nuevoDuenio.NombreCompleto,
                        CorreoElectronico = nuevoDuenio.CorreoElectronico,
                        DocumentoIdentidad = nuevoDuenio.DocumentoIdentidad,
                        Telefono = nuevoDuenio.Telefono,
                        ClerkUsuarioId = nuevoDuenio.ClerkUsuarioId,
                        ProveedorAutenticacion = nuevoDuenio.ProveedorAutenticacion,
                        FotoPerfilUrl = nuevoDuenio.FotoPerfilUrl,
                        Activo = true,
                        FechaRegistro = ahoraOffsetUtc,
                        UltimoAcceso = ahoraOffsetUtc
                    };

                    _contexto.DueniosEmpresa.Add(registroDuenioEmpresa);
                    await _contexto.SaveChangesAsync();

                    if (transaccion is not null)
                    {
                        await transaccion.CommitAsync();
                    }

                    PrecalentarCacheUsuarioSesion(nuevoDuenio, nuevaEmpresa);
                    var token = GenerarTokenSesion(nuevoDuenio);
                    return ConstruirRespuestaLogin(nuevoDuenio, nuevaEmpresa, token);
                }
                catch (DbUpdateException ex) when (
                    intento < 2
                    && ex.InnerException is Npgsql.PostgresException pgEx
                    && pgEx.SqlState == "23505"
                    && string.Equals(pgEx.ConstraintName, "IX_EmpresasColiseo_CodigoAcceso", StringComparison.OrdinalIgnoreCase))
                {
                    if (transaccion is not null)
                    {
                        await transaccion.RollbackAsync();
                    }
                    _contexto.ChangeTracker.Clear();
                }
            }

            throw new InvalidOperationException("No se pudo generar un código único para el coliseo. Intenta nuevamente.");
        }

        private void PrecalentarCacheUsuarioSesion(UsuarioSistema usuario, EmpresaColiseo? empresa)
        {
            var claveCache = ObtenerClaveCacheUsuario(usuario.EmpresaId, usuario.Id, usuario.NombreUsuario, usuario.VersionSesion);
            var instantanea = new UsuarioSistema
            {
                Id = usuario.Id,
                EmpresaId = usuario.EmpresaId,
                NombreUsuario = usuario.NombreUsuario,
                NombreCompleto = usuario.NombreCompleto,
                DocumentoIdentidad = usuario.DocumentoIdentidad,
                Telefono = usuario.Telefono,
                CorreoElectronico = usuario.CorreoElectronico,
                ClerkUsuarioId = usuario.ClerkUsuarioId,
                ProveedorAutenticacion = usuario.ProveedorAutenticacion,
                FotoPerfilUrl = usuario.FotoPerfilUrl,
                Rol = usuario.Rol,
                Activo = usuario.Activo,
                SuspendidoPorPlataforma = usuario.SuspendidoPorPlataforma,
                VersionSesion = usuario.VersionSesion,
                DispositivoSesionActivaId = usuario.DispositivoSesionActivaId,
                NombreEmpresa = empresa?.NombreComercial ?? "Sin coliseo asignado",
                CodigoAccesoEmpresa = empresa?.CodigoAcceso ?? string.Empty
            };
            _memoria.Set(claveCache, instantanea, TimeSpan.FromSeconds(60));
        }

        private static string ConstruirNombreColiseoInicial(string nombreDuenio)
        {
            var limpio = nombreDuenio?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(limpio)
                || string.Equals(limpio, "Propietario de Coliseo", StringComparison.OrdinalIgnoreCase))
            {
                return "Mi Coliseo";
            }

            var primerNombre = limpio.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? limpio;
            var candidato = $"Coliseo de {primerNombre}";
            return candidato.Length <= 150 ? candidato : candidato[..150];
        }

        private static DatosEmpresaDuenioValidados ValidarDatosEmpresaYDuenio(
            string? nombreComercialEntrada,
            string? ciudadEntrada,
            string? rucEntrada,
            string? telefonoEmpresaEntrada,
            string? nombreCompletoDuenioEntrada,
            string? documentoDuenioEntrada,
            string? telefonoDuenioEntrada)
        {
            var nombreComercial = nombreComercialEntrada?.Trim() ?? string.Empty;
            if (nombreComercial.Length < 3 || nombreComercial.Length > 150)
            {
                throw new InvalidOperationException("El nombre del coliseo o empresa debe tener entre 3 y 150 caracteres.");
            }

            var ciudad = string.IsNullOrWhiteSpace(ciudadEntrada) ? "Lima" : ciudadEntrada.Trim();
            if (ciudad.Length > 80)
            {
                throw new InvalidOperationException("La ciudad no puede superar los 80 caracteres.");
            }

            var ruc = NormalizarOpcional(rucEntrada);
            if (ruc is not null && !RegexRucPeruano.IsMatch(ruc))
            {
                throw new InvalidOperationException("El RUC debe tener exactamente 11 dígitos numéricos.");
            }

            var telefonoEmpresa = NormalizarOpcional(telefonoEmpresaEntrada);
            if (telefonoEmpresa is not null && !RegexCelularPeruano.IsMatch(telefonoEmpresa))
            {
                throw new InvalidOperationException("El teléfono de la empresa debe tener 9 dígitos e iniciar con 9.");
            }

            var nombreCompletoDuenio = nombreCompletoDuenioEntrada?.Trim() ?? string.Empty;
            if (nombreCompletoDuenio.Length < 3 || nombreCompletoDuenio.Length > 120)
            {
                throw new InvalidOperationException("El nombre completo del dueño debe tener entre 3 y 120 caracteres.");
            }

            var documentoDuenio = NormalizarOpcional(documentoDuenioEntrada);
            if (documentoDuenio is not null && !RegexDniPeruano.IsMatch(documentoDuenio) && !RegexRucPeruano.IsMatch(documentoDuenio))
            {
                throw new InvalidOperationException("El documento del dueño debe ser un DNI de 8 dígitos o RUC de 11 dígitos.");
            }

            var telefonoDuenio = NormalizarOpcional(telefonoDuenioEntrada);
            if (telefonoDuenio is not null && !RegexCelularPeruano.IsMatch(telefonoDuenio))
            {
                throw new InvalidOperationException("El celular del dueño debe tener 9 dígitos e iniciar con 9.");
            }

            return new DatosEmpresaDuenioValidados(
                nombreComercial,
                ciudad,
                ruc,
                telefonoEmpresa,
                nombreCompletoDuenio,
                documentoDuenio,
                telefonoDuenio);
        }

        private async Task<ClaimsPrincipal> ValidarTokenClerkAsync(string tokenClerk)
        {
            var manejadorJwt = new JwtSecurityTokenHandler { MapInboundClaims = false };
            if (!manejadorJwt.CanReadToken(tokenClerk))
            {
                throw new UnauthorizedAccessException("El formato del token de Clerk no es válido.");
            }

            JwtSecurityToken jwtLeido;
            try
            {
                jwtLeido = manejadorJwt.ReadJwtToken(tokenClerk);
            }
            catch (Exception)
            {
                throw new UnauthorizedAccessException("No se pudo interpretar el token de Clerk.");
            }

            var emisorEfectivo = ResolverEmisorClerkValido(jwtLeido.Issuer);
            var audienciaConfigurada = NormalizarOpcional(_configuracion["Clerk:AudienciaPermitida"]);

            var claves = await ObtenerClavesJwksClerkAsync(emisorEfectivo, forzarRecarga: false);
            try
            {
                var principalValidado = ValidarJwtConClaves(manejadorJwt, tokenClerk, emisorEfectivo, audienciaConfigurada, claves);
                ValidarParteAutorizadaClerk(principalValidado, audienciaConfigurada);
                return principalValidado;
            }
            catch (Exception ex) when (ex is SecurityTokenInvalidSignatureException or SecurityTokenSignatureKeyNotFoundException)
            {
                // Si Clerk rotó llaves recientemente, invalidamos caché y reintentamos una vez.
                var clavesFrescas = await ObtenerClavesJwksClerkAsync(emisorEfectivo, forzarRecarga: true);
                try
                {
                    var principalValidado = ValidarJwtConClaves(manejadorJwt, tokenClerk, emisorEfectivo, audienciaConfigurada, clavesFrescas);
                    ValidarParteAutorizadaClerk(principalValidado, audienciaConfigurada);
                    return principalValidado;
                }
                catch (SecurityTokenException)
                {
                    throw new UnauthorizedAccessException("La firma del token de Clerk no es válida o expiró.");
                }
            }
            catch (SecurityTokenException)
            {
                throw new UnauthorizedAccessException("La sesión de Clerk expiró o no es válida.");
            }
        }

        private static ClaimsPrincipal ValidarJwtConClaves(
            JwtSecurityTokenHandler manejadorJwt,
            string tokenClerk,
            string emisorEfectivo,
            string? audienciaConfigurada,
            IList<SecurityKey> claves)
        {
            var parametros = new TokenValidationParameters
            {
                ValidateIssuerSigningKey = true,
                IssuerSigningKeys = claves,
                ValidateIssuer = true,
                ValidIssuer = emisorEfectivo,
                ValidateLifetime = true,
                ClockSkew = TimeSpan.FromMinutes(2),
                ValidateAudience = !string.IsNullOrWhiteSpace(audienciaConfigurada),
                ValidAudience = audienciaConfigurada
            };

            return manejadorJwt.ValidateToken(tokenClerk, parametros, out _);
        }

        private void ValidarParteAutorizadaClerk(ClaimsPrincipal principal, string? audienciaConfigurada)
        {
            if (_entorno.IsDevelopment() || !string.IsNullOrWhiteSpace(audienciaConfigurada))
            {
                return;
            }

            var permitidos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var urlFrontend = NormalizarOpcional(_configuracion["Aplicacion:UrlFrontend"]);
            if (urlFrontend is not null && Uri.TryCreate(urlFrontend, UriKind.Absolute, out var uriFront))
            {
                permitidos.Add(uriFront.GetLeftPart(UriPartial.Authority));
            }

            var origenesCors = _configuracion.GetSection("Seguridad:OrigenesPermitidosCors").Get<string[]>() ?? [];
            foreach (var origen in origenesCors)
            {
                if (!string.IsNullOrWhiteSpace(origen) && Uri.TryCreate(origen.Trim(), UriKind.Absolute, out var uriOrigen))
                {
                    permitidos.Add(uriOrigen.GetLeftPart(UriPartial.Authority));
                }
            }

            var azp = NormalizarOpcional(ObtenerValorClaim(principal, "azp"));
            if (permitidos.Count > 0 && azp is not null)
            {
                var azpAuthority = Uri.TryCreate(azp, UriKind.Absolute, out var uriAzp)
                    ? uriAzp.GetLeftPart(UriPartial.Authority)
                    : azp.TrimEnd('/');
                if (!permitidos.Contains(azpAuthority))
                {
                    throw new UnauthorizedAccessException("El token de Clerk no fue emitido para esta aplicación.");
                }
            }
            else if (string.IsNullOrWhiteSpace(audienciaConfigurada) && azp is null)
            {
                throw new UnauthorizedAccessException("La sesión de Google / Clerk no corresponde a un origen autorizado.");
            }
        }

        private string ResolverEmisorClerkValido(string? emisorToken)
        {
            var emisorConfigurado = NormalizarOpcional(_configuracion["Clerk:DominioEmisor"])?.TrimEnd('/');
            if (emisorConfigurado is not null)
            {
                if (!Uri.TryCreate(emisorConfigurado, UriKind.Absolute, out var uriConfig) || uriConfig.Scheme != Uri.UriSchemeHttps)
                {
                    throw new InvalidOperationException("La integración con Google / Clerk no está configurada correctamente.");
                }
                return emisorConfigurado;
            }

            if (!_entorno.IsDevelopment())
            {
                throw new InvalidOperationException("El inicio de sesión con Google / Clerk no está habilitado en este entorno.");
            }

            var emisorLimpio = NormalizarOpcional(emisorToken)?.TrimEnd('/');
            if (emisorLimpio is null
                || !Uri.TryCreate(emisorLimpio, UriKind.Absolute, out var uriToken)
                || uriToken.Scheme != Uri.UriSchemeHttps)
            {
                throw new UnauthorizedAccessException("El emisor de sesión no es válido.");
            }

            var host = uriToken.Host.ToLowerInvariant();
            var esDominioClerkDesarrollo = host.EndsWith(".clerk.accounts.dev", StringComparison.Ordinal)
                || host.EndsWith(".clerk.accounts.lcl.dev", StringComparison.Ordinal);

            if (!esDominioClerkDesarrollo)
            {
                throw new UnauthorizedAccessException("El emisor de sesión no pertenece a un dominio de autenticación permitido.");
            }

            return emisorLimpio;
        }

        public async Task PrecalentarJwksClerkAsync()
        {
            var emisorConfigurado = NormalizarOpcional(_configuracion["Clerk:DominioEmisor"])?.TrimEnd('/');
            if (emisorConfigurado is null)
            {
                return;
            }

            try
            {
                var emisorValido = ResolverEmisorClerkValido(emisorConfigurado);
                await ObtenerClavesJwksClerkAsync(emisorValido, forzarRecarga: false);
            }
            catch
            {
                // El precalentamiento es opcional y nunca debe bloquear el arranque de la API.
            }
        }

        private async Task<IList<SecurityKey>> ObtenerClavesJwksClerkAsync(string emisorEfectivo, bool forzarRecarga)
        {
            var claveCache = $"clerk-jwks:{emisorEfectivo}";
            if (!forzarRecarga && _memoria.TryGetValue(claveCache, out IList<SecurityKey>? clavesEnCache) && clavesEnCache is not null)
            {
                return clavesEnCache;
            }

            await SemaforoJwks.WaitAsync();
            try
            {
                if (!forzarRecarga && _memoria.TryGetValue(claveCache, out clavesEnCache) && clavesEnCache is not null)
                {
                    return clavesEnCache;
                }

                var cliente = _fabricaHttp.CreateClient();
                cliente.Timeout = TimeSpan.FromSeconds(5);

                string jsonJwks;
                try
                {
                    jsonJwks = await cliente.GetStringAsync($"{emisorEfectivo}/.well-known/jwks.json");
                }
                catch (Exception)
                {
                    throw new InvalidOperationException("No se pudo conectar con Clerk para verificar la identidad del usuario.");
                }

                var jwks = new JsonWebKeySet(jsonJwks);
                var claves = jwks.GetSigningKeys();
                if (claves.Count == 0)
                {
                    throw new UnauthorizedAccessException("No se encontraron llaves públicas válidas en Clerk.");
                }

                _memoria.Set(claveCache, claves, TimeSpan.FromHours(12));
                return claves;
            }
            finally
            {
                SemaforoJwks.Release();
            }
        }

        private static string? ObtenerValorClaim(ClaimsPrincipal principal, params string[] tipos)
        {
            foreach (var tipo in tipos)
            {
                var valor = principal.FindFirst(tipo)?.Value;
                if (!string.IsNullOrWhiteSpace(valor))
                {
                    return valor.Trim();
                }
            }
            return null;
        }

        private static string? NormalizarCorreo(string? correo)
        {
            var limpio = NormalizarOpcional(correo);
            return limpio?.ToLowerInvariant();
        }

        private static string? NormalizarUrlFoto(string? url)
        {
            var limpio = NormalizarOpcional(url);
            if (limpio is null || limpio.Length > 500)
            {
                return null;
            }
            return Uri.TryCreate(limpio, UriKind.Absolute, out var uri)
                && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
                ? limpio
                : null;
        }

        private static string ObtenerNombreDesdeClaims(ClaimsPrincipal principal, string? correo)
        {
            var nombre = ObtenerValorClaim(principal, "name", "full_name", ClaimTypes.Name);
            if (!string.IsNullOrWhiteSpace(nombre))
            {
                return nombre.Length > 120 ? nombre[..120] : nombre;
            }

            var nombres = ObtenerValorClaim(principal, "given_name", ClaimTypes.GivenName);
            var apellidos = ObtenerValorClaim(principal, "family_name", ClaimTypes.Surname);
            var combinado = string.Join(" ", new[] { nombres, apellidos }.Where(s => !string.IsNullOrWhiteSpace(s))).Trim();
            if (combinado.Length >= 3)
            {
                return combinado.Length > 120 ? combinado[..120] : combinado;
            }

            if (!string.IsNullOrWhiteSpace(correo))
            {
                var parteLocal = correo.Split('@')[0];
                if (parteLocal.Length >= 3)
                {
                    return parteLocal.Length > 120 ? parteLocal[..120] : parteLocal;
                }
            }

            return "Propietario de Coliseo";
        }

        private static string GenerarNombreUsuarioClerk(string? correo, string nombreCompleto, string clerkId)
        {
            var baseCandidata = !string.IsNullOrWhiteSpace(correo)
                ? correo.Split('@')[0]
                : nombreCompleto;

            var limpio = RegexCaracteresNoUsuario.Replace(
                baseCandidata.Trim().ToLowerInvariant().Replace(' ', '.'),
                string.Empty).Trim('.');

            if (limpio.Length < 3)
            {
                var sufijo = clerkId.Length >= 6 ? clerkId[^6..].ToLowerInvariant() : "coliseo";
                limpio = $"duenio.{RegexCaracteresNoUsuario.Replace(sufijo, string.Empty)}";
            }

            if (limpio.Length > 34)
            {
                limpio = limpio[..34].Trim('.');
            }

            if (!RegexNombreUsuario.IsMatch(limpio))
            {
                return $"duenio.{RandomNumberGenerator.GetInt32(1000, 9999)}";
            }

            return limpio;
        }

        private static string GenerarSegmentoSeguro(int longitud)
        {
            var buffer = new char[longitud];
            for (var i = 0; i < longitud; i++)
            {
                buffer[i] = AlfabetoCodigoColiseo[RandomNumberGenerator.GetInt32(AlfabetoCodigoColiseo.Length)];
            }
            return new string(buffer);
        }

        private async Task<string> GenerarCodigoAccesoUnicoAsync()
        {
            for (var intento = 0; intento < 20; intento++)
            {
                var buffer = new char[5];
                for (var i = 0; i < buffer.Length; i++)
                {
                    buffer[i] = AlfabetoCodigoColiseo[RandomNumberGenerator.GetInt32(AlfabetoCodigoColiseo.Length)];
                }

                var candidato = $"COL-{new string(buffer)}";
                var existe = await _contexto.EmpresasColiseo
                    .AsNoTracking()
                    .AnyAsync(e => e.CodigoAcceso == candidato);

                if (!existe)
                {
                    return candidato;
                }
            }

            throw new InvalidOperationException("No se pudo generar un código único para la empresa. Intente nuevamente.");
        }

        private static string? NormalizarOpcional(string? valor)
        {
            return string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
        }

        private static void ValidarContactoUsuario(
            string? documentoIdentidad,
            string? telefono,
            out string? docLimpio,
            out string? telLimpio)
        {
            docLimpio = NormalizarOpcional(documentoIdentidad);
            if (docLimpio is not null && !RegexDniPeruano.IsMatch(docLimpio) && !RegexRucPeruano.IsMatch(docLimpio))
            {
                throw new InvalidOperationException("El documento debe ser un DNI de 8 dígitos o RUC de 11 dígitos.");
            }

            telLimpio = NormalizarOpcional(telefono);
            if (telLimpio is not null && !RegexCelularPeruano.IsMatch(telLimpio))
            {
                throw new InvalidOperationException("El celular debe tener 9 dígitos e iniciar con 9.");
            }
        }

        public void InvalidarCacheSesionUsuario(int empresaId, int usuarioId, string nombreUsuario, int versionSesion)
        {
            _memoria.Remove(ObtenerClaveCacheUsuario(empresaId, usuarioId, nombreUsuario, versionSesion));
        }

        public static string ObtenerClaveCacheUsuario(int empresaId, int usuarioId, string nombreUsuario, int versionSesion)
        {
            return $"sesion-usuario:{empresaId}:{usuarioId}:{nombreUsuario}:v{versionSesion}";
        }

        private const string PrefijoHashPbkdf2 = "pbkdf2$";
        private const int IteracionesPbkdf2 = 100_000;

        public static void CrearHashClaveSeguro(string clave, out string claveHash, out string claveSalt)
        {
            CrearHashClave(clave, out claveHash, out claveSalt);
        }

        private static void CrearHashClave(string clave, out string claveHash, out string claveSalt)
        {
            var saltBytes = RandomNumberGenerator.GetBytes(32);
            var hashBytes = Rfc2898DeriveBytes.Pbkdf2(
                Encoding.UTF8.GetBytes(clave),
                saltBytes,
                IteracionesPbkdf2,
                HashAlgorithmName.SHA512,
                64);
            claveSalt = Convert.ToBase64String(saltBytes);
            claveHash = $"{PrefijoHashPbkdf2}{Convert.ToBase64String(hashBytes)}";
        }

        private static bool VerificarClave(string clave, string hashAlmacenado, string saltAlmacenado)
        {
            if (string.IsNullOrEmpty(clave)
                || string.IsNullOrWhiteSpace(hashAlmacenado)
                || string.IsNullOrWhiteSpace(saltAlmacenado))
            {
                return false;
            }

            try
            {
                var saltBytes = Convert.FromBase64String(saltAlmacenado);
                if (hashAlmacenado.StartsWith(PrefijoHashPbkdf2, StringComparison.Ordinal))
                {
                    var hashEsperado = Convert.FromBase64String(hashAlmacenado[PrefijoHashPbkdf2.Length..]);
                    var hashCalculado = Rfc2898DeriveBytes.Pbkdf2(
                        Encoding.UTF8.GetBytes(clave),
                        saltBytes,
                        IteracionesPbkdf2,
                        HashAlgorithmName.SHA512,
                        hashEsperado.Length);
                    return CryptographicOperations.FixedTimeEquals(hashCalculado, hashEsperado);
                }

                // Compatibilidad retroactiva con cuentas existentes que usaban HMACSHA512
                var hashLegacyEsperado = Convert.FromBase64String(hashAlmacenado);
                using var hmac = new HMACSHA512(saltBytes);
                var hashLegacyCalculado = hmac.ComputeHash(Encoding.UTF8.GetBytes(clave));
                return CryptographicOperations.FixedTimeEquals(hashLegacyCalculado, hashLegacyEsperado);
            }
            catch (FormatException)
            {
                return false;
            }
        }

        private async Task<InvitacionPersonal?> BuscarInvitacionPorTokenAsync(string? token)
        {
            if (string.IsNullOrWhiteSpace(token) || token.Length > 256)
            {
                return null;
            }

            var limpio = token.Trim();
            var indiceSha = CalcularHashSha256(limpio);
            var ahoraUtc = DateTimeOffset.UtcNow;

            var porIndice = await _contexto.InvitacionesPersonal
                .IgnoreQueryFilters()
                .Include(i => i.UsuarioSistema)
                .Include(i => i.Empresa)
                .Include(i => i.Evento)
                .Where(i =>
                    i.TokenIndiceSha256 == indiceSha
                    && i.FechaExpiracion >= ahoraUtc
                    && (i.Estado == EstadoInvitacion.Pendiente.ToString()
                        || i.Estado == EstadoInvitacion.Enviada.ToString()))
                .OrderByDescending(i => i.Id)
                .FirstOrDefaultAsync();

            if (porIndice is not null && VerificarClave(limpio, porIndice.TokenHash, porIndice.TokenSalt))
            {
                return porIndice;
            }

            // Respaldo acotado únicamente para invitaciones heredadas sin índice SHA-256
            var invitacionesLegado = await _contexto.InvitacionesPersonal
                .IgnoreQueryFilters()
                .Include(i => i.UsuarioSistema)
                .Include(i => i.Empresa)
                .Include(i => i.Evento)
                .Where(i =>
                    i.TokenIndiceSha256 == null
                    && i.FechaExpiracion >= ahoraUtc
                    && (i.Estado == EstadoInvitacion.Pendiente.ToString()
                        || i.Estado == EstadoInvitacion.Enviada.ToString()))
                .OrderByDescending(i => i.Id)
                .Take(25)
                .ToListAsync();

            foreach (var candidata in invitacionesLegado)
            {
                if (VerificarClave(limpio, candidata.TokenHash, candidata.TokenSalt))
                {
                    return candidata;
                }
            }

            return null;
        }

        private async Task SincronizarUltimoAccesoTablaDedicadaAsync(
            UsuarioSistema usuario,
            DateTimeOffset ahoraOffsetUtc)
        {
            if (usuario.Rol == RolUsuario.Duenio)
            {
                await AsegurarYSincronizarDuenioEmpresaAsync(usuario, ahoraOffsetUtc);
            }
            else if (usuario.Rol != RolUsuario.SecretarioActa)
            {
                var vinculadoClerk = string.Equals(
                    usuario.ProveedorAutenticacion,
                    "Clerk",
                    StringComparison.OrdinalIgnoreCase)
                    || !string.IsNullOrWhiteSpace(usuario.ClerkUsuarioId);

                await AsegurarYSincronizarPersonalEventoAsync(
                    usuario,
                    invitacion: null,
                    ahoraOffsetUtc,
                    vinculadoPorClerk: vinculadoClerk);
            }
        }

        private async Task AsegurarYSincronizarDuenioEmpresaAsync(
            UsuarioSistema usuario,
            DateTimeOffset? ultimoAcceso)
        {
            var registro = await _contexto.DueniosEmpresa
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(d => d.UsuarioSistemaId == usuario.Id);

            if (registro is null)
            {
                registro = new DuenioEmpresa
                {
                    EmpresaId = usuario.EmpresaId,
                    UsuarioSistemaId = usuario.Id,
                    NombreUsuario = usuario.NombreUsuario,
                    NombreCompleto = usuario.NombreCompleto,
                    CorreoElectronico = usuario.CorreoElectronico,
                    DocumentoIdentidad = usuario.DocumentoIdentidad,
                    Telefono = usuario.Telefono,
                    ClerkUsuarioId = usuario.ClerkUsuarioId,
                    ProveedorAutenticacion = usuario.ProveedorAutenticacion,
                    FotoPerfilUrl = usuario.FotoPerfilUrl,
                    Activo = usuario.Activo,
                    FechaRegistro = new DateTimeOffset(DateTime.SpecifyKind(usuario.FechaCreacion, DateTimeKind.Utc)),
                    UltimoAcceso = ultimoAcceso ?? (usuario.UltimoAcceso.HasValue
                        ? new DateTimeOffset(DateTime.SpecifyKind(usuario.UltimoAcceso.Value, DateTimeKind.Utc))
                        : null)
                };
                _contexto.DueniosEmpresa.Add(registro);
                return;
            }

            registro.NombreCompleto = usuario.NombreCompleto;
            registro.CorreoElectronico = usuario.CorreoElectronico;
            registro.DocumentoIdentidad = usuario.DocumentoIdentidad;
            registro.Telefono = usuario.Telefono;
            registro.ClerkUsuarioId = usuario.ClerkUsuarioId;
            registro.ProveedorAutenticacion = usuario.ProveedorAutenticacion;
            registro.FotoPerfilUrl = usuario.FotoPerfilUrl;
            registro.Activo = usuario.Activo;
            if (ultimoAcceso.HasValue)
            {
                registro.UltimoAcceso = ultimoAcceso.Value;
            }
        }

        private async Task AsegurarYSincronizarPersonalEventoAsync(
            UsuarioSistema usuario,
            InvitacionPersonal? invitacion,
            DateTimeOffset ahoraOffsetUtc,
            bool vinculadoPorClerk)
        {
            var registro = await _contexto.PersonalEvento
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(p => p.UsuarioSistemaId == usuario.Id);

            if (registro is null)
            {
                var invEfectiva = invitacion ?? await _contexto.InvitacionesPersonal
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Where(i => i.EmpresaId == usuario.EmpresaId && i.UsuarioSistemaId == usuario.Id)
                    .OrderByDescending(i => i.Id)
                    .FirstOrDefaultAsync();

                var origen = vinculadoPorClerk || string.Equals(usuario.ProveedorAutenticacion, "Clerk", StringComparison.OrdinalIgnoreCase)
                    ? OrigenesPersonalEvento.InvitacionClerk
                    : (invEfectiva is not null
                        ? OrigenesPersonalEvento.InvitacionCorreo
                        : OrigenesPersonalEvento.Manual);

                registro = new PersonalEvento
                {
                    EmpresaId = usuario.EmpresaId,
                    EventoId = invEfectiva?.EventoId,
                    UsuarioSistemaId = usuario.Id,
                    InvitacionPersonalId = invEfectiva?.Id,
                    OrigenRegistro = origen,
                    Rol = usuario.Rol,
                    NombreUsuario = usuario.NombreUsuario,
                    NombreCompleto = usuario.NombreCompleto,
                    CorreoElectronico = usuario.CorreoElectronico,
                    DocumentoIdentidad = usuario.DocumentoIdentidad,
                    Telefono = usuario.Telefono,
                    ClerkUsuarioId = usuario.ClerkUsuarioId,
                    ProveedorAutenticacion = usuario.ProveedorAutenticacion,
                    FotoPerfilUrl = usuario.FotoPerfilUrl,
                    Activo = usuario.Activo,
                    RegistradoPorUsuarioId = invEfectiva?.EnviadoPorUsuarioId,
                    FechaRegistro = new DateTimeOffset(DateTime.SpecifyKind(usuario.FechaCreacion, DateTimeKind.Utc)),
                    FechaVinculacionClerk = vinculadoPorClerk ? ahoraOffsetUtc : null,
                    UltimoAcceso = ahoraOffsetUtc
                };
                _contexto.PersonalEvento.Add(registro);
                return;
            }

            registro.NombreCompleto = usuario.NombreCompleto;
            registro.Rol = usuario.Rol;
            registro.CorreoElectronico = usuario.CorreoElectronico;
            registro.DocumentoIdentidad = usuario.DocumentoIdentidad;
            registro.Telefono = usuario.Telefono;
            registro.ClerkUsuarioId = usuario.ClerkUsuarioId;
            registro.ProveedorAutenticacion = usuario.ProveedorAutenticacion;
            registro.FotoPerfilUrl = usuario.FotoPerfilUrl;
            registro.Activo = usuario.Activo;
            registro.UltimoAcceso = ahoraOffsetUtc;

            if (invitacion is not null)
            {
                registro.InvitacionPersonalId = invitacion.Id;
                registro.EventoId ??= invitacion.EventoId;
            }

            if (vinculadoPorClerk)
            {
                registro.FechaVinculacionClerk ??= ahoraOffsetUtc;
                if (invitacion is not null || registro.InvitacionPersonalId.HasValue)
                {
                    registro.OrigenRegistro = OrigenesPersonalEvento.InvitacionClerk;
                }
            }
        }

        private async Task<PerfilUsuarioClerkApi?> ConsultarPerfilUsuarioClerkApiAsync(string clerkId)
        {
            var claveCache = $"clerk-perfil-api:{clerkId}";
            if (_memoria.TryGetValue(claveCache, out PerfilUsuarioClerkApi? perfilEnCache))
            {
                return perfilEnCache;
            }

            var claveSecreta = (_configuracion["Clerk:ClaveSecreta"] ?? _configuracion["CLERK_SECRET_KEY"])?.Trim();
            if (string.IsNullOrWhiteSpace(claveSecreta))
            {
                return null;
            }

            try
            {
                var cliente = _fabricaHttp.CreateClient();
                cliente.Timeout = TimeSpan.FromSeconds(5);
                using var solicitud = new HttpRequestMessage(
                    HttpMethod.Get,
                    $"https://api.clerk.com/v1/users/{Uri.EscapeDataString(clerkId)}");
                solicitud.Headers.Authorization = new AuthenticationHeaderValue("Bearer", claveSecreta);

                using var respuesta = await cliente.SendAsync(solicitud);
                if (!respuesta.IsSuccessStatusCode)
                {
                    return null;
                }

                var json = await respuesta.Content.ReadAsStringAsync();
                if (string.IsNullOrWhiteSpace(json))
                {
                    return null;
                }

                using var doc = JsonDocument.Parse(json);
                var raiz = doc.RootElement;

                var primaryEmailId = raiz.TryGetProperty("primary_email_address_id", out var primaryIdProp)
                    ? primaryIdProp.GetString()
                    : null;

                string? correoPrimarioVerificado = null;
                string? primerCorreoVerificado = null;

                if (raiz.TryGetProperty("email_addresses", out var listaCorreos)
                    && listaCorreos.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in listaCorreos.EnumerateArray())
                    {
                        var correoItem = item.TryGetProperty("email_address", out var addrProp)
                            ? NormalizarCorreo(addrProp.GetString())
                            : null;
                        if (string.IsNullOrWhiteSpace(correoItem))
                        {
                            continue;
                        }

                        var estadoVerificacion = item.TryGetProperty("verification", out var verProp)
                            && verProp.ValueKind == JsonValueKind.Object
                            && verProp.TryGetProperty("status", out var statusProp)
                            ? statusProp.GetString()
                            : null;

                        if (!string.Equals(estadoVerificacion, "verified", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        var itemId = item.TryGetProperty("id", out var idProp) ? idProp.GetString() : null;
                        if (!string.IsNullOrWhiteSpace(primaryEmailId)
                            && string.Equals(itemId, primaryEmailId, StringComparison.Ordinal))
                        {
                            correoPrimarioVerificado = correoItem;
                            break;
                        }

                        primerCorreoVerificado ??= correoItem;
                    }
                }

                var correoFinal = correoPrimarioVerificado ?? primerCorreoVerificado;
                var nombres = raiz.TryGetProperty("first_name", out var firstProp) ? firstProp.GetString()?.Trim() : null;
                var apellidos = raiz.TryGetProperty("last_name", out var lastProp) ? lastProp.GetString()?.Trim() : null;
                var nombreCombinado = string.Join(" ", new[] { nombres, apellidos }.Where(s => !string.IsNullOrWhiteSpace(s))).Trim();
                if (nombreCombinado.Length > 120)
                {
                    nombreCombinado = nombreCombinado[..120];
                }

                var fotoUrl = raiz.TryGetProperty("image_url", out var imgProp) ? imgProp.GetString() : null;

                var perfil = new PerfilUsuarioClerkApi(
                    correoFinal,
                    string.IsNullOrWhiteSpace(nombreCombinado) ? null : nombreCombinado,
                    fotoUrl);

                _memoria.Set(claveCache, perfil, TimeSpan.FromMinutes(2));
                return perfil;
            }
            catch
            {
                return null;
            }
        }

        private sealed record PerfilUsuarioClerkApi(
            string? CorreoVerificado,
            string? NombreCompleto,
            string? FotoPerfilUrl);

        private sealed record DatosEmpresaDuenioValidados(
            string NombreComercial,
            string Ciudad,
            string? Ruc,
            string? TelefonoEmpresa,
            string NombreCompletoDuenio,
            string? DocumentoDuenio,
            string? TelefonoDuenio);

        private sealed class DatosTokenSesion
        {
            public int UsuarioId { get; set; }
            public int EmpresaId { get; set; }
            public string NombreUsuario { get; set; } = string.Empty;
            public int VersionSesion { get; set; } = 1;
            public string? DispositivoId { get; set; }
            public bool EsPropietarioPlataforma { get; set; }
            public long ExpiraUnix { get; set; }
        }
    }
}
