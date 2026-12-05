using System;
using System.ComponentModel.DataAnnotations;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Npgsql;
using SilogisApi.Data;
using SilogisApi.Models;
using SilogisApi.Services;
using Xunit;

namespace PruebasGallera
{
    public class PruebasMultiempresaYJerarquia
    {
        [Fact]
        public void JerarquiaRoles_DebeOrdenarLosOchoRolesDeMayorAMenorPoder()
        {
            var esperado = new[]
            {
                RolUsuario.Duenio,
                RolUsuario.Administrador,
                RolUsuario.Tesorero,
                RolUsuario.JuezPelea,
                RolUsuario.OperadorEmparejamientosPactos,
                RolUsuario.MesaInscripcionBalanza,
                RolUsuario.OperadorApuestas,
                RolUsuario.Taquilla
            };

            for (var i = 0; i < esperado.Length; i++)
            {
                Assert.Equal(i, JerarquiaRoles.ObtenerNivelJerarquico(esperado[i]));
            }

            Assert.Equal(JerarquiaRoles.RolesSubordinadosOrdenados, esperado.Skip(1).ToArray());
        }

        [Fact]
        public void JerarquiaRoles_DebePermitirSoloLosSieteRolesSubordinadosComoAsignables()
        {
            Assert.True(JerarquiaRoles.EsRolDirectivo(RolUsuario.Duenio));
            Assert.True(JerarquiaRoles.EsRolDirectivo(RolUsuario.Administrador));
            Assert.False(JerarquiaRoles.EsRolDirectivo(RolUsuario.Tesorero));

            Assert.False(JerarquiaRoles.EsRolSubordinadoValido(RolUsuario.Duenio));
            Assert.False(JerarquiaRoles.EsRolSubordinadoValido(RolUsuario.SecretarioActa));
            Assert.False(JerarquiaRoles.EsRolSubordinadoValido(RolUsuario.UsuarioComun));
            Assert.Equal(90, JerarquiaRoles.ObtenerNivelJerarquico(RolUsuario.UsuarioComun));

            foreach (var rol in JerarquiaRoles.RolesSubordinadosOrdenados)
            {
                Assert.True(JerarquiaRoles.EsRolSubordinadoValido(rol));
            }
        }

        [Theory]
        [InlineData("1234567", "912345678")]
        [InlineData("12345678", "812345678")]
        public void SolicitudDuenio_DebeRechazarDniOCelularFueraDelFormatoPeruano(
            string dni,
            string celular)
        {
            var peticion = new PeticionActualizarSolicitudDuenioDto
            {
                DocumentoIdentidad = dni,
                Telefono = celular,
                NombreComercial = "Coliseo de prueba",
                Ciudad = "Lima"
            };
            var resultados = new List<ValidationResult>();

            var esValida = Validator.TryValidateObject(
                peticion,
                new ValidationContext(peticion),
                resultados,
                validateAllProperties: true);

            Assert.False(esValida);
        }

