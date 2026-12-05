using SilogisApi.Models;
using Xunit;

namespace SilogisApi.Pruebas
{
    public class PruebasMotorApuestas
    {
        private static EventoGallera CrearEvento(decimal comisionVictoria = 10m, decimal comisionEmpate = 5m)
            => new()
            {
                Id = 1,
                Nombre = "Derbi de Prueba",
                PorcentajeComisionApuesta = comisionVictoria,
                PorcentajeComisionEmpate = comisionEmpate
            };

        private static PeleaCombate CrearPelea(
            EstadoPelea estado = EstadoPelea.Programada,
            ResultadoPelea resultado = ResultadoPelea.Pendiente)
            => new()
            {
                Id = 10,
                EventoId = 1,
                NumeroPelea = 1,
                Estado = estado,
                Resultado = resultado
            };

        private static AporteApuesta CrearAporte(
            int id,
            LadoApuesta lado,
            decimal monto,
            EstadoAporteApuesta estado = EstadoAporteApuesta.Pendiente)
            => new()
            {
                Id = id,
                EventoId = 1,
                PeleaId = 10,
                Lado = lado,
                NombreApostador = $"APOSTADOR {id}",
                MontoAportadoSoles = monto,
                Estado = estado,
                FechaRegistro = DateTimeOffset.UtcNow.AddMinutes(id)
            };

        [Fact]
        public void EjecutarCalceFifo_CasaEnOrdenDeLlegadaYDejaRemanenteParcial()
        {
            var ahora = DateTimeOffset.UtcNow;
            var rojo1 = CrearAporte(1, LadoApuesta.Rojo, 100m);
            var rojo2 = CrearAporte(2, LadoApuesta.Rojo, 150m);
            var azul1 = CrearAporte(3, LadoApuesta.Azul, 180m);

            var calces = MotorCalculoApuestas.EjecutarCalceFifo(azul1, new[] { rojo1, rojo2 }, ahora);

            Assert.Equal(2, calces.Count);
            Assert.Equal(100m, calces[0].MontoEmparejadoSoles);
            Assert.Equal(1, calces[0].AporteRojoId);
            Assert.Equal(80m, calces[1].MontoEmparejadoSoles);
            Assert.Equal(2, calces[1].AporteRojoId);

            Assert.Equal(EstadoAporteApuesta.EmparejadoTotal, rojo1.Estado);
            Assert.Equal(EstadoAporteApuesta.EmparejadoParcial, rojo2.Estado);
            Assert.Equal(80m, rojo2.MontoEmparejadoSoles);
            Assert.Equal(70m, MotorCalculoApuestas.CalcularRemanenteSinCalce(rojo2));
            Assert.Equal(EstadoAporteApuesta.EmparejadoTotal, azul1.Estado);
            Assert.Equal(180m, azul1.MontoEmparejadoSoles);
        }

        [Fact]
        public void CalcularTotalesPelea_ExcluyeAportesAnulados()
        {
            var evento = CrearEvento();
            var pelea = CrearPelea();
            var rojoVigente = CrearAporte(1, LadoApuesta.Rojo, 200m);
            var rojoAnulado = CrearAporte(2, LadoApuesta.Rojo, 500m, EstadoAporteApuesta.Cancelado);
            var azulVigente = CrearAporte(3, LadoApuesta.Azul, 150m);

            var calces = MotorCalculoApuestas.EjecutarCalceFifo(
                azulVigente,
                new[] { rojoVigente },
                DateTimeOffset.UtcNow);

            var totales = MotorCalculoApuestas.CalcularTotalesPelea(
                pelea,
                evento,
                new[] { rojoVigente, rojoAnulado, azulVigente },
                calces);

            Assert.Equal(200m, totales.TotalAportadoRojoSoles);
            Assert.Equal(150m, totales.TotalAportadoAzulSoles);
            Assert.Equal(150m, totales.TotalEmparejadoSoles);
            Assert.Equal(50m, totales.PendienteRojoSoles);
            Assert.Equal(0m, totales.PendienteAzulSoles);
            Assert.Equal(2, totales.CantidadAportesVigentes);
            Assert.Equal(1, totales.CantidadAportesAnulados);
        }

