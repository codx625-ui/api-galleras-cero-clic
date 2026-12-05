using SilogisApi.Models;
using SilogisApi.Services;
using Xunit;

namespace PruebasGallera
{
    public class PruebasElegibilidadYVentanas
    {
        private static GalloCombate CrearGallo(
            int id,
            int galponId = 1,
            int participacionesPermitidas = 1,
            EstadoSanitarioGallo estadoSanitario = EstadoSanitarioGallo.Aprobado,
            bool galponSuspendida = false)
        {
            return new GalloCombate
            {
                Id = id,
                EventoId = 1,
                GalponId = galponId,
                NumeroAnillo = $"AN-{id:D3}",
                CasillaJaula = $"{id:D4}",
                PesoGramos = 2150m,
                EstadoSanitario = estadoSanitario,
                ParticipacionesPermitidas = participacionesPermitidas,
                Galpon = new Galpon
                {
                    Id = galponId,
                    EventoId = 1,
                    NombreGalpon = $"Galpón {galponId}",
                    NombreDuenio = $"Dueño {galponId}",
                    DocumentoIdentidad = $"4000000{galponId}",
                    Telefono = $"98765432{galponId}",
                    Suspendida = galponSuspendida
                }
            };
        }

        [Theory]
        [InlineData(299, false)]
        [InlineData(300, true)]
        [InlineData(450, true)]
        [InlineData(600, true)]
        [InlineData(601, false)]
        public void ValidarDuracionVentana_SoloPermiteEntreCincoYDiezMinutos(int segundos, bool esValida)
        {
            var error = ReglasElegibilidadGallo.ValidarDuracionVentana(segundos);
            Assert.Equal(esValida, error is null);
        }

        [Fact]
        public void EvaluarVentana_BloqueaPagosMientrasEstaAbiertaYVencidaDesbloqueaAutomaticamente()
        {
            var inicio = new DateTimeOffset(2026, 11, 21, 15, 0, 0, TimeSpan.Zero);
            var ventana = new VentanaApuestasPelea
            {
                Id = 1,
                EventoId = 1,
                PeleaId = 10,
                Estado = EstadoVentanaApuestas.Abierta,
                DuracionSegundos = 300,
                FechaInicioUtc = inicio,
                FechaFinProgramadaUtc = inicio.AddSeconds(300)
            };

            // A mitad de la ventana: registros habilitados, pagos bloqueados
            var evalActiva = ReglasElegibilidadGallo.EvaluarVentana(ventana, inicio.AddSeconds(120));
            Assert.Equal(EstadoVentanaApuestas.Abierta, evalActiva.EstadoEfectivo);
            Assert.True(evalActiva.EstaAbiertaVigente);
            Assert.True(evalActiva.RegistrosPublicosHabilitados);
            Assert.True(evalActiva.PagosBloqueados);
            Assert.Equal(180, evalActiva.SegundosRestantes);

            // Al vencer los 5 minutos: se cierra automaticamente por tiempo y desbloquea pagos
            var evalVencida = ReglasElegibilidadGallo.EvaluarVentana(ventana, inicio.AddSeconds(301));
            Assert.Equal(EstadoVentanaApuestas.CerradaPorTiempo, evalVencida.EstadoEfectivo);
            Assert.False(evalVencida.EstaAbiertaVigente);
            Assert.True(evalVencida.ExpiroPorTiempo);
            Assert.False(evalVencida.RegistrosPublicosHabilitados);
            Assert.False(evalVencida.PagosBloqueados);
            Assert.Equal(0, evalVencida.SegundosRestantes);
        }

