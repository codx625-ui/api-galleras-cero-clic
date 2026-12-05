using System.Collections.Generic;
using SilogisApi.Models;
using SilogisApi.Services;
using Xunit;

namespace PruebasGallera
{
    public class PruebasTvPublico
    {
        [Fact]
        public void CodigoPublicoEvento_Generacion_FormatoYEntropiaValidos()
        {
            var codigos = new HashSet<string>();
            for (var i = 0; i < 50; i++)
            {
                var codigo = CodigoPublicoEvento.Generar();
                Assert.True(CodigoPublicoEvento.EsValido(codigo), $"Código inválido: {codigo}");
                Assert.Equal(19, codigo.Length);
                Assert.StartsWith("ev_", codigo);
                Assert.True(codigos.Add(codigo), "Colisión detectada en generación de códigos públicos.");
            }
        }

        [Theory]
        [InlineData(null, false)]
        [InlineData("", false)]
        [InlineData("ev_", false)]
        [InlineData("ev_12345678", false)] // 8 chars (antiguo formato corto)
        [InlineData("ev_0123456789abcdef", true)] // 16 chars hex minúscula exactos
        [InlineData("ev_0123456789ABCDEF", false)] // mayúsculas no permitidas por consistencia URL
        [InlineData("ev_0123456789abcdefg", false)] // carácter no hex
        [InlineData("ev_0123456789abcdef\n", false)] // inyección de salto de línea
        [InlineData("ev_0123456789abcdef' OR '1'='1", false)] // intento SQLi
        [InlineData("<script>alert(1)</script>", false)] // intento XSS
        public void CodigoPublicoEvento_Validacion_ListaBlancaEstricta(string? candidato, bool esperado)
        {
            Assert.Equal(esperado, CodigoPublicoEvento.EsValido(candidato));
        }

        [Fact]
        public void MapeadorTvPublica_SinPeleaEnEjecucion_MarcaEsperaParaMostrarQr()
        {
            var interno = new DatosTvEnVivoDto
            {
                Evento = new EventoGallera
                {
                    Id = 1,
                    Nombre = "Gran Torneo Central",
                    CodigoPublico = "ev_0123456789abcdef",
                    Estado = EstadoEvento.EnProgreso,
                    TiempoLimiteSegundos = 600
                },
                // Pelea únicamente programada (aún no en ruedo ni pausada)
                PeleaActual = new PeleaCombate
                {
                    Id = 10,
                    NumeroPelea = 1,
                    Estado = EstadoPelea.Programada,
                    TipoPelea = TipoPelea.TorneoOficial,
                    GalloRojo = new GalloCombate
                    {
                        NumeroAnillo = "PE-001",
                        PesoGramos = 2100m,
                        Galpon = new Galpon { NombreGalpon = "Galpon Norte", DocumentoIdentidad = "12345678", Telefono = "987654321" }
                    },
                    GalloAzul = new GalloCombate
                    {
                        NumeroAnillo = "PE-002",
                        PesoGramos = 2110m,
                        Galpon = new Galpon { NombreGalpon = "Galpon Sur", DocumentoIdentidad = "87654321", Telefono = "912345678" }
                    }
                },
                PeleaSiguiente = new PeleaCombate
                {
                    Id = 11,
                    NumeroPelea = 2,
                    Estado = EstadoPelea.Programada
                }
            };

            var publico = MapeadorTvPublica.Convertir(interno);

            // Bucle: sin pelea en ejecución, la TV pública no muestra pelea central sino que activa el QR
            Assert.False(publico.HayPeleaEnEjecucion);
            Assert.Null(publico.PeleaActual);
            // La primera programada pasa a la lista de próximos a pelear
            Assert.NotNull(publico.PeleaSiguiente);
            Assert.Equal(1, publico.PeleaSiguiente.NumeroPelea);
            Assert.Equal(2, publico.PeleaEnPreparacion?.NumeroPelea);
        }

        [Fact]
        public void MapeadorTvPublica_ConPeleaEnRuedo_MuestraPeleaActual()
        {
            var interno = new DatosTvEnVivoDto
            {
                Evento = new EventoGallera
                {
                    Id = 1,
                    Nombre = "Gran Torneo Central",
                    CodigoPublico = "ev_0123456789abcdef",
                    Estado = EstadoEvento.EnProgreso,
                    TiempoLimiteSegundos = 600
                },
                PeleaActual = new PeleaCombate
                {
                    Id = 10,
                    NumeroPelea = 1,
                    Estado = EstadoPelea.EnRuedo,
                    DuracionSegundos = 45,
                    TipoPelea = TipoPelea.TorneoOficial
                },
                PeleaSiguiente = new PeleaCombate
                {
                    Id = 11,
                    NumeroPelea = 2,
                    Estado = EstadoPelea.Programada
                }
            };

            var publico = MapeadorTvPublica.Convertir(interno);

            Assert.True(publico.HayPeleaEnEjecucion);
            Assert.NotNull(publico.PeleaActual);
            Assert.Equal(1, publico.PeleaActual.NumeroPelea);
            Assert.Equal(EstadoPelea.EnRuedo, publico.PeleaActual.Estado);
            Assert.Equal(2, publico.PeleaSiguiente?.NumeroPelea);
        }