        [Fact]
        public void AplicarReembolsoAnticipado_EnRuedo_DevuelveSoloRemanenteSinDescontarCalce()
        {
            var ahora = DateTimeOffset.UtcNow;
            var rojo = CrearAporte(1, LadoApuesta.Rojo, 500m);
            var azul = CrearAporte(2, LadoApuesta.Azul, 300m);
            var calces = MotorCalculoApuestas.EjecutarCalceFifo(azul, new[] { rojo }, ahora);
            var pelea = CrearPelea(EstadoPelea.EnRuedo);

            var devuelto = MotorCalculoApuestas.AplicarReembolsoAnticipado(rojo, pelea, "Operador 1", ahora);

            Assert.Equal(200m, devuelto);
            Assert.Equal(EstadoAporteApuesta.EmparejadoParcial, rojo.Estado);
            Assert.Equal(200m, rojo.MontoReembolsoAnticipadoEntregadoSoles);
            Assert.Equal(0m, MotorCalculoApuestas.CalcularRemanenteSinCalce(rojo));
            Assert.False(rojo.Entregado);
            Assert.Single(calces);
        }

        [Fact]
        public void AplicarReembolsoAnticipado_ConCeroCalce_CierraComoReembolsadoYEntregado()
        {
            var ahora = DateTimeOffset.UtcNow;
            var rojo = CrearAporte(1, LadoApuesta.Rojo, 120m);
            var pelea = CrearPelea(EstadoPelea.EnRuedo);

            var devuelto = MotorCalculoApuestas.AplicarReembolsoAnticipado(rojo, pelea, "Operador 1", ahora);

            Assert.Equal(120m, devuelto);
            Assert.Equal(EstadoAporteApuesta.Reembolsado, rojo.Estado);
            Assert.True(rojo.Entregado);
            Assert.Equal(0m, MotorCalculoApuestas.CalcularPendienteEntrega(rojo));
        }

        [Fact]
        public void AplicarReembolsoAnticipado_RechazaSiPeleaSigueProgramada()
        {
            var rojo = CrearAporte(1, LadoApuesta.Rojo, 100m);
            var pelea = CrearPelea(EstadoPelea.Programada);

            Assert.Throws<InvalidOperationException>(() =>
                MotorCalculoApuestas.AplicarReembolsoAnticipado(rojo, pelea, "Operador 1", DateTimeOffset.UtcNow));
        }

        [Fact]
        public void LiquidarPelea_VictoriaConReembolsoAnticipadoPrevio_CalculaPendienteExacto()
        {
            var ahora = DateTimeOffset.UtcNow;
            var evento = CrearEvento(comisionVictoria: 10m);
            var rojo = CrearAporte(1, LadoApuesta.Rojo, 500m);
            var azul = CrearAporte(2, LadoApuesta.Azul, 300m);
            var calces = MotorCalculoApuestas.EjecutarCalceFifo(azul, new[] { rojo }, ahora);

            var peleaEnRuedo = CrearPelea(EstadoPelea.EnRuedo);
            MotorCalculoApuestas.AplicarReembolsoAnticipado(rojo, peleaEnRuedo, "Operador 1", ahora);

            peleaEnRuedo.Estado = EstadoPelea.Finalizada;
            peleaEnRuedo.Resultado = ResultadoPelea.VictoriaRoja;

            var resultado = MotorCalculoApuestas.LiquidarPelea(
                peleaEnRuedo,
                evento,
                new[] { rojo, azul },
                calces,
                "Operador 1",
                ahora.AddMinutes(5));

            Assert.Equal(300m, resultado.TotalEmparejadoSoles);
            Assert.Equal(60m, resultado.ComisionRetenidaSoles);
            Assert.Equal(540m, resultado.TotalPremiosSoles);
            Assert.Equal(200m, resultado.TotalDevolucionesSoles);
            Assert.Equal(540m, MotorCalculoApuestas.CalcularPendienteEntrega(rojo));
            Assert.Equal(0m, MotorCalculoApuestas.CalcularPendienteEntrega(azul));
        }