        [Fact]
        public void EvaluarGallo_BloqueaEnPeleaYYaParticipoYDesbloqueaConReingreso()
        {
            var gallo = CrearGallo(1, galponId: 1, participacionesPermitidas: 1);

            // 1. Sin peleas: Disponible
            var evalDisponible = ReglasElegibilidadGallo.EvaluarGallo(gallo, Array.Empty<PeleaCombate>());
            Assert.Equal(EstadoElegibilidadGallo.Disponible, evalDisponible.Estado);
            Assert.True(evalDisponible.PuedeCrearNuevaPelea);
            Assert.False(evalDisponible.PuedeReingresar);

            // 2. Programado: no puede crear otra pelea, si puede recibir pacto de duenios sobre esa pelea
            var peleaProgramada = new PeleaCombate { Id = 10, NumeroPelea = 1, GalloRojoId = 1, GalloAzulId = 2, Estado = EstadoPelea.Programada };
            var evalProgramado = ReglasElegibilidadGallo.EvaluarGallo(gallo, new[] { peleaProgramada });
            Assert.Equal(EstadoElegibilidadGallo.Programado, evalProgramado.Estado);
            Assert.False(evalProgramado.PuedeCrearNuevaPelea);
            Assert.True(evalProgramado.PuedePactarEnPeleaProgramada);
            Assert.Equal(10, evalProgramado.PeleaProgramadaId);

            // 3. En ruedo: bloqueado completamente
            var peleaEnRuedo = new PeleaCombate { Id = 10, NumeroPelea = 1, GalloRojoId = 1, GalloAzulId = 2, Estado = EstadoPelea.EnRuedo };
            var evalEnPelea = ReglasElegibilidadGallo.EvaluarGallo(gallo, new[] { peleaEnRuedo });
            Assert.Equal(EstadoElegibilidadGallo.EnPelea, evalEnPelea.Estado);
            Assert.False(evalEnPelea.PuedeCrearNuevaPelea);
            Assert.False(evalEnPelea.PuedePactarEnPeleaProgramada);
            Assert.False(evalEnPelea.PuedeReingresar);

            // 4. Finalizada (1 pelea de 1 permitida): bloqueado como YaParticipo, pero puede reingresar
            var peleaFinalizada = new PeleaCombate { Id = 10, NumeroPelea = 1, GalloRojoId = 1, GalloAzulId = 2, Estado = EstadoPelea.Finalizada };
            var evalYaParticipo = ReglasElegibilidadGallo.EvaluarGallo(gallo, new[] { peleaFinalizada });
            Assert.Equal(EstadoElegibilidadGallo.YaParticipo, evalYaParticipo.Estado);
            Assert.False(evalYaParticipo.PuedeCrearNuevaPelea);
            Assert.False(evalYaParticipo.PuedePactarEnPeleaProgramada);
            Assert.True(evalYaParticipo.PuedeReingresar);

            // 5. Re-habilitado (ParticipacionesPermitidas = 2): vuelve a quedar habilitado
            gallo.ParticipacionesPermitidas = 2;
            var evalReingresado = ReglasElegibilidadGallo.EvaluarGallo(gallo, new[] { peleaFinalizada });
            Assert.Equal(EstadoElegibilidadGallo.HabilitadoReingreso, evalReingresado.Estado);
            Assert.True(evalReingresado.PuedeCrearNuevaPelea);
            Assert.False(evalReingresado.PuedeReingresar);

            // 6. Tras completar la segunda pelea: vuelve a bloquearse
            var peleaFinalizada2 = new PeleaCombate { Id = 11, NumeroPelea = 5, GalloRojoId = 3, GalloAzulId = 1, Estado = EstadoPelea.Finalizada };
            var evalTrasSegunda = ReglasElegibilidadGallo.EvaluarGallo(gallo, new[] { peleaFinalizada, peleaFinalizada2 });
            Assert.Equal(EstadoElegibilidadGallo.YaParticipo, evalTrasSegunda.Estado);
            Assert.False(evalTrasSegunda.PuedeCrearNuevaPelea);
            Assert.True(evalTrasSegunda.PuedeReingresar);
            Assert.Equal(2, evalTrasSegunda.CantidadParticipacionesCompletadas);
        }

