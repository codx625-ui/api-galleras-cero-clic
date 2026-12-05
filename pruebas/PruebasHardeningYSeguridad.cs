using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SilogisApi.Data;
using SilogisApi.Models;
using SilogisApi.Services;
using Xunit;

namespace PruebasGallera;

public class PruebasHardeningYSeguridad
{
    private static readonly SemaphoreSlim CerrojoEsquemaPostgres = new(1, 1);
    private static bool _esquemaPostgresListo;

    internal static async Task AsegurarEsquemaPostgresAsync(ApplicationDbContext contexto)
    {
        if (_esquemaPostgresListo)
        {
            return;
        }

        await CerrojoEsquemaPostgres.WaitAsync();
        try
        {
            if (_esquemaPostgresListo)
            {
                return;
            }

            await contexto.Database.EnsureCreatedAsync();

            var ensamblado = typeof(ApplicationDbContext).Assembly;
            string[] recursosMigracion =
            [
                "SilogisApi.Migraciones.AgregarPagosInscripcion.sql",
                "SilogisApi.Migraciones.EndurecerIntegridadYAuth.sql"
            ];

            foreach (var recurso in recursosMigracion)
            {
                using var flujo = ensamblado.GetManifestResourceStream(recurso)
                    ?? throw new InvalidOperationException($"No se encontro el recurso de migracion {recurso}.");
                using var lector = new StreamReader(flujo);
                var sql = await lector.ReadToEndAsync();
                await contexto.Database.ExecuteSqlRawAsync(sql);
            }

            _esquemaPostgresListo = true;
        }
        finally
        {
            CerrojoEsquemaPostgres.Release();
        }
    }

    [Fact]
    public void CrearHashClaveSeguro_GeneraSaltYHashPbkdf2Sha512Verificable()
    {
        const string clavePrueba = "ClaveSegura2026!";
        AutenticacionServicio.CrearHashClaveSeguro(clavePrueba, out var hash, out var salt);

        Assert.False(string.IsNullOrWhiteSpace(hash));
        Assert.False(string.IsNullOrWhiteSpace(salt));

        var saltBytes = Convert.FromBase64String(salt);
        var hashCalculado = Rfc2898DeriveBytes.Pbkdf2(
            clavePrueba,
            saltBytes,
            100_000,
            HashAlgorithmName.SHA512,
            64);

        Assert.Equal($"pbkdf2${Convert.ToBase64String(hashCalculado)}", hash);
    }

    [Fact]
    public void DataAnnotationsDtos_RechazanEntradasInvalidasYFueraDeRango()
    {
        var usuarioInvalido = new PeticionCrearUsuarioDto
        {
            NombreUsuario = "op1",
            NombreCompleto = "Operador Prueba",
            CorreoElectronico = "correo-sin-arroba",
            Clave = "Clave123"
        };
        var resultadosUsuario = new List<ValidationResult>();
        Assert.False(Validator.TryValidateObject(usuarioInvalido, new ValidationContext(usuarioInvalido), resultadosUsuario, true));

        var aperturaInvalida = new PeticionAbrirCajaTesoreriaDto
        {
            FondoInicialEfectivoSoles = -50m
        };
        var resultadosApertura = new List<ValidationResult>();
        Assert.False(Validator.TryValidateObject(aperturaInvalida, new ValidationContext(aperturaInvalida), resultadosApertura, true));

        var pactoInvalido = new PeticionRegistrarPactoDueniosDto
        {
            GalloRojoId = 1,
            GalloAzulId = 2,
            MontoRojoSoles = 0m,
            MontoAzulSoles = 2000000m
        };
        var resultadosPacto = new List<ValidationResult>();
        Assert.False(Validator.TryValidateObject(pactoInvalido, new ValidationContext(pactoInvalido), resultadosPacto, true));
    }
}