        [Fact]
        public void LiquidarPelea_TablasConReembolsoAnticipado_DescuentaSoloComisionRestante()
        {
            var ahora = DateTimeOffset.UtcNow;
            var evento = CrearEvento(comisionVictoria: 10m, comisionEmpate: 5m);
            var rojo = CrearAporte(1, LadoApuesta.Rojo, 500m);
            var azul = CrearAporte(2, LadoApuesta.Azul, 300m);
            var calces = MotorCalculoApuestas.EjecutarCalceFifo(azul, new[] { rojo }, ahora);

            var pelea = CrearPelea(EstadoPelea.EnRuedo);
            MotorCalculoApuestas.AplicarReembolsoAnticipado(rojo, pelea, "Operador 1", ahora);

            pelea.Estado = EstadoPelea.Finalizada;
            pelea.Resultado = ResultadoPelea.Tablas;

            var resultado = MotorCalculoApuestas.LiquidarPelea(
                pelea,
                evento,
                new[] { rojo, azul },
                calces,
                "Operador 1",
                ahora.AddMinutes(8));

            Assert.Equal(30m, resultado.ComisionRetenidaSoles);
            Assert.Equal(485m, rojo.MontoReembolsadoSoles);
            Assert.Equal(285m, MotorCalculoApuestas.CalcularPendienteEntrega(rojo));
            Assert.Equal(285m, MotorCalculoApuestas.CalcularPendienteEntrega(azul));
        }

        [Fact]
        public void LiquidarPelea_SinCalces_Devuelve100PorCientoComoReembolsado()
        {
            var ahora = DateTimeOffset.UtcNow;
            var evento = CrearEvento();
            var rojo = CrearAporte(1, LadoApuesta.Rojo, 250m);
            var pelea = CrearPelea(EstadoPelea.Finalizada, ResultadoPelea.VictoriaRoja);

            var resultado = MotorCalculoApuestas.LiquidarPelea(
                pelea,
                evento,
                new[] { rojo },
                Array.Empty<EmparejamientoApuesta>(),
                "Operador 1",
                ahora);

            Assert.Equal(0m, resultado.ComisionRetenidaSoles);
            Assert.Equal(250m, resultado.TotalDevolucionesSoles);
            Assert.Equal(EstadoAporteApuesta.Reembolsado, rojo.Estado);
            Assert.Equal(250m, MotorCalculoApuestas.CalcularPendienteEntrega(rojo));
        }

        [Theory]
        [InlineData("12345678", "987654321", true)]
        [InlineData(null, null, true)]
        [InlineData("1234567", null, false)]
        [InlineData("12345678", "887654321", false)]
        public void ValidarContactoPeruano_ValidaDniYCelular(
            string? dni,
            string? telefono,
            bool debeSerValido)
        {
            var error = MotorCalculoApuestas.ValidarContactoPeruano(dni, telefono);
            Assert.Equal(debeSerValido, error is null);
        }

        [Fact]
        public void EtiquetasDeEstado_EstanEnEspanolLegible()
        {
            Assert.Equal("En espera", MotorCalculoApuestas.ObtenerEtiquetaEstadoAporte(EstadoAporteApuesta.Pendiente));
            Assert.Equal("Calzado parcial", MotorCalculoApuestas.ObtenerEtiquetaEstadoAporte(EstadoAporteApuesta.EmparejadoParcial));
            Assert.Equal("Calzado total", MotorCalculoApuestas.ObtenerEtiquetaEstadoAporte(EstadoAporteApuesta.EmparejadoTotal));
            Assert.Equal("Reembolsado", MotorCalculoApuestas.ObtenerEtiquetaEstadoAporte(EstadoAporteApuesta.Reembolsado));
            Assert.Equal("Liquidado", MotorCalculoApuestas.ObtenerEtiquetaEstadoAporte(EstadoAporteApuesta.Liquidado));
            Assert.Equal("Cancelado", MotorCalculoApuestas.ObtenerEtiquetaEstadoAporte(EstadoAporteApuesta.Cancelado));
        }

