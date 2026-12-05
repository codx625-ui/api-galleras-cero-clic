using SilogisApi.Models;
using Xunit;

namespace SilogisApi.Pruebas
{
    public class PruebasReglasInscripcion
    {
        [Fact]
        public void ExigeDatosCompletosDelDuenioConDniYCelularPeruanos()
        {
            var sinDni = ReglasInscripcion.ValidarDatosCompletosDuenio(
                "Galpón El Sol",
                "Carlos Mendoza",
                "",
                "987654321",
                "Lima");
            Assert.NotNull(sinDni);

            var celularInvalido = ReglasInscripcion.ValidarDatosCompletosDuenio(
                "Galpón El Sol",
                "Carlos Mendoza",
                "12345678",
                "887654321",
                "Lima");
            Assert.NotNull(celularInvalido);

            var valido = ReglasInscripcion.ValidarDatosCompletosDuenio(
                "Galpón El Sol",
                "Carlos Mendoza",
                "12345678",
                "987654321",
                "Lima");
            Assert.Null(valido);
        }

        [Fact]
        public void NoPermiteInscribirGalponSinAlMenosUnGallo()
        {
            var vacio = ReglasInscripcion.ValidarListaGallosIniciales(new List<PeticionGalloInicialDto>());
            Assert.NotNull(vacio);

            var conUnGallo = ReglasInscripcion.ValidarListaGallosIniciales(new List<PeticionGalloInicialDto>
            {
                new() { NumeroAnillo = "PE-001", PesoGramos = 2150m }
            });
            Assert.Null(conUnGallo);
        }

        [Fact]
        public void LimitaAMaximoOchoGallosPorPersonaYGalpon()
        {
            var nueveGallos = Enumerable.Range(1, 9)
                .Select(i => new PeticionGalloInicialDto { NumeroAnillo = $"PE-00{i}", PesoGramos = 2100m })
                .ToList();
            Assert.NotNull(ReglasInscripcion.ValidarListaGallosIniciales(nueveGallos));

            var octavoPermitido = ReglasInscripcion.ValidarCupoGallosPersona(7, 7, 1, "12345678");
            Assert.Null(octavoPermitido);

            var novenoRechazadoGalpon = ReglasInscripcion.ValidarCupoGallosPersona(8, 8, 1, "12345678");
            Assert.NotNull(novenoRechazadoGalpon);

            var novenoRechazadoMismaPersonaOtraGalpon = ReglasInscripcion.ValidarCupoGallosPersona(2, 8, 1, "12345678");
            Assert.NotNull(novenoRechazadoMismaPersonaOtraGalpon);
        }

        [Fact]
        public void SoloElDuenioPuedeEliminarRegistrosDeInscripcion()
        {
            Assert.True(ReglasInscripcion.PuedeEliminarInscripcion(RolUsuario.Duenio));
            Assert.False(ReglasInscripcion.PuedeEliminarInscripcion(RolUsuario.Administrador));
            Assert.False(ReglasInscripcion.PuedeEliminarInscripcion(RolUsuario.MesaInscripcionBalanza));
            Assert.False(ReglasInscripcion.PuedeEliminarInscripcion(RolUsuario.Tesorero));
            Assert.False(ReglasInscripcion.PuedeEliminarInscripcion(RolUsuario.Taquilla));
        }

        [Fact]
        public void ValidaPagoDeInscripcionMetodosCupoYComprobante()
        {
            Assert.Equal("Efectivo", ReglasInscripcion.NormalizarMetodoPagoInscripcion("efectivo"));
            Assert.Equal("Yape", ReglasInscripcion.NormalizarMetodoPagoInscripcion(" YAPE "));
            Assert.Equal("Plin", ReglasInscripcion.NormalizarMetodoPagoInscripcion("Plin"));
            Assert.Equal("Tarjeta", ReglasInscripcion.NormalizarMetodoPagoInscripcion("Tarjeta"));
            Assert.Null(ReglasInscripcion.NormalizarMetodoPagoInscripcion("Criptomoneda"));

            var pagoValido = ReglasInscripcion.ValidarPagoInscripcion(
                cantidadGallos: 2,
                cantidadPagadaActualGalpon: 1,
                cantidadPagadaActualPersona: 1,
                metodoPago: "Yape",
                numeroComprobante: "OP-123456",
                observaciones: "Cobro inicial",
                cantidadMinimaRequerida: 1,
                documentoIdentidad: "12345678");
            Assert.Null(pagoValido);

            var metodoInvalido = ReglasInscripcion.ValidarPagoInscripcion(
                cantidadGallos: 1,
                cantidadPagadaActualGalpon: 0,
                cantidadPagadaActualPersona: 0,
                metodoPago: "Cheque",
                numeroComprobante: null,
                observaciones: null);
            Assert.NotNull(metodoInvalido);

            var excesoCupo = ReglasInscripcion.ValidarPagoInscripcion(
                cantidadGallos: 3,
                cantidadPagadaActualGalpon: 6,
                cantidadPagadaActualPersona: 6,
                metodoPago: "Efectivo",
                numeroComprobante: null,
                observaciones: null,
                cantidadMinimaRequerida: 1,
                documentoIdentidad: "12345678");
            Assert.NotNull(excesoCupo);

            var menorQueMinimo = ReglasInscripcion.ValidarPagoInscripcion(
                cantidadGallos: 1,
                cantidadPagadaActualGalpon: 0,
                cantidadPagadaActualPersona: 0,
                metodoPago: "Efectivo",
                numeroComprobante: null,
                observaciones: null,
                cantidadMinimaRequerida: 2);
            Assert.NotNull(menorQueMinimo);
        }
    }
}