        [Fact]
        public void ModeloDbContext_DebeConfigurarIndicesMultiempresaYFiltrosGlobalesEnTodasLasEntidades()
        {
            var opciones = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql("Host=localhost;Database=prueba_modelo;Username=postgres;Password=prueba")
                .Options;

            using var contexto = new ApplicationDbContext(opciones);
            var modelo = contexto.Model;

            var entidadUsuario = modelo.FindEntityType(typeof(UsuarioSistema));
            Assert.NotNull(entidadUsuario);
            Assert.Contains(
                entidadUsuario!.GetIndexes(),
                indice => indice.IsUnique
                    && indice.Properties.Select(p => p.Name).SequenceEqual(new[] { "EmpresaId", "NombreUsuario" }));

            var entidadEvento = modelo.FindEntityType(typeof(EventoGallera));
            Assert.NotNull(entidadEvento);
            Assert.Contains(
                entidadEvento!.GetIndexes(),
                indice => indice.IsUnique
                    && indice.Properties.Select(p => p.Name).SequenceEqual(new[] { "EmpresaId", "NumeroEvento" }));

            var entidadEmpresa = modelo.FindEntityType(typeof(EmpresaColiseo));
            Assert.NotNull(entidadEmpresa);
            Assert.Contains(
                entidadEmpresa!.GetIndexes(),
                indice => indice.IsUnique
                    && indice.Properties.Select(p => p.Name).SequenceEqual(new[] { "CodigoAcceso" }));

            var tiposAislados = new[]
            {
                typeof(UsuarioSistema),
                typeof(DuenioEmpresa),
                typeof(PersonalEvento),
                typeof(InvitacionPersonal),
                typeof(EventoGallera),
                typeof(RegistroAuditoria),
                typeof(Galpon),
                typeof(PagoInscripcion),
                typeof(GalloCombate),
                typeof(ReingresoGallo),
                typeof(PeleaCombate),
                typeof(DictamenPelea),
                typeof(VentaTaquilla),
                typeof(MovimientoTesoreria),
                typeof(CorteCajaTesoreria),
                typeof(AperturaCajaTesoreria),
                typeof(BitacoraTesoreria),
                typeof(AporteApuesta),
                typeof(EmparejamientoApuesta),
                typeof(PactoApuesta),
                typeof(VentanaApuestasPelea)
            };

            var entidadDuenio = modelo.FindEntityType(typeof(DuenioEmpresa));
            Assert.NotNull(entidadDuenio);
            Assert.Contains(
                entidadDuenio!.GetIndexes(),
                indice => indice.IsUnique
                    && indice.Properties.Select(p => p.Name).SequenceEqual(new[] { "UsuarioSistemaId" }));

            var entidadPersonal = modelo.FindEntityType(typeof(PersonalEvento));
            Assert.NotNull(entidadPersonal);
            Assert.Contains(
                entidadPersonal!.GetIndexes(),
                indice => indice.Properties.Select(p => p.Name).SequenceEqual(new[] { "EmpresaId", "EventoId" }));

            foreach (var tipo in tiposAislados)
            {
                var entidad = modelo.FindEntityType(tipo);
                Assert.NotNull(entidad);
                Assert.NotNull(entidad!.GetQueryFilter());
            }
        }

        [Fact]
        public async Task Multiempresa_EmpresasDistintasDebenAislarseYPermitirMismosUsuariosYEventosIlimitados()
        {
            var cadenaConexion = ObtenerCadenaConexionPrueba();
            Assert.False(string.IsNullOrWhiteSpace(cadenaConexion));

            var opciones = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql(cadenaConexion)
                .Options;

            var contextoEmpresaA = new ContextoEmpresaActual();
            var proveedorProteccion = DataProtectionProvider.Create("PruebasGallera");
            using var memoria = new MemoryCache(new MemoryCacheOptions());

            await using var dbA = new ApplicationDbContext(opciones, contextoEmpresaA);
            await PruebasHardeningYSeguridad.AsegurarEsquemaPostgresAsync(dbA);
            await using var transaccion = await dbA.Database.BeginTransactionAsync();

            try
            {
                var authA = new AutenticacionServicio(
                    dbA,
                    proveedorProteccion,
                    memoria,
                    new ConfigurationBuilder().Build(),
                    new FabricaHttpPrueba(),
                    new EntornoHostPrueba(),
                    new ServicioCorreoElectronicoPrueba());

                var loginA = await authA.RegistrarEmpresaAsync(new PeticionRegistrarEmpresaDto
                {
                    NombreComercial = "Coliseo Prueba Norte",
                    Ciudad = "Trujillo",
                    NombreCompletoDuenio = "Duenio Norte",
                    NombreUsuarioDuenio = "duenio",
                    ClaveDuenio = "ClavePrueba1!"
                });

                var loginB = await authA.RegistrarEmpresaAsync(new PeticionRegistrarEmpresaDto
                {
                    NombreComercial = "Coliseo Prueba Sur",
                    Ciudad = "Arequipa",
                    NombreCompletoDuenio = "Duenio Sur",
                    NombreUsuarioDuenio = "duenio",
                    ClaveDuenio = "ClavePrueba2!"
                });

                Assert.NotEqual(loginA.EmpresaId, loginB.EmpresaId);
                Assert.NotEqual(loginA.CodigoColiseo, loginB.CodigoColiseo);

                // Ambas empresas pueden crear usuarios con el mismo nombre sin colisionar
                var taquillaA = await authA.CrearUsuarioAsync(loginA.EmpresaId, loginA.Id, new PeticionCrearUsuarioDto
                {
                    NombreUsuario = "taquilla",
                    NombreCompleto = "Taquillero Norte",
                    Clave = "Clave123!",
                    Rol = RolUsuario.Taquilla
                });

                var taquillaB = await authA.CrearUsuarioAsync(loginB.EmpresaId, loginB.Id, new PeticionCrearUsuarioDto
                {
                    NombreUsuario = "taquilla",
                    NombreCompleto = "Taquillero Sur",
                    Clave = "Clave123!",
                    Rol = RolUsuario.Taquilla
                });

                Assert.NotEqual(taquillaA.Usuario.Id, taquillaB.Usuario.Id);
                Assert.Equal(7, taquillaA.Usuario.NivelJerarquico);

                // El Dueño no puede auto-desactivarse ni asignar otro Dueño
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    authA.CambiarEstadoUsuarioAsync(loginA.EmpresaId, loginA.Id, loginA.Id, false));

                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    authA.CrearUsuarioAsync(loginA.EmpresaId, loginA.Id, new PeticionCrearUsuarioDto
                    {
                        NombreUsuario = "otro_duenio",
                        NombreCompleto = "Otro Dueño",
                        Clave = "Clave123!",
                        Rol = RolUsuario.Duenio
                    }));