        [Fact]
        public void LiquidarPelea_PerdedorConReembolsoAnticipadoCompleto_MarcaEntregadoAutomaticamente()
        {
            var ahora = DateTimeOffset.UtcNow;
            var evento = CrearEvento(comisionVictoria: 10m);
            var rojo = CrearAporte(1, LadoApuesta.Rojo, 500m);
            var azul = CrearAporte(2, LadoApuesta.Azul, 300m);
            var calces = MotorCalculoApuestas.EjecutarCalceFifo(azul, new[] { rojo }, ahora);

            var pelea = CrearPelea(EstadoPelea.EnRuedo);
            MotorCalculoApuestas.AplicarReembolsoAnticipado(rojo, pelea, "Operador 1", ahora);

            pelea.Estado = EstadoPelea.Finalizada;
            pelea.Resultado = ResultadoPelea.VictoriaAzul;

            MotorCalculoApuestas.LiquidarPelea(
                pelea,
                evento,
                new[] { rojo, azul },
                calces,
                "Operador 1",
                ahora.AddMinutes(5));

            Assert.True(rojo.Entregado);
            Assert.Equal(0m, MotorCalculoApuestas.CalcularPendienteEntrega(rojo));
            Assert.Equal(540m, MotorCalculoApuestas.CalcularPendienteEntrega(azul));
        }

        [Fact]
        public void LiquidarPelea_RechazaDobleLiquidacion()
        {
            var ahora = DateTimeOffset.UtcNow;
            var evento = CrearEvento();
            var rojo = CrearAporte(1, LadoApuesta.Rojo, 100m);
            var azul = CrearAporte(2, LadoApuesta.Azul, 100m);
            var calces = MotorCalculoApuestas.EjecutarCalceFifo(azul, new[] { rojo }, ahora);
            var pelea = CrearPelea(EstadoPelea.Finalizada, ResultadoPelea.VictoriaRoja);

            MotorCalculoApuestas.LiquidarPelea(pelea, evento, new[] { rojo, azul }, calces, "Operador 1", ahora);

            Assert.Throws<InvalidOperationException>(() =>
                MotorCalculoApuestas.LiquidarPelea(pelea, evento, new[] { rojo, azul }, calces, "Operador 1", ahora));
        }

        [Fact]
        public void EjecutarCalcePactoDirecto_ConGabela_LiquidaConCuadreExactoEnVictoriaYEmpate()
        {
            var ahora = DateTimeOffset.UtcNow;
            var evento = CrearEvento(comisionVictoria: 10m, comisionEmpate: 5m);
            var rojo = CrearAporte(1, LadoApuesta.Rojo, 100m);
            rojo.NombreApostador = "JUAN PEREZ";
            var azul = CrearAporte(2, LadoApuesta.Azul, 80m);
            azul.NombreApostador = "PEDRO GOMEZ";

            var emparejamiento = MotorCalculoApuestas.EjecutarCalcePactoDirecto(rojo, azul, pactoApuestaId: 50, ahora);

            Assert.Equal(100m, emparejamiento.MontoRojoSoles);
            Assert.Equal(80m, emparejamiento.MontoAzulSoles);
            Assert.Equal(180m, MotorCalculoApuestas.ObtenerPozoCalce(emparejamiento));
            Assert.Equal(EstadoAporteApuesta.EmparejadoTotal, rojo.Estado);
            Assert.Equal(EstadoAporteApuesta.EmparejadoTotal, azul.Estado);

            var pelea = CrearPelea(EstadoPelea.Finalizada, ResultadoPelea.VictoriaAzul);
            pelea.DuracionSegundos = 95;
            pelea.FechaInicio = ahora.AddMinutes(-2);
            pelea.MotivoFin = MotivoFinalizacionPelea.Nocaut;

            var resultado = MotorCalculoApuestas.LiquidarPelea(
                pelea,
                evento,
                new[] { rojo, azul },
                new[] { emparejamiento },
                "Operador 1",
                ahora.AddMinutes(3));

            // Pozo S/ 180, comisión 10% = S/ 18, premio Azul = S/ 162 -> 162 + 18 = 180 exacto
            Assert.Equal(180m, resultado.PozoCasadoTotalSoles);
            Assert.Equal(18m, resultado.ComisionRetenidaSoles);
            Assert.Equal(162m, resultado.TotalPremiosSoles);
            Assert.Equal(162m, MotorCalculoApuestas.CalcularPendienteEntrega(azul));
            Assert.Equal(0m, MotorCalculoApuestas.CalcularPendienteEntrega(rojo));
        }

