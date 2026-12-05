using SilogisApi.Models;
using Xunit;

namespace SilogisApi.Pruebas
{
    public class PruebasReglasRuedo
    {
        private static PeleaCombate CrearPeleaBase(
            EstadoPelea estado = EstadoPelea.Programada,
            int duracionSegundos = 0,
            DateTimeOffset? fechaInicioReloj = null,
            int versionRegistro = 1,
            EstadoEvento estadoEvento = EstadoEvento.EnProgreso,
            int tiempoLimiteSegundos = 600)
        {
            return new PeleaCombate
            {
                Id = 10,
                EventoId = 1,
                NumeroPelea = 2,
                GalloRojoId = 101,
                GalloAzulId = 202,
                Estado = estado,
                DuracionSegundos = duracionSegundos,
                FechaInicioReloj = fechaInicioReloj,
                VersionRegistro = versionRegistro,
                GalloRojo = new GalloCombate { Id = 101, GalponId = 11 },
                GalloAzul = new GalloCombate { Id = 202, GalponId = 22 },
                Evento = new EventoGallera
                {
                    Id = 1,
                    Estado = estadoEvento,
                    TiempoLimiteSegundos = tiempoLimiteSegundos
                }
            };
        }

        [Fact]
        public void RechazaNocautCuandoPeleaNoHaIniciadoEnCeroSegundos()
        {
            var pelea = CrearPeleaBase(EstadoPelea.Programada, duracionSegundos: 0);

            var validacion = ReglasRuedo.ValidarSolicitudDictamen(
                pelea,
                ResultadoPelea.VictoriaRoja,
                MotivoFinalizacionPelea.Nocaut,
                versionEsperada: 1,
                limiteSegundos: 600);

            Assert.False(validacion.EsValido);
            Assert.Equal(400, validacion.CodigoHttp);
        }

        [Fact]
        public void PermiteAbandonoPrevioAlInicioCuandoCorresponde()
        {
            var pelea = CrearPeleaBase(EstadoPelea.Programada, duracionSegundos: 0);

            var validacion = ReglasRuedo.ValidarSolicitudDictamen(
                pelea,
                ResultadoPelea.VictoriaAzul,
                MotivoFinalizacionPelea.Abandono,
                versionEsperada: 1,
                limiteSegundos: 600);

            Assert.True(validacion.EsValido);
            Assert.Equal(0, validacion.DuracionFinalSegundos);
        }

        [Fact]
        public void RechazaTablasAntesDeCumplirTiempoLimite()
        {
            var inicio = new DateTimeOffset(2026, 11, 17, 20, 0, 0, TimeSpan.Zero);
            var pelea = CrearPeleaBase(
                EstadoPelea.EnRuedo,
                duracionSegundos: 0,
                fechaInicioReloj: inicio);

            var validacion = ReglasRuedo.ValidarSolicitudDictamen(
                pelea,
                ResultadoPelea.Tablas,
                MotivoFinalizacionPelea.LimiteTiempo,
                versionEsperada: 1,
                limiteSegundos: 600,
                fechaActual: inicio.AddSeconds(599.2));

            Assert.False(validacion.EsValido);
            Assert.Equal(400, validacion.CodigoHttp);
            Assert.Equal(599, validacion.DuracionFinalSegundos);
        }

        [Fact]
        public void AceptaTablasConRedondeoSimetricoEnElBordeDelLimite()
        {
            var inicio = new DateTimeOffset(2026, 11, 17, 20, 0, 0, TimeSpan.Zero);
            var pelea = CrearPeleaBase(
                EstadoPelea.EnRuedo,
                duracionSegundos: 0,
                fechaInicioReloj: inicio);

            var validacion = ReglasRuedo.ValidarSolicitudDictamen(
                pelea,
                ResultadoPelea.Tablas,
                MotivoFinalizacionPelea.LimiteTiempo,
                versionEsperada: 1,
                limiteSegundos: 600,
                fechaActual: inicio.AddSeconds(599.7));

            Assert.True(validacion.EsValido);
            Assert.Equal(600, validacion.DuracionFinalSegundos);
        }

        [Fact]
        public void DetectaConflictoDeVersionEntreMultiplesJueces()
        {
            var pelea = CrearPeleaBase(EstadoPelea.EnRuedo, duracionSegundos: 45, versionRegistro: 3);

            var validacion = ReglasRuedo.ValidarSolicitudDictamen(
                pelea,
                ResultadoPelea.VictoriaRoja,
                MotivoFinalizacionPelea.Nocaut,
                versionEsperada: 2,
                limiteSegundos: 600);

            Assert.False(validacion.EsValido);
            Assert.Equal(409, validacion.CodigoHttp);
        }

        [Fact]
        public void CalculaGanadorCorrectoEnVictoriaYDescalificacionContraria()
        {
            var pelea = CrearPeleaBase();
            pelea.Resultado = ResultadoPelea.DescalificacionRoja;

            var (galloId, galponId) = ReglasRuedo.ObtenerGanador(pelea);

            Assert.Equal(202, galloId);
            Assert.Equal(22, galponId);
        }

        [Fact]
        public void RechazaDictamenCuandoEventoYaEstaFinalizado()
        {
            var pelea = CrearPeleaBase(
                EstadoPelea.Pausada,
                duracionSegundos: 120,
                estadoEvento: EstadoEvento.Finalizado);

            var validacion = ReglasRuedo.ValidarSolicitudDictamen(
                pelea,
                ResultadoPelea.VictoriaRoja,
                MotivoFinalizacionPelea.Nocaut,
                versionEsperada: 1,
                limiteSegundos: 600);

            Assert.False(validacion.EsValido);
            Assert.Equal(409, validacion.CodigoHttp);
        }

        [Fact]
        public void PermiteNocautInmediatoCuandoPeleaEstaEnRuedo()
        {
            var inicio = new DateTimeOffset(2026, 11, 17, 20, 0, 0, TimeSpan.Zero);
            var pelea = CrearPeleaBase(
                EstadoPelea.EnRuedo,
                duracionSegundos: 0,
                fechaInicioReloj: inicio);

            var validacion = ReglasRuedo.ValidarSolicitudDictamen(
                pelea,
                ResultadoPelea.VictoriaAzul,
                MotivoFinalizacionPelea.Nocaut,
                versionEsperada: 1,
                limiteSegundos: 600,
                fechaActual: inicio.AddMilliseconds(300));

            Assert.True(validacion.EsValido);
            Assert.Equal(0, validacion.DuracionFinalSegundos);
        }

        [Fact]
        public void RechazaTablasConPeleaPausadaDebajoDelLimite()
        {
            var pelea = CrearPeleaBase(EstadoPelea.Pausada, duracionSegundos: 599);

            var validacion = ReglasRuedo.ValidarSolicitudDictamen(
                pelea,
                ResultadoPelea.Tablas,
                MotivoFinalizacionPelea.LimiteTiempo,
                versionEsperada: 1,
                limiteSegundos: 600);

            Assert.False(validacion.EsValido);
            Assert.Equal(400, validacion.CodigoHttp);
        }
    }
}