                // Operar dentro del alcance de la Empresa A
                contextoEmpresaA.Establecer(loginA.EmpresaId, loginA.Id, RolUsuario.Duenio);

                var eventoA1 = new EventoGallera
                {
                    NumeroEvento = 1,
                    CodigoPublico = "ev_A00001",
                    Nombre = "Torneo A1"
                };
                var eventoA2 = new EventoGallera
                {
                    NumeroEvento = 2,
                    CodigoPublico = "ev_A00002",
                    Nombre = "Torneo A2"
                };
                dbA.EventosGallera.AddRange(eventoA1, eventoA2);
                await dbA.SaveChangesAsync();

                dbA.Galpones.Add(new Galpon
                {
                    EventoId = eventoA1.Id,
                    NombreGalpon = "Galpon Exclusiva Norte",
                    NombreDuenio = "Carlos Norte"
                });
                await dbA.SaveChangesAsync();

                // Cambiar alcance a Empresa B usando la misma conexion y transaccion
                var contextoEmpresaB = new ContextoEmpresaActual();
                contextoEmpresaB.Establecer(loginB.EmpresaId, loginB.Id, RolUsuario.Duenio);
                await using var dbB = new ApplicationDbContext(
                    new DbContextOptionsBuilder<ApplicationDbContext>()
                        .UseNpgsql(dbA.Database.GetDbConnection())
                        .Options,
                    contextoEmpresaB);
                await dbB.Database.UseTransactionAsync(dbA.Database.CurrentTransaction!.GetDbTransaction());

                Assert.Empty(await dbB.EventosGallera.ToListAsync());
                Assert.Null(await dbB.EventosGallera.FirstOrDefaultAsync(e => e.Id == eventoA1.Id));
                Assert.Empty(await dbB.Galpones.ToListAsync());

                var usuariosVisiblesEnB = await dbB.UsuariosSistema.ToListAsync();
                Assert.DoesNotContain(usuariosVisiblesEnB, u => u.EmpresaId == loginA.EmpresaId);
                Assert.Contains(usuariosVisiblesEnB, u => u.Id == taquillaB.Usuario.Id);

                // Empresa B inicia su propia numeración de evento desde 1
                var eventoB1 = new EventoGallera
                {
                    NumeroEvento = 1,
                    CodigoPublico = "ev_B00001",
                    Nombre = "Torneo B1"
                };
                dbB.EventosGallera.Add(eventoB1);
                await dbB.SaveChangesAsync();