        [Fact]
        public void EjecutarCalcePactoDirecto_ConGabelaEnEmpate_CobraComisionProporcionalACadaLado()
        {
            var ahora = DateTimeOffset.UtcNow;
            var evento = CrearEvento(comisionVictoria: 10m, comisionEmpate: 5m);
            var rojo = CrearAporte(1, LadoApuesta.Rojo, 100m);
            rojo.NombreApostador = "JUAN PEREZ";
            var azul = CrearAporte(2, LadoApuesta.Azul, 80m);
            azul.NombreApostador = "PEDRO GOMEZ";

            var emp = MotorCalculoApuestas.EjecutarCalcePactoDirecto(rojo, azul, 51, ahora);
            var pelea = CrearPelea(EstadoPelea.Finalizada, ResultadoPelea.Tablas);
            pelea.DuracionSegundos = 600;
            pelea.FechaInicio = ahora.AddMinutes(-10);
            pelea.MotivoFin = MotivoFinalizacionPelea.LimiteTiempo;

            var resultado = MotorCalculoApuestas.LiquidarPelea(
                pelea, evento, new[] { rojo, azul }, new[] { emp }, "Operador 1", ahora);

            // 5% de 100 = 5, 5% de 80 = 4 -> total comisión 9; devoluciones 95 + 76 = 171; 171 + 9 = 180
            Assert.Equal(9m, resultado.ComisionRetenidaSoles);
            Assert.Equal(95m, rojo.MontoReembolsadoSoles);
            Assert.Equal(76m, azul.MontoReembolsadoSoles);
        }

        [Fact]
        public void EjecutarCalcePactoGrupal_UnoContraTres_ReparteEmparejamientosYPremiosExactos()
        {
            var ahora = DateTimeOffset.UtcNow;
            var evento = CrearEvento(comisionVictoria: 10m);
            var rojo1 = CrearAporte(1, LadoApuesta.Rojo, 500m);
            rojo1.NombreApostador = "CARLOS RUIZ";

            var azul1 = CrearAporte(2, LadoApuesta.Azul, 200m);
            azul1.NombreApostador = "LUIS DIAZ";
            var azul2 = CrearAporte(3, LadoApuesta.Azul, 200m);
            azul2.NombreApostador = "MIGUEL SOTO";
            var azul3 = CrearAporte(4, LadoApuesta.Azul, 100m);
            azul3.NombreApostador = "JOSE RAMOS";

            var calces = MotorCalculoApuestas.EjecutarCalcePactoGrupal(
                new[] { rojo1 },
                new[] { azul1, azul2, azul3 },
                pactoApuestaId: 77,
                ahora);

            Assert.Equal(3, calces.Count);
            Assert.Equal(EstadoAporteApuesta.EmparejadoTotal, rojo1.Estado);
            Assert.All(new[] { azul1, azul2, azul3 }, a => Assert.Equal(EstadoAporteApuesta.EmparejadoTotal, a.Estado));

            var pelea = CrearPelea(EstadoPelea.Finalizada, ResultadoPelea.VictoriaAzul);
            pelea.DuracionSegundos = 140;
            pelea.FechaInicio = ahora.AddMinutes(-3);
            pelea.MotivoFin = MotivoFinalizacionPelea.Nocaut;

            var resultado = MotorCalculoApuestas.LiquidarPelea(
                pelea,
                evento,
                new[] { rojo1, azul1, azul2, azul3 },
                calces,
                "Operador 1",
                ahora);

            Assert.Equal(1000m, resultado.PozoCasadoTotalSoles);
            Assert.Equal(100m, resultado.ComisionRetenidaSoles);
            Assert.Equal(900m, resultado.TotalPremiosSoles);
            Assert.Equal(360m, azul1.MontoPremioPagadoSoles);
            Assert.Equal(360m, azul2.MontoPremioPagadoSoles);
            Assert.Equal(180m, azul3.MontoPremioPagadoSoles);
        }

