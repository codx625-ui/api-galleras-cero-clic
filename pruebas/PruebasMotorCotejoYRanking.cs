using System.Collections.Generic;
using System.Linq;
using SilogisApi.Models;
using Xunit;

namespace SilogisApi.Pruebas
{
    public class PruebasMotorCotejoYRanking
    {
        private static Galpon CrearGalpon(int id, string nombre, string? dni = null) => new()
        {
            Id = id,
            EventoId = 1,
            NombreGalpon = nombre,
            NombreDuenio = $"Dueño {nombre}",
            DocumentoIdentidad = dni,
            Ciudad = "Lima",
            Pais = "Perú"
        };

        private static GalloCombate CrearGallo(int id, Galpon galpon, decimal peso, string? anillo = null) => new()
        {
            Id = id,
            EventoId = 1,
            GalponId = galpon.Id,
            Galpon = galpon,
            NumeroAnillo = anillo ?? $"PE-{id:D3}",
            PesoGramos = peso,
            EstadoSanitario = EstadoSanitarioGallo.Aprobado
        };

        [Fact]
        public void EmparejamientoOptimo_MaximizaPeleasFrenteAOrdenVoraz()
        {
            // Caso donde un algoritmo voraz toma 2000-2018 (dif 18) y deja 2019(T3) y 2035(T3) sin poder pelear,
            // mientras el emparejamiento óptimo logra 2 peleas: 2000(T1)-2019(T3) y 2018(T2)-2035(T3)? No, T3 con T3 no puede:
            // Con T1(2000), T2(2018), T3(2019), T2(2035):
            // Voraz: 2000(T1)-2018(T2) -> quedan 2019(T3) y 2035(T2) -> 2 peleas (ok).
            // Con T1(2000), T2(2018), T3(2019), T3(2035):
            // Voraz toma 2000(T1)-2018(T2) y deja 2019(T3) vs 2035(T3) (compadres! 1 pelea).
            // Óptimo: 2000(T1)-2019(T3)? No, 2018(T2)-2035(T3) y 2000(T1)-2019(T3)? No, T1 y T3 = 19g; T2 y T3 = 17g => 2 peleas!
            var galpon1 = CrearGalpon(1, "T1", "11111111");
            var galpon2 = CrearGalpon(2, "T2", "22222222");
            var galpon3 = CrearGalpon(3, "T3", "33333333");

            var candidatos = new List<GalloCombate>
            {
                CrearGallo(1, galpon1, 2000m),
                CrearGallo(2, galpon2, 2018m),
                CrearGallo(3, galpon3, 2019m),
                CrearGallo(4, galpon3, 2035m),
            };

            var resultado = MotorCotejoYRanking.CalcularEmparejamientoOptimo(candidatos, 20m);

            Assert.Equal(2, resultado.Cruces.Count);
            Assert.Empty(resultado.SinPareja);
            Assert.All(resultado.Cruces, c => Assert.NotEqual(c.GalloRojo.GalponId, c.GalloAzul.GalponId));
            Assert.All(resultado.Cruces, c => Assert.True(c.DiferenciaPesoGramos <= 20m));
        }

        [Fact]
        public void EmparejamientoOptimo_BloqueaMismoDniEntreGalponesDistintas()
        {
            var galponA = CrearGalpon(1, "Galpón A", "44556677");
            var galponB = CrearGalpon(2, "Galpón B", "44556677");

            var candidatos = new List<GalloCombate>
            {
                CrearGallo(1, galponA, 2100m),
                CrearGallo(2, galponB, 2102m),
            };

            var resultado = MotorCotejoYRanking.CalcularEmparejamientoOptimo(candidatos, 20m);

            Assert.Empty(resultado.Cruces);
            Assert.Equal(2, resultado.SinPareja.Count);

            var diagnostico = MotorCotejoYRanking.DiagnosticarMotivosSinPareja(
                candidatos,
                resultado.SinPareja,
                20m);
            Assert.Contains("compadres", diagnostico[1]);
        }

        [Fact]
        public void EmparejamientoOptimo_ComponenteGrandeUsaBlossomY2Opt()
        {
            var galpones = Enumerable.Range(1, 30)
                .Select(i => CrearGalpon(i, $"Galpon {i}", $"{10000000 + i}"))
                .ToList();

            var candidatos = Enumerable.Range(0, 30)
                .Select(i => CrearGallo(i + 1, galpones[i], 2000m + i * 2m))
                .ToList();

            var resultado = MotorCotejoYRanking.CalcularEmparejamientoOptimo(candidatos, 20m);

            Assert.Equal(15, resultado.Cruces.Count);
            Assert.Empty(resultado.SinPareja);
            // Cada par adyacente en 2000, 2002, 2004... debe tener diferencia mínima de 2g (suma total 30g)
            Assert.Equal(30m, resultado.Cruces.Sum(c => c.DiferenciaPesoGramos));
        }