                Assert.Equal(loginB.EmpresaId, eventoB1.EmpresaId);
                Assert.Single(await dbB.EventosGallera.ToListAsync());
            }
            finally
            {
                await transaccion.RollbackAsync();
            }
        }

        [Fact]
        public async Task TablasSeparadas_DebeGuardarDueniosEnDueniosEmpresaYPersonalEnPersonalEventoConEmpresaYEvento()
        {
            var cadenaConexion = ObtenerCadenaConexionPrueba();
            Assert.False(string.IsNullOrWhiteSpace(cadenaConexion));

            var opciones = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql(cadenaConexion)
                .Options;

            var contexto = new ContextoEmpresaActual();
            var proveedorProteccion = DataProtectionProvider.Create("PruebasGallera");
            using var memoria = new MemoryCache(new MemoryCacheOptions());

            await using var db = new ApplicationDbContext(opciones, contexto);
            await PruebasHardeningYSeguridad.AsegurarEsquemaPostgresAsync(db);
            await using var transaccion = await db.Database.BeginTransactionAsync();

            try
            {
                var configClerk = new ConfigurationBuilder()
                    .AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Correo:Proveedor"] = "Clerk"
                    })
                    .Build();

                var auth = new AutenticacionServicio(
                    db,
                    proveedorProteccion,
                    memoria,
                    configClerk,
                    new FabricaHttpPrueba(),
                    new EntornoHostPrueba(),
                    new ServicioCorreoElectronicoPruebaConProveedor("Clerk"));

                var loginA = await auth.RegistrarEmpresaAsync(new PeticionRegistrarEmpresaDto
                {
                    NombreComercial = "Coliseo Alfa",
                    Ciudad = "Lima",
                    NombreCompletoDuenio = "Carlos Alfa",
                    NombreUsuarioDuenio = "duenio_alfa",
                    ClaveDuenio = "ClaveAlfa1!"
                });

                var loginB = await auth.RegistrarEmpresaAsync(new PeticionRegistrarEmpresaDto
                {
                    NombreComercial = "Coliseo Beta",
                    Ciudad = "Cusco",
                    NombreCompletoDuenio = "Lucia Beta",
                    NombreUsuarioDuenio = "duenio_beta",
                    ClaveDuenio = "ClaveBeta1!"
                });

                var eventoAlfa = new EventoGallera
                {
                    EmpresaId = loginA.EmpresaId,
                    NumeroEvento = 1,
                    CodigoPublico = "ev_ALFA01",
                    Nombre = "Gran Torneo Alfa"
                };
                var eventoBeta = new EventoGallera
                {
                    EmpresaId = loginB.EmpresaId,
                    NumeroEvento = 1,
                    CodigoPublico = "ev_BETA01",
                    Nombre = "Gran Torneo Beta"
                };
                db.EventosGallera.AddRange(eventoAlfa, eventoBeta);
                await db.SaveChangesAsync();

                // 1. Verificar que los dueños quedaron en DueniosEmpresa y no en PersonalEvento
                var duenioA = await db.DueniosEmpresa.FirstOrDefaultAsync(d => d.UsuarioSistemaId == loginA.Id);
                Assert.NotNull(duenioA);
                Assert.Equal(loginA.EmpresaId, duenioA!.EmpresaId);
                Assert.Equal("Carlos Alfa", duenioA.NombreCompleto);
                Assert.Null(await db.PersonalEvento.FirstOrDefaultAsync(p => p.UsuarioSistemaId == loginA.Id));

                // 2. Registrar galponjador manual ligado al evento de su empresa
                var manualRes = await auth.CrearUsuarioAsync(loginA.EmpresaId, loginA.Id, new PeticionCrearUsuarioDto
                {
                    NombreUsuario = "juez_alfa",
                    NombreCompleto = "Jorge Juez",
                    Clave = "ClaveJuez1!",
                    Rol = RolUsuario.JuezPelea,
                    EventoId = eventoAlfa.Id,
                    EnviarInvitacionCorreo = false
                });

                var personalManual = await db.PersonalEvento.FirstOrDefaultAsync(p => p.UsuarioSistemaId == manualRes.Usuario.Id);
                Assert.NotNull(personalManual);
                Assert.Equal(loginA.EmpresaId, personalManual!.EmpresaId);
                Assert.Equal(eventoAlfa.Id, personalManual.EventoId);
                Assert.Equal(OrigenesPersonalEvento.Manual, personalManual.OrigenRegistro);
                Assert.Null(personalManual.InvitacionPersonalId);

                // 3. Registrar galponjador invitado via Clerk ligado al evento de su empresa
                var invitadoRes = await auth.CrearUsuarioAsync(loginA.EmpresaId, loginA.Id, new PeticionCrearUsuarioDto
                {
                    NombreUsuario = "tesorero_alfa",
                    NombreCompleto = "Elena Tesorera",
                    Clave = string.Empty,
                    Rol = RolUsuario.Tesorero,
                    EventoId = eventoAlfa.Id,
                    CorreoElectronico = "elena.tesorera@ejemplo.com",
                    EnviarInvitacionCorreo = true
                });

                var personalInvitado = await db.PersonalEvento.FirstOrDefaultAsync(p => p.UsuarioSistemaId == invitadoRes.Usuario.Id);
                Assert.NotNull(personalInvitado);
                Assert.Equal(loginA.EmpresaId, personalInvitado!.EmpresaId);
                Assert.Equal(eventoAlfa.Id, personalInvitado.EventoId);
                Assert.Equal(OrigenesPersonalEvento.InvitacionClerk, personalInvitado.OrigenRegistro);
                Assert.NotNull(personalInvitado.InvitacionPersonalId);
                Assert.Equal("Gran Torneo Alfa", invitadoRes.Usuario.NombreEvento);

                // 4. Impedir asignar un evento de otra empresa a un galponjador
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    auth.CrearUsuarioAsync(loginA.EmpresaId, loginA.Id, new PeticionCrearUsuarioDto
                    {
                        NombreUsuario = "intruso",
                        NombreCompleto = "Usuario Intruso",
                        Clave = "Clave123!",
                        Rol = RolUsuario.Taquilla,
                        EventoId = eventoBeta.Id
                    }));

                // 5. Verificar aislamiento multiempresa en las nuevas tablas
                contexto.Establecer(loginB.EmpresaId, loginB.Id, RolUsuario.Duenio);
                var dueniosVisiblesB = await db.DueniosEmpresa.ToListAsync();
                var personalVisibleB = await db.PersonalEvento.ToListAsync();

                Assert.Single(dueniosVisiblesB);
                Assert.Equal(loginB.Id, dueniosVisiblesB[0].UsuarioSistemaId);
                Assert.Empty(personalVisibleB);
            }
            finally
            {
                await transaccion.RollbackAsync();
            }
        }

        [Fact]
        public async Task InicioSesionPersonal_DebeDetectarColiseoAutomaticamenteYPedirSeleccionSoloEnEmpate()
        {
            var cadenaConexion = ObtenerCadenaConexionPrueba();
            Assert.False(string.IsNullOrWhiteSpace(cadenaConexion));

            var opciones = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql(cadenaConexion)
                .Options;

            var contexto = new ContextoEmpresaActual();
            var proveedorProteccion = DataProtectionProvider.Create("PruebasGallera");
            using var memoria = new MemoryCache(new MemoryCacheOptions());

            await using var db = new ApplicationDbContext(opciones, contexto);
            await PruebasHardeningYSeguridad.AsegurarEsquemaPostgresAsync(db);
            await using var transaccion = await db.Database.BeginTransactionAsync();

            try
            {
                var auth = new AutenticacionServicio(
                    db,
                    proveedorProteccion,
                    memoria,
                    new ConfigurationBuilder().Build(),
                    new FabricaHttpPrueba(),
                    new EntornoHostPrueba(),
                    new ServicioCorreoElectronicoPrueba());

                var coliseoUno = await auth.RegistrarEmpresaAsync(new PeticionRegistrarEmpresaDto
                {
                    NombreComercial = "Coliseo Uno",
                    Ciudad = "Piura",
                    NombreCompletoDuenio = "Duenio Uno",
                    NombreUsuarioDuenio = "duenio_uno_auto",
                    ClaveDuenio = "ClaveUno99!"
                });

                var coliseoDos = await auth.RegistrarEmpresaAsync(new PeticionRegistrarEmpresaDto
                {
                    NombreComercial = "Coliseo Dos",
                    Ciudad = "Chiclayo",
                    NombreCompletoDuenio = "Duenio Dos",
                    NombreUsuarioDuenio = "duenio_dos_auto",
                    ClaveDuenio = "ClaveDos99!"
                });

                await auth.CrearUsuarioAsync(coliseoUno.EmpresaId, coliseoUno.Id, new PeticionCrearUsuarioDto
                {
                    NombreUsuario = "balanza_piura_unico",
                    NombreCompleto = "Operador Balanza Piura",
                    Clave = "ClaveBalanza1!",
                    Rol = RolUsuario.MesaInscripcionBalanza,
                    DocumentoIdentidad = "45678912",
                    Telefono = "987654321"
                });

                // 1. Ingreso directo sin código de coliseo usando usuario, DNI o celular
                var sesionPorUsuario = await auth.IniciarSesionAsync("balanza_piura_unico", "ClaveBalanza1!", null, "disp-1");
                Assert.NotNull(sesionPorUsuario);
                Assert.Equal(coliseoUno.EmpresaId, sesionPorUsuario!.EmpresaId);

                var sesionPorDni = await auth.IniciarSesionAsync("45678912", "ClaveBalanza1!", null, "disp-1");
                Assert.NotNull(sesionPorDni);
                Assert.Equal(coliseoUno.EmpresaId, sesionPorDni!.EmpresaId);

                var sesionPorCelular = await auth.IniciarSesionAsync("987654321", "ClaveBalanza1!", null, "disp-1");
                Assert.NotNull(sesionPorCelular);
                Assert.Equal(coliseoUno.EmpresaId, sesionPorCelular!.EmpresaId);

                // 2. Mismo usuario con distinta clave en dos coliseos: detecta automáticamente el correcto
                await auth.CrearUsuarioAsync(coliseoUno.EmpresaId, coliseoUno.Id, new PeticionCrearUsuarioDto
                {
                    NombreUsuario = "juez_compartido_test",
                    NombreCompleto = "Juez Uno",
                    Clave = "ClaveSoloUno1!",
                    Rol = RolUsuario.JuezPelea
                });
                await auth.CrearUsuarioAsync(coliseoDos.EmpresaId, coliseoDos.Id, new PeticionCrearUsuarioDto
                {
                    NombreUsuario = "juez_compartido_test",
                    NombreCompleto = "Juez Dos",
                    Clave = "ClaveSoloDos2!",
                    Rol = RolUsuario.JuezPelea
                });

                var sesionJuezDos = await auth.IniciarSesionAsync("juez_compartido_test", "ClaveSoloDos2!", null, "disp-2");
                Assert.NotNull(sesionJuezDos);
                Assert.Equal(coliseoDos.EmpresaId, sesionJuezDos!.EmpresaId);

                // 3. Mismo usuario Y misma clave en dos coliseos: solicita elegir coliseo y luego entra con 1 clic
                await auth.CrearUsuarioAsync(coliseoUno.EmpresaId, coliseoUno.Id, new PeticionCrearUsuarioDto
                {
                    NombreUsuario = "taquilla_empate_test",
                    NombreCompleto = "Taquilla Uno",
                    Clave = "MismaClave77!",
                    Rol = RolUsuario.Taquilla
                });
                await auth.CrearUsuarioAsync(coliseoDos.EmpresaId, coliseoDos.Id, new PeticionCrearUsuarioDto
                {
                    NombreUsuario = "taquilla_empate_test",
                    NombreCompleto = "Taquilla Dos",
                    Clave = "MismaClave77!",
                    Rol = RolUsuario.Taquilla
                });

                var excepcionSeleccion = await Assert.ThrowsAsync<SeleccionColiseoRequeridaException>(() =>
                    auth.IniciarSesionAsync("taquilla_empate_test", "MismaClave77!", null, "disp-3"));

                Assert.Equal(2, excepcionSeleccion.ColiseosDisponibles.Count);
                Assert.Contains(excepcionSeleccion.ColiseosDisponibles, c => c.CodigoColiseo == coliseoDos.CodigoColiseo);

                var sesionDesempatada = await auth.IniciarSesionAsync(
                    "taquilla_empate_test",
                    "MismaClave77!",
                    coliseoDos.CodigoColiseo,
                    "disp-3");
                Assert.NotNull(sesionDesempatada);
                Assert.Equal(coliseoDos.EmpresaId, sesionDesempatada!.EmpresaId);
            }
            finally
            {
                await transaccion.RollbackAsync();
            }
        }

        private static string? ObtenerCadenaConexionPrueba()
        {
            var directorioActual = new DirectoryInfo(AppContext.BaseDirectory);
            while (directorioActual is not null)
            {
                var envPath = Path.Combine(directorioActual.FullName, "apigallera", ".env");
                if (File.Exists(envPath))
                {
                    var valores = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var linea in File.ReadAllLines(envPath))
                    {
                        var limpia = linea.Trim();
                        if (limpia.Length == 0 || limpia.StartsWith('#'))
                        {
                            continue;
                        }

                        var indice = limpia.IndexOf('=');
                        if (indice <= 0)
                        {
                            continue;
                        }

                        var clave = limpia[..indice].Trim();
                        var valor = limpia[(indice + 1)..].Trim().Trim('"').Trim('\'');
                        valores[clave] = valor;
                    }

                    if (valores.TryGetValue("ConnectionStrings__PostgresConnection", out var directa)
                        && !string.IsNullOrWhiteSpace(directuraOrNull(directa)))
                    {
                        return directa;
                    }

                    if (valores.TryGetValue("DB_HOST", out var host)
                        && valores.TryGetValue("DB_USERNAME", out var usuario)
                        && valores.TryGetValue("DB_PASSWORD", out var claveBd)
                        && valores.TryGetValue("DB_DATABASE", out var bd))
                    {
                        var puerto = valores.TryGetValue("DB_PORT", out var p) && int.TryParse(p, out var numPuerto)
                            ? numPuerto
                            : 5432;
                        return new NpgsqlConnectionStringBuilder
                        {
                            Host = host,
                            Port = puerto,
                            Username = usuario,
                            Password = claveBd,
                            Database = bd
                        }.ConnectionString;
                    }
                }

                directorioActual = directorioActual.Parent;
            }

            return Environment.GetEnvironmentVariable("ConnectionStrings__PostgresConnection");

            static string? directuraOrNull(string? v) => string.IsNullOrWhiteSpace(v) ? null : v;
        }

        private sealed class ServicioCorreoElectronicoPrueba : IServicioCorreoElectronico
        {
            public Task<bool> EnviarInvitacionAsync(
                string correoDestino,
                string nombreCompleto,
                string nombreColiseo,
                string codigoColiseo,
                string rolEtiqueta,
                string nombreUsuario,
                string urlActivacion,
                DateTimeOffset expira) => Task.FromResult(false);

            public Task<bool> EnviarCorreoPruebaAsync(string correoDestino, string nombreColiseo) =>
                Task.FromResult(false);

            public bool EstaConfigurado() => false;
        }

        private sealed class ServicioCorreoElectronicoPruebaConProveedor : IServicioCorreoElectronico
        {
            private readonly string _proveedor;

            public ServicioCorreoElectronicoPruebaConProveedor(string proveedor)
            {
                _proveedor = proveedor;
            }

            public string ObtenerProveedorActivo() => _proveedor;

            public Task<bool> EnviarInvitacionAsync(
                string correoDestino,
                string nombreCompleto,
                string nombreColiseo,
                string codigoColiseo,
                string rolEtiqueta,
                string nombreUsuario,
                string urlActivacion,
                DateTimeOffset expira) => Task.FromResult(true);

            public Task<bool> EnviarCorreoPruebaAsync(string correoDestino, string nombreColiseo) =>
                Task.FromResult(true);

            public bool EstaConfigurado() => true;
        }

        private sealed class FabricaHttpPrueba : IHttpClientFactory
        {
            public HttpClient CreateClient(string name) => new();
        }

        private sealed class EntornoHostPrueba : IHostEnvironment
        {
            public string EnvironmentName { get; set; } = Environments.Development;
            public string ApplicationName { get; set; } = "PruebasGallera";
            public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
            public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        }
    }
}