        [Fact]
        public void PrevieneAutocalce_EnPactoDirectoYEnBolsaFifo_PermiteHomonimosConDniDistinto()
        {
            var ahora = DateTimeOffset.UtcNow;

            var rMismo = CrearAporte(1, LadoApuesta.Rojo, 100m);
            rMismo.NombreApostador = "José   Pérez";
            var aMismo = CrearAporte(2, LadoApuesta.Azul, 100m);
            aMismo.NombreApostador = "JOSE PEREZ";

            Assert.Throws<InvalidOperationException>(() =>
                MotorCalculoApuestas.EjecutarCalcePactoDirecto(rMismo, aMismo, 1, ahora));

            // En bolsa FIFO, salta su propia oferta y casa con el siguiente
            var otroRojo = CrearAporte(3, LadoApuesta.Rojo, 100m);
            otroRojo.NombreApostador = "MARIA LOPEZ";
            var calcesFifo = MotorCalculoApuestas.EjecutarCalceFifo(aMismo, new[] { rMismo, otroRojo }, ahora);

            Assert.Single(calcesFifo);
            Assert.Equal(otroRojo.Id, calcesFifo[0].AporteRojoId);
            Assert.Equal(EstadoAporteApuesta.Pendiente, rMismo.Estado);

            // Homónimos con DNI distinto sí pueden pactar
            var homonimo1 = CrearAporte(4, LadoApuesta.Rojo, 100m);
            homonimo1.NombreApostador = "JUAN PEREZ";
            homonimo1.DocumentoIdentidad = "11111111";
            var homonimo2 = CrearAporte(5, LadoApuesta.Azul, 100m);
            homonimo2.NombreApostador = "JUAN PEREZ";
            homonimo2.DocumentoIdentidad = "22222222";

            var empHomonimos = MotorCalculoApuestas.EjecutarCalcePactoDirecto(homonimo1, homonimo2, 2, ahora);
            Assert.Equal(100m, empHomonimos.MontoEmparejadoSoles);
        }

        [Fact]
        public void EjecutarCalceFifo_ConAporteContrapartePreferido_CasaPrimeroConOfertaElegida()
        {
            var ahora = DateTimeOffset.UtcNow;
            var rojo1 = CrearAporte(1, LadoApuesta.Rojo, 100m);
            var rojo2 = CrearAporte(2, LadoApuesta.Rojo, 100m);
            var azul = CrearAporte(3, LadoApuesta.Azul, 120m);

            var calces = MotorCalculoApuestas.EjecutarCalceFifo(
                azul,
                new[] { rojo1, rojo2 },
                ahora,
                aporteContrapartePreferidoId: rojo2.Id,
                soloContraAporteElegido: true);

            Assert.Single(calces);
            Assert.Equal(rojo2.Id, calces[0].AporteRojoId);
            Assert.Equal(100m, calces[0].MontoEmparejadoSoles);
            Assert.Equal(20m, MotorCalculoApuestas.CalcularRemanenteSinCalce(azul));
            Assert.Equal(EstadoAporteApuesta.Pendiente, rojo1.Estado);
        }

        [Fact]
        public void AnularPacto_AntesDeSuelta_AnulaAportesYEmparejamientosYRechazaSiYaInicio()
        {
            var ahora = DateTimeOffset.UtcNow;
            var rojo = CrearAporte(1, LadoApuesta.Rojo, 150m);
            var azul = CrearAporte(2, LadoApuesta.Azul, 150m);
            var emp = MotorCalculoApuestas.EjecutarCalcePactoDirecto(rojo, azul, 90, ahora);
            var pacto = new PactoApuesta
            {
                Id = 90,
                CodigoPacto = "PAC-000090",
                Modalidad = ModalidadApuesta.PactoDirecto,
                MontoTotalRojoSoles = 150m,
                MontoTotalAzulSoles = 150m,
                Estado = EstadoPactoApuesta.Vigente
            };

            var peleaEnRuedo = CrearPelea(EstadoPelea.EnRuedo);
            Assert.Throws<InvalidOperationException>(() =>
                MotorCalculoApuestas.AnularPacto(pacto, peleaEnRuedo, new[] { rojo, azul }, new[] { emp }, "Op 1", "Error", ahora));

            var peleaProgramada = CrearPelea(EstadoPelea.Programada);
            MotorCalculoApuestas.AnularPacto(pacto, peleaProgramada, new[] { rojo, azul }, new[] { emp }, "Op 1", "Mutuo acuerdo", ahora);

            Assert.Equal(EstadoPactoApuesta.Anulado, pacto.Estado);
            Assert.Equal(EstadoEmparejamientoApuesta.Anulado, emp.Estado);
            Assert.Equal(EstadoAporteApuesta.Cancelado, rojo.Estado);
            Assert.Equal(EstadoAporteApuesta.Cancelado, azul.Estado);
            Assert.Equal(0m, rojo.MontoEmparejadoSoles);
            Assert.Equal(0m, azul.MontoEmparejadoSoles);
        }