        [Fact]
        public void MapeadorTvPublica_IncluyeVentanaApuestasPublicaSinFiltrarDatosSensibles()
        {
            var ahora = DateTimeOffset.UtcNow;
            var interno = new DatosTvEnVivoDto
            {
                Evento = new EventoGallera
                {
                    Id = 1,
                    Nombre = "Torneo Nacional",
                    CodigoPublico = "ev_a1b2c3d4e5f6a7b8c9d0",
                    Estado = EstadoEvento.EnProgreso,
                    TiempoLimiteSegundos = 600
                },
                VentanaApuestas = new VentanaApuestasEstadoDto
                {
                    Id = 5,
                    EventoId = 1,
                    PeleaId = 20,
                    NumeroPelea = 1,
                    NombreGalponRoja = "El Gavilán",
                    NombreGalponAzul = "Los Laureles",
                    Estado = EstadoVentanaApuestas.Abierta,
                    DuracionSegundos = 300,
                    FechaInicioUtc = ahora.AddSeconds(-30),
                    FechaFinProgramadaUtc = ahora.AddSeconds(270),
                    SegundosRestantes = 270,
                    EstaAbiertaVigente = true,
                    PagosBloqueados = true,
                    NombreUsuarioApertura = "Admin Secreto"
                }
            };

            var publico = MapeadorTvPublica.Convertir(interno);

            Assert.NotNull(publico.VentanaApuestas);
            Assert.Equal(EstadoVentanaApuestas.Abierta, publico.VentanaApuestas!.Estado);
            Assert.True(publico.VentanaApuestas.PagosBloqueados);
            Assert.True(publico.VentanaApuestas.SegundosRestantes > 0);
            Assert.Equal(1, publico.VentanaApuestas.NumeroPelea);
            Assert.Equal("El Gavilán", publico.VentanaApuestas.NombreGalponRoja);
            Assert.Contains("Pelea #1", publico.VentanaApuestas.MensajeEstado);
        }

        [Fact]
        public void EvaluarVentana_AbiertaSinLimiteNoExpiraHastaCuentaRegresivaDelJuez()
        {
            var inicio = new DateTimeOffset(2026, 11, 24, 15, 0, 0, TimeSpan.Zero);
            var ventanaLibre = new VentanaApuestasPelea
            {
                Id = 2,
                EventoId = 1,
                PeleaId = 11,
                Estado = EstadoVentanaApuestas.Abierta,
                DuracionSegundos = 0,
                FechaInicioUtc = inicio,
                FechaFinProgramadaUtc = null
            };

            // Incluso 2 horas después sigue abierta sin expirar
            var evalLibre = ReglasElegibilidadGallo.EvaluarVentana(ventanaLibre, inicio.AddHours(2));
            Assert.Equal(EstadoVentanaApuestas.Abierta, evalLibre.EstadoEfectivo);
            Assert.True(evalLibre.EstaAbiertaVigente);
            Assert.True(evalLibre.SinLimiteTiempo);
            Assert.False(evalLibre.EnCuentaRegresiva);
            Assert.False(evalLibre.ExpiroPorTiempo);

            // Al disparar el juez la cuenta regresiva de 5 minutos
            var inicioCuenta = inicio.AddHours(2);
            ventanaLibre.Estado = EstadoVentanaApuestas.CuentaRegresivaCierre;
            ventanaLibre.DuracionSegundos = 300;
            ventanaLibre.FechaInicioCuentaRegresivaUtc = inicioCuenta;
            ventanaLibre.FechaFinProgramadaUtc = inicioCuenta.AddSeconds(300);

            var evalEnCuenta = ReglasElegibilidadGallo.EvaluarVentana(ventanaLibre, inicioCuenta.AddSeconds(60));
            Assert.Equal(EstadoVentanaApuestas.CuentaRegresivaCierre, evalEnCuenta.EstadoEfectivo);
            Assert.True(evalEnCuenta.EstaAbiertaVigente);
            Assert.True(evalEnCuenta.EnCuentaRegresiva);
            Assert.False(evalEnCuenta.SinLimiteTiempo);
            Assert.Equal(240, evalEnCuenta.SegundosRestantes);

            // Al llegar a 00:00 se cierra automáticamente
            var evalCerrada = ReglasElegibilidadGallo.EvaluarVentana(ventanaLibre, inicioCuenta.AddSeconds(300));
            Assert.Equal(EstadoVentanaApuestas.CerradaPorTiempo, evalCerrada.EstadoEfectivo);
            Assert.False(evalCerrada.EstaAbiertaVigente);
            Assert.False(evalCerrada.EnCuentaRegresiva);
            Assert.True(evalCerrada.ExpiroPorTiempo);
            Assert.Equal(0, evalCerrada.SegundosRestantes);
        }
    }
}
