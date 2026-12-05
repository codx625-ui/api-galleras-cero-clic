using System;
using SilogisApi.Models;
using Xunit;

namespace PruebasGallera
{
    public class PruebasPortadaPublica
    {
        [Fact]
        public void MapeadorPortadaPublica_ExcluyeEventoEnConfiguracionORevocado()
        {
            var enConfig = new EventoGallera
            {
                Nombre = "Evento Privado",
                Estado = EstadoEvento.Configuracion,
                TvPublicaRevocada = false
            };

            var revocado = new EventoGallera
            {
                Nombre = "Evento Revocado",
                Estado = EstadoEvento.EnProgreso,
                TvPublicaRevocada = true
            };

            var visible = new EventoGallera
            {
                Nombre = "Gran Derbi Lima",
                Estado = EstadoEvento.EnProgreso,
                TvPublicaRevocada = false
            };

            Assert.False(MapeadorPortadaPublica.EsEventoVisibleEnPortada(enConfig));
            Assert.False(MapeadorPortadaPublica.EsEventoVisibleEnPortada(revocado));
            Assert.True(MapeadorPortadaPublica.EsEventoVisibleEnPortada(visible));
        }

        [Fact]
        public void MapeadorPortadaPublica_OcultaCodigoPublicoEnEventoFinalizadoORevocado()
        {
            var codigoValido = "ev_0123456789abcdef";

            var finalizado = new EventoGallera
            {
                Nombre = "Derbi Cerrado",
                Estado = EstadoEvento.Finalizado,
                CodigoPublico = codigoValido,
                TvPublicaRevocada = false
            };

            var revocado = new EventoGallera
            {
                Nombre = "Derbi Revocado",
                Estado = EstadoEvento.EnProgreso,
                CodigoPublico = codigoValido,
                TvPublicaRevocada = true
            };

            var activo = new EventoGallera
            {
                Nombre = "Derbi Activo",
                Estado = EstadoEvento.EnProgreso,
                CodigoPublico = codigoValido,
                TvPublicaRevocada = false
            };

            Assert.Null(MapeadorPortadaPublica.ResolverCodigoPublicoVisible(finalizado));
            Assert.Null(MapeadorPortadaPublica.ResolverCodigoPublicoVisible(revocado));
            Assert.Equal(codigoValido, MapeadorPortadaPublica.ResolverCodigoPublicoVisible(activo));
        }

        [Fact]
        public void MapeadorPortadaPublica_SaneaTextosYValoresNegativos()
        {
            var evento = new EventoGallera
            {
                Nombre = "  Torneo\u0000 Nacional  ",
                Ubicacion = "Coliseo\u200B Central",
                Fecha = new DateTimeOffset(2026, 11, 25, 20, 0, 0, TimeSpan.Zero),
                Estado = EstadoEvento.InscripcionAbierta,
                CodigoPublico = "ev_abcdef0123456789"
            };

            var dto = MapeadorPortadaPublica.ConvertirEvento(
                evento,
                "  ",
                null,
                -5,
                -2,
                -1);

            Assert.Equal("Torneo Nacional", dto.Nombre);
            Assert.Equal("Coliseo Oficial", dto.NombreColiseo);
            Assert.Equal("Lima", dto.Ciudad);
            Assert.Equal("Coliseo Central", dto.Ubicacion);
            Assert.Equal(0, dto.TotalGalpones);
            Assert.Equal(0, dto.TotalPeleas);
            Assert.Equal(0, dto.PeleasFinalizadas);
            Assert.Equal("ev_abcdef0123456789", dto.CodigoPublicoTv);
        }
    }
}