        [Fact]
        public void LiquidarPelea_CerradaSinSueltaCeroSegundos_Devuelve100PorCientoSinComision()
        {
            var ahora = DateTimeOffset.UtcNow;
            var evento = CrearEvento(comisionVictoria: 10m, comisionEmpate: 5m);
            var rojo = CrearAporte(1, LadoApuesta.Rojo, 300m);
            var azul = CrearAporte(2, LadoApuesta.Azul, 300m);
            var emp = MotorCalculoApuestas.EjecutarCalcePactoDirecto(rojo, azul, 99, ahora);

            var peleaSinSuelta = CrearPelea(EstadoPelea.Finalizada, ResultadoPelea.VictoriaRoja);
            peleaSinSuelta.DuracionSegundos = 0;
            peleaSinSuelta.FechaInicio = null;
            peleaSinSuelta.MotivoFin = MotivoFinalizacionPelea.Abandono;

            Assert.True(MotorCalculoApuestas.EsPeleaSinSuelta(peleaSinSuelta));

            var resultado = MotorCalculoApuestas.LiquidarPelea(
                peleaSinSuelta,
                evento,
                new[] { rojo, azul },
                new[] { emp },
                "Operador 1",
                ahora);

            Assert.Equal(0m, resultado.ComisionRetenidaSoles);
            Assert.Equal(0m, resultado.TotalPremiosSoles);
            Assert.Equal(600m, resultado.TotalDevolucionesSoles);
            Assert.Equal(300m, MotorCalculoApuestas.CalcularPendienteEntrega(rojo));
            Assert.Equal(300m, MotorCalculoApuestas.CalcularPendienteEntrega(azul));
            Assert.Equal(EstadoAporteApuesta.Reembolsado, rojo.Estado);
            Assert.Equal(EstadoAporteApuesta.Reembolsado, azul.Estado);
        }

        [Fact]
        public void ExtraerNombresCompradoresTaquilla_SeparaMultiplesYDescartaGenericos()
        {
            var nombres = MotorCalculoApuestas.ExtraerNombresCompradoresTaquilla(
                "Carlos Mendoza, Público general; Rosa Quispe / carlos mendoza \n - Miguel Torres - , N/A");

            Assert.Equal(3, nombres.Count);
            Assert.Equal("Carlos Mendoza", nombres[0]);
            Assert.Equal("Rosa Quispe", nombres[1]);
            Assert.Equal("Miguel Torres", nombres[2]);
        }