        [Fact]
        public void CalcularLeaderboard_OtorgaVictoriaPorDescalificacionDelRival()
        {
            var galponRoja = CrearGalpon(1, "Roja");
            var galponAzul = CrearGalpon(2, "Azul");
            var galloRojo = CrearGallo(1, galponRoja, 2100m);
            var galloAzul = CrearGallo(2, galponAzul, 2105m);

            var evento = new EventoGallera
            {
                Id = 1,
                PuntosVictoria = 3,
                PuntosEmpate = 1,
                PuntosDerrota = 0
            };

            var pelea = new PeleaCombate
            {
                Id = 10,
                EventoId = 1,
                NumeroPelea = 1,
                GalloRojoId = galloRojo.Id,
                GalloRojo = galloRojo,
                GalloAzulId = galloAzul.Id,
                GalloAzul = galloAzul,
                TipoPelea = TipoPelea.TorneoOficial,
                Estado = EstadoPelea.Finalizada,
                Resultado = ResultadoPelea.DescalificacionAzul,
                MotivoFin = MotivoFinalizacionPelea.Descalificacion,
                DuracionSegundos = 95
            };

            var ranking = MotorCotejoYRanking.CalcularLeaderboard(
                evento,
                new[] { galponRoja, galponAzul },
                new[] { pelea });

            Assert.Equal(galponRoja.Id, ranking[0].GalponId);
            Assert.Equal(3, ranking[0].PuntosTotales);
            Assert.Equal(1, ranking[0].PeleasGanadas);
            Assert.Equal(95, ranking[0].TiempoTotalVictoriaSegundos);

            Assert.Equal(galponAzul.Id, ranking[1].GalponId);
            Assert.Equal(0, ranking[1].PuntosTotales);
            Assert.Equal(1, ranking[1].PeleasPerdidas);
        }

        [Fact]
        public void CalcularLeaderboard_NoPenalizaVictoriaEnCeroSegundosFrenteAVictoriaLenta()
        {
            var galponRapida = CrearGalpon(1, "Rápida");
            var galponLenta = CrearGalpon(2, "Lenta");
            var galponRival = CrearGalpon(3, "Rival");

            var evento = new EventoGallera
            {
                Id = 1,
                PuntosVictoria = 3,
                PuntosEmpate = 1,
                PuntosDerrota = 0
            };

            var peleas = new List<PeleaCombate>
            {
                new()
                {
                    Id = 1,
                    TipoPelea = TipoPelea.TorneoOficial,
                    Estado = EstadoPelea.Finalizada,
                    Resultado = ResultadoPelea.VictoriaRoja,
                    GalloRojo = CrearGallo(1, galponRapida, 2100m),
                    GalloAzul = CrearGallo(2, galponRival, 2100m),
                    DuracionSegundos = 0
                },
                new()
                {
                    Id = 2,
                    TipoPelea = TipoPelea.TorneoOficial,
                    Estado = EstadoPelea.Finalizada,
                    Resultado = ResultadoPelea.VictoriaRoja,
                    GalloRojo = CrearGallo(3, galponLenta, 2100m),
                    GalloAzul = CrearGallo(4, galponRival, 2100m),
                    DuracionSegundos = 240
                }
            };

            var ranking = MotorCotejoYRanking.CalcularLeaderboard(
                evento,
                new[] { galponRapida, galponLenta, galponRival },
                peleas);

            Assert.Equal(galponRapida.Id, ranking[0].GalponId);
            Assert.Equal(galponLenta.Id, ranking[1].GalponId);
            Assert.Equal(galponRival.Id, ranking[2].GalponId);
        }

        [Fact]
        public void SeleccionarPeleaMasRapida_ExcluyeDescalificacionesYLibres()
        {
            var galpon1 = CrearGalpon(1, "T1");
            var galpon2 = CrearGalpon(2, "T2");

            var peleas = new List<PeleaCombate>
            {
                new()
                {
                    Id = 1,
                    NumeroPelea = 1,
                    TipoPelea = TipoPelea.PactadaLibre,
                    Estado = EstadoPelea.Finalizada,
                    Resultado = ResultadoPelea.VictoriaRoja,
                    MotivoFin = MotivoFinalizacionPelea.Nocaut,
                    DuracionSegundos = 15,
                    GalloRojo = CrearGallo(1, galpon1, 2100m),
                    GalloAzul = CrearGallo(2, galpon2, 2100m)
                },
                new()
                {
                    Id = 2,
                    NumeroPelea = 2,
                    TipoPelea = TipoPelea.TorneoOficial,
                    Estado = EstadoPelea.Finalizada,
                    Resultado = ResultadoPelea.DescalificacionAzul,
                    MotivoFin = MotivoFinalizacionPelea.Descalificacion,
                    DuracionSegundos = 10,
                    GalloRojo = CrearGallo(3, galpon1, 2100m),
                    GalloAzul = CrearGallo(4, galpon2, 2100m)
                },
                new()
                {
                    Id = 3,
                    NumeroPelea = 3,
                    TipoPelea = TipoPelea.TorneoOficial,
                    Estado = EstadoPelea.Finalizada,
                    Resultado = ResultadoPelea.VictoriaAzul,
                    MotivoFin = MotivoFinalizacionPelea.Nocaut,
                    DuracionSegundos = 68,
                    GalloRojo = CrearGallo(5, galpon1, 2100m),
                    GalloAzul = CrearGallo(6, galpon2, 2100m)
                }
            };

            var rapida = MotorCotejoYRanking.SeleccionarPeleaMasRapida(peleas);
            Assert.NotNull(rapida);
            Assert.Equal(3, rapida!.Id);
            Assert.Equal(68, rapida.DuracionSegundos);
        }
    }
}