        [Fact]
        public void MapeadorTvPublica_ExclusionDeDatosSensiblesYSaneamiento()
        {
            var interno = new DatosTvEnVivoDto
            {
                Evento = new EventoGallera
                {
                    Id = 1,
                    Nombre = "Gran Torneo\0\u200B con caracteres ocultos",
                    CodigoPublico = "ev_0123456789abcdef",
                    Estado = EstadoEvento.EnProgreso,
                    TiempoLimiteSegundos = 600,
                    TarifaInscripcionSoles = 150m,
                    PrecioEntradaTaquillaSoles = 30m
                },
                PeleaActual = new PeleaCombate
                {
                    Id = 10,
                    NumeroPelea = 1,
                    Estado = EstadoPelea.EnRuedo,
                    GalloRojo = new GalloCombate
                    {
                        NumeroAnillo = "AN-100",
                        PesoGramos = 2150m,
                        Galpon = new Galpon
                        {
                            NombreGalpon = "Galpón El Triunfo",
                            NombreDuenio = "Roberto Gómez",
                            DocumentoIdentidad = "45892314",
                            Telefono = "998877665"
                        }
                    },
                    GalloAzul = new GalloCombate
                    {
                        NumeroAnillo = "AN-200",
                        PesoGramos = 2155m,
                        Galpon = new Galpon
                        {
                            NombreGalpon = "Galpón La Victoria",
                            NombreDuenio = "Mario Vargas",
                            DocumentoIdentidad = "78451296",
                            Telefono = "912345678"
                        }
                    }
                }
            };

            var publico = MapeadorTvPublica.Convertir(interno);

            // Caracteres nulos e invisibles eliminados
            var nombreSaneado = publico.Evento.Nombre;
            Assert.False(nombreSaneado.Contains('\0'), $"El nombre contiene null char: {nombreSaneado.Length}");
            Assert.False(nombreSaneado.Contains('\u200B'), "El nombre contiene zero-width space");

            // El DTO público ni siquiera tiene propiedades de DNI, teléfono o caja
            var galponRojo = publico.PeleaActual?.GalloRojo?.Galpon;
            Assert.NotNull(galponRojo);
            Assert.Equal("Galpón El Triunfo", galponRojo.NombreGalpon);
            Assert.Equal("Roberto Gómez", galponRojo.NombreDuenio);
        }

        [Fact]
        public void MapeadorTvPublica_DeteccionEventoFinalizadoORevocado()
        {
            var eventoFinalizadoNoRevocado = new DatosTvEnVivoDto
            {
                Evento = new EventoGallera
                {
                    Estado = EstadoEvento.Finalizado,
                    TvPublicaRevocada = false
                }
            };
            // Un evento finalizado sigue exhibiendo la Ceremonia del Campeón en la TV pública mientras no sea revocado
            Assert.False(MapeadorTvPublica.EstaFinalizadoORevocado(eventoFinalizadoNoRevocado));

            var eventoFinalizadoYRevocado = new DatosTvEnVivoDto
            {
                Evento = new EventoGallera
                {
                    Estado = EstadoEvento.Finalizado,
                    TvPublicaRevocada = true
                }
            };
            Assert.True(MapeadorTvPublica.EstaFinalizadoORevocado(eventoFinalizadoYRevocado));

            var eventoRevocado = new DatosTvEnVivoDto
            {
                Evento = new EventoGallera
                {
                    Estado = EstadoEvento.EnProgreso,
                    TvPublicaRevocada = true
                }
            };
            Assert.True(MapeadorTvPublica.EstaFinalizadoORevocado(eventoRevocado));

            var eventoActivo = new DatosTvEnVivoDto
            {
                Evento = new EventoGallera
                {
                    Estado = EstadoEvento.EnProgreso,
                    TvPublicaRevocada = false
                }
            };
            Assert.False(MapeadorTvPublica.EstaFinalizadoORevocado(eventoActivo));
        }
    }
}