        [Fact]
        public void ConsolidarPadronApostadores_CombinaDueniosTaquillaYApostadoresSinDuplicar()
        {
            var ahora = DateTimeOffset.UtcNow;

            // Apostador previo que además es dueño de galpón y compró en taquilla
            var aportePrevio = CrearAporte(10, LadoApuesta.Rojo, 200m);
            aportePrevio.NombreApostador = "CARLOS MENDOZA";
            aportePrevio.DocumentoIdentidad = null;
            aportePrevio.Telefono = null;
            aportePrevio.FechaRegistro = ahora.AddMinutes(-5);

            var galponesEvento = new[]
            {
                new Galpon
                {
                    Id = 1,
                    EventoId = 1,
                    NombreGalpon = "El Gavilán de Oro",
                    NombreDuenio = "Carlos Mendoza",
                    DocumentoIdentidad = "45678912",
                    Telefono = "+51 987-654-321",
                    FechaRegistro = ahora.AddHours(-2)
                },
                new Galpon
                {
                    Id = 2,
                    EventoId = 1,
                    NombreGalpon = "Galpón Los Laureles",
                    NombreDuenio = "Avelardo Gimenes",
                    DocumentoIdentidad = "20512345678", // RUC de 11 dígitos: no debe inyectarse como DNI de 8
                    Telefono = "999888777",
                    FechaRegistro = ahora.AddHours(-1)
                }
            };

            var ventasTaquilla = new[]
            {
                new VentaTaquilla
                {
                    Id = 1,
                    EventoId = 1,
                    TipoEntrada = "Balcon",
                    NombreComprador = "Carlos Mendoza, Sofía Paredes",
                    FechaVenta = ahora.AddMinutes(-30).UtcDateTime
                },
                new VentaTaquilla
                {
                    Id = 2,
                    EventoId = 1,
                    TipoEntrada = "General",
                    NombreComprador = "Público general",
                    FechaVenta = ahora.AddMinutes(-20).UtcDateTime
                }
            };

            var galponesHistoricas = new[]
            {
                new Galpon
                {
                    Id = 50,
                    EventoId = 99,
                    NombreGalpon = "San Martín",
                    NombreDuenio = "Jorge Quispe",
                    DocumentoIdentidad = "12345678",
                    Telefono = "912345678",
                    FechaRegistro = ahora.AddDays(-10)
                }
            };

            var padron = MotorCalculoApuestas.ConsolidarPadronApostadores(
                new[] { aportePrevio },
                galponesEvento,
                ventasTaquilla,
                galponesHistoricas);

            // 4 personas únicas: Carlos (fusionado de las 3 fuentes), Avelardo, Sofía y Jorge (histórico)
            Assert.Equal(4, padron.Count);

            var carlos = padron.Single(p => p.NombreApostador.Equals("CARLOS MENDOZA", StringComparison.OrdinalIgnoreCase));
            Assert.Equal("45678912", carlos.DocumentoIdentidad);
            Assert.Equal("987654321", carlos.Telefono);
            Assert.Equal("Dueño de galpón", carlos.Origen);
            Assert.Equal("El Gavilán de Oro", carlos.DetalleOrigen);
            Assert.Equal(1, carlos.CantidadAportes);
            Assert.Contains("Dueño de galpón", carlos.Origenes);
            Assert.Contains("Taquilla", carlos.Origenes);
            Assert.Contains("Apostador", carlos.Origenes);

            var avelardo = padron.Single(p => p.NombreApostador == "Avelardo Gimenes");
            Assert.Null(avelardo.DocumentoIdentidad);
            Assert.Equal("999888777", avelardo.Telefono);
            Assert.Equal("Dueño de galpón", avelardo.Origen);
            Assert.Equal("Galpón Los Laureles", avelardo.DetalleOrigen);

            var sofia = padron.Single(p => p.NombreApostador == "Sofía Paredes");
            Assert.Equal("Taquilla", sofia.Origen);
            Assert.Equal("Entrada Balcón", sofia.DetalleOrigen);
            Assert.Equal(0, sofia.CantidadAportes);

            var jorge = padron.Single(p => p.NombreApostador == "Jorge Quispe");
            Assert.Equal("Dueño de galpón", jorge.Origen);
            Assert.Equal("San Martín", jorge.DetalleOrigen);
            // El dueño histórico debe ordenarse después de los asistentes del evento actual
            Assert.Equal("Jorge Quispe", padron.Last().NombreApostador);
        }

        [Fact]
        public void ConsolidarPadronApostadores_MantieneHomonimosConDniDistintoSeparados()
        {
            var ahora = DateTimeOffset.UtcNow;
            var galpones = new[]
            {
                new Galpon
                {
                    Id = 1,
                    EventoId = 1,
                    NombreGalpon = "Galpón Norte",
                    NombreDuenio = "Juan Pérez",
                    DocumentoIdentidad = "11111111",
                    FechaRegistro = ahora
                },
                new Galpon
                {
                    Id = 2,
                    EventoId = 1,
                    NombreGalpon = "Galpón Sur",
                    NombreDuenio = "Juan Perez",
                    DocumentoIdentidad = "22222222",
                    FechaRegistro = ahora
                }
            };

            var padron = MotorCalculoApuestas.ConsolidarPadronApostadores(
                Array.Empty<AporteApuesta>(),
                galpones,
                Array.Empty<VentaTaquilla>());

            Assert.Equal(2, padron.Count);
            Assert.Contains(padron, p => p.DocumentoIdentidad == "11111111" && p.DetalleOrigen == "Galpón Norte");
            Assert.Contains(padron, p => p.DocumentoIdentidad == "22222222" && p.DetalleOrigen == "Galpón Sur");
        }
    }
}
