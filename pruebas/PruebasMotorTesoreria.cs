using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using SilogisApi.Atributos;
using SilogisApi.Controllers;
using SilogisApi.Models;
using Xunit;

namespace SilogisApi.Pruebas
{
    public class PruebasMotorTesoreria
    {
        private static readonly DateTimeOffset BaseTiempo = new(2026, 11, 21, 15, 0, 0, TimeSpan.Zero);

        [Fact]
        public void SeparaSaldosDeEfectivoYMediosDigitalesCorrectamente()
        {
            var movimientos = new List<MovimientoTesoreria>
            {
                CrearMovimiento(1, TipoMovimientoTesoreria.Ingreso, "Entrega de fondos", 500m, "Efectivo", BaseTiempo),
                CrearMovimiento(2, TipoMovimientoTesoreria.Ingreso, "Recepcion de taquilla", 350m, "Yape o Plin", BaseTiempo.AddMinutes(5)),
                CrearMovimiento(3, TipoMovimientoTesoreria.Egreso, "Pago a proveedor", 120m, "Efectivo", BaseTiempo.AddMinutes(10)),
                CrearMovimiento(4, TipoMovimientoTesoreria.Egreso, "Pago de servicio", 80m, "Transferencia", BaseTiempo.AddMinutes(15))
            };

            var analisis = MotorCalculoTesoreria.AnalizarMovimientos(movimientos);

            Assert.Equal(850m, analisis.TotalIngresosVigentesSoles);
            Assert.Equal(200m, analisis.TotalEgresosVigentesSoles);
            Assert.Equal(650m, analisis.SaldoDisponibleSoles);
            Assert.Equal(500m, analisis.IngresosEfectivoVigentesSoles);
            Assert.Equal(120m, analisis.EgresosEfectivoVigentesSoles);
            Assert.Equal(380m, analisis.SaldoEfectivoMovimientosSoles);
            Assert.Equal(350m, analisis.IngresosDigitalVigentesSoles);
            Assert.Equal(80m, analisis.EgresosDigitalVigentesSoles);
            Assert.Equal(270m, analisis.SaldoDigitalSoles);
            Assert.Equal(4, analisis.CantidadVigentes);
        }

        [Fact]
        public void CalculaEgresosDisponiblesSinContarComisionesDeApuestas()
        {
            var movimientos = new List<MovimientoTesoreria>
            {
                CrearMovimiento(1, TipoMovimientoTesoreria.Ingreso, "Entrega de fondos", 500m, "Efectivo", BaseTiempo),
                CrearMovimiento(2, TipoMovimientoTesoreria.Ingreso, CatalogosTesoreria.CategoriaComisionApuestas, 300m, "Efectivo", BaseTiempo.AddMinutes(1)),
                CrearMovimiento(3, TipoMovimientoTesoreria.Egreso, "Pago a proveedor", 120m, "Efectivo", BaseTiempo.AddMinutes(2))
            };

            var analisis = MotorCalculoTesoreria.AnalizarMovimientos(movimientos);

            Assert.Equal(380m, MotorCalculoTesoreria.CalcularSaldoDisponibleParaEgresos(analisis));
            Assert.True(MotorCalculoTesoreria.TieneSaldoSuficienteParaEgreso(380m, 380m));
            Assert.False(MotorCalculoTesoreria.TieneSaldoSuficienteParaEgreso(380m, 380.01m));
        }

        [Fact]
        public void AnulacionAppendOnlyConservaOriginalYReversaSaldo()
        {
            var original = CrearMovimiento(10, TipoMovimientoTesoreria.Ingreso, "Entrega de fondos", 400m, "Efectivo", BaseTiempo);
            var anulacion = new MovimientoTesoreria
            {
                Id = 11,
                EventoId = 1,
                Tipo = TipoMovimientoTesoreria.Ingreso,
                Naturaleza = NaturalezaMovimientoTesoreria.Anulacion,
                MovimientoOrigenId = 10,
                Categoria = original.Categoria,
                Concepto = "Anulación de movimiento #10",
                MontoSoles = 400m,
                MetodoPago = "Efectivo",
                NombreUsuarioResponsable = "Tesorero Turno",
                FechaRegistro = BaseTiempo.AddMinutes(5),
                MotivoAjuste = "Registro duplicado por error de digitación."
            };

            var analisis = MotorCalculoTesoreria.AnalizarMovimientos(new[] { original, anulacion });

            Assert.Equal(0m, analisis.TotalIngresosVigentesSoles);
            Assert.Equal(0m, analisis.SaldoDisponibleSoles);
            Assert.Equal(400m, analisis.TotalAnuladoSoles);
            Assert.Equal(1, analisis.CantidadAnulados);
            Assert.Equal(0, analisis.CantidadVigentes);

            var origAnalizado = analisis.PorId[10];
            var anulAnalizado = analisis.PorId[11];

            Assert.Equal(EstadoVigenciaMovimientoTesoreria.Anulado, origAnalizado.EstadoVigencia);
            Assert.True(origAnalizado.AnuladoEfectivo);
            Assert.False(origAnalizado.PuedeAnularOCorregir);
            Assert.Equal(11, origAnalizado.MovimientoAnulacionId);
            Assert.Equal("Registro duplicado por error de digitación.", origAnalizado.MotivoAnulacionEfectivo);
            Assert.NotNull(MotorCalculoTesoreria.ValidarPuedeAjustarMovimiento(origAnalizado));

            Assert.Equal(EstadoVigenciaMovimientoTesoreria.RegistroAnulacion, anulAnalizado.EstadoVigencia);
            Assert.False(anulAnalizado.PuedeAnularOCorregir);
            Assert.Equal(10, anulAnalizado.RaizCadenaId);
            Assert.NotNull(MotorCalculoTesoreria.ValidarPuedeAjustarMovimiento(anulAnalizado));
        }

        [Fact]
        public void CadenaDeCorreccionesConservaOriginalesYCalculaSoloUltimoVigente()
        {
            var m1 = CrearMovimiento(1, TipoMovimientoTesoreria.Egreso, "Pago a proveedor", 200m, "Efectivo", BaseTiempo);
            var m2 = new MovimientoTesoreria
            {
                Id = 2,
                EventoId = 1,
                Tipo = TipoMovimientoTesoreria.Egreso,
                Naturaleza = NaturalezaMovimientoTesoreria.Correccion,
                MovimientoOrigenId = 1,
                Categoria = "Pago a proveedor",
                Concepto = "Pago hielo corregido",
                MontoSoles = 250m,
                MetodoPago = "Efectivo",
                NombreUsuarioResponsable = "Tesorero",
                FechaRegistro = BaseTiempo.AddMinutes(5),
                MotivoAjuste = "El comprobante real indicaba S/ 250.00."
            };
            var m3 = new MovimientoTesoreria
            {
                Id = 3,
                EventoId = 1,
                Tipo = TipoMovimientoTesoreria.Egreso,
                Naturaleza = NaturalezaMovimientoTesoreria.Correccion,
                MovimientoOrigenId = 2,
                Categoria = "Pago a proveedor",
                Concepto = "Pago hielo corregido vía Yape",
                MontoSoles = 250m,
                MetodoPago = "Yape o Plin",
                NombreUsuarioResponsable = "Tesorero",
                FechaRegistro = BaseTiempo.AddMinutes(10),
                MotivoAjuste = "Se pagó finalmente por Yape y no en efectivo."
            };

            var analisis = MotorCalculoTesoreria.AnalizarMovimientos(new[] { m1, m2, m3 });

            Assert.Equal(250m, analisis.TotalEgresosVigentesSoles);
            Assert.Equal(0m, analisis.EgresosEfectivoVigentesSoles);
            Assert.Equal(250m, analisis.EgresosDigitalVigentesSoles);
            Assert.Equal(1, analisis.CantidadVigentes);
            Assert.Equal(2, analisis.CantidadCorregidos);

            Assert.Equal(EstadoVigenciaMovimientoTesoreria.Reemplazado, analisis.PorId[1].EstadoVigencia);
            Assert.Equal(2, analisis.PorId[1].MovimientoReemplazoId);
            Assert.False(analisis.PorId[1].PuedeAnularOCorregir);

            Assert.Equal(EstadoVigenciaMovimientoTesoreria.Reemplazado, analisis.PorId[2].EstadoVigencia);
            Assert.Equal(3, analisis.PorId[2].MovimientoReemplazoId);
            Assert.Equal(1, analisis.PorId[2].RaizCadenaId);

            Assert.Equal(EstadoVigenciaMovimientoTesoreria.Vigente, analisis.PorId[3].EstadoVigencia);
            Assert.True(analisis.PorId[3].PuedeAnularOCorregir);
            Assert.Equal(1, analisis.PorId[3].RaizCadenaId);
        }

        [Fact]
        public void MantieneCompatibilidadConRegistrosAnuladosHeredados()
        {
            var heredado = CrearMovimiento(5, TipoMovimientoTesoreria.Egreso, "Otro egreso", 90m, "Efectivo", BaseTiempo);
            heredado.Anulado = true;
            heredado.UsuarioAnulacion = "Tesorero Anterior";
            heredado.MotivoAnulacion = "Anulado antes de migración inmutable.";
            heredado.FechaAnulacion = BaseTiempo.AddMinutes(2);

            var analisis = MotorCalculoTesoreria.AnalizarMovimientos(new[] { heredado });

            Assert.Equal(0m, analisis.TotalEgresosVigentesSoles);
            Assert.Equal(90m, analisis.TotalAnuladoSoles);
            Assert.Equal(EstadoVigenciaMovimientoTesoreria.Anulado, analisis.PorId[5].EstadoVigencia);
            Assert.False(analisis.PorId[5].PuedeAnularOCorregir);
        }

        [Fact]
        public void BloqueaAjusteSobreComisionesOriginadasEnApuestas()
        {
            var comision = CrearMovimiento(
                20,
                TipoMovimientoTesoreria.Ingreso,
                CatalogosTesoreria.CategoriaComisionApuestas,
                180m,
                "Efectivo",
                BaseTiempo);

            var analisis = MotorCalculoTesoreria.AnalizarMovimientos(new[] { comision });
            var analizado = analisis.PorId[20];

            Assert.Equal(OrigenMovimientoTesoreria.SistemaApuestas, analizado.Origen);
            Assert.False(analizado.PuedeAnularOCorregir);
            Assert.Equal(180m, analisis.TotalComisionApuestasConciliadaSoles);
            Assert.Equal(0m, analisis.TotalIngresosPropiosCajaSoles);
            Assert.NotNull(MotorCalculoTesoreria.ValidarPuedeAjustarMovimiento(analizado));
        }

        [Fact]
        public void DerivaEstadoCajaDesdeEventosAppendOnlySinSobrescritura()
        {
            var sinAbrir = MotorCalculoTesoreria.CalcularEstadoCaja(
                Array.Empty<AperturaCajaTesoreria>(),
                Array.Empty<CorteCajaTesoreria>());
            Assert.Equal(EstadoCajaTesoreria.SinAbrir, sinAbrir.Estado);

            var apertura1 = new AperturaCajaTesoreria
            {
                Id = 1,
                EventoId = 1,
                FondoInicialEfectivoSoles = 500m,
                FechaApertura = BaseTiempo
            };

            var corteParcial = new CorteCajaTesoreria
            {
                Id = 1,
                EventoId = 1,
                AperturaCajaId = 1,
                TipoCorte = TipoCorteCajaTesoreria.Parcial,
                EfectivoContadoSoles = 700m,
                FechaCorte = BaseTiempo.AddHours(1)
            };

            var abiertaTrasParcial = MotorCalculoTesoreria.CalcularEstadoCaja(
                new[] { apertura1 },
                new[] { corteParcial });
            Assert.Equal(EstadoCajaTesoreria.Abierta, abiertaTrasParcial.Estado);
            Assert.Equal(1, abiertaTrasParcial.AperturaActiva?.Id);

            var corteCierre = new CorteCajaTesoreria
            {
                Id = 2,
                EventoId = 1,
                AperturaCajaId = 1,
                TipoCorte = TipoCorteCajaTesoreria.Cierre,
                EfectivoContadoSoles = 650m,
                FechaCorte = BaseTiempo.AddHours(2)
            };

            var aclaracion = new CorteCajaTesoreria
            {
                Id = 3,
                EventoId = 1,
                AperturaCajaId = 1,
                CorteOrigenId = 2,
                TipoCorte = TipoCorteCajaTesoreria.Aclaracion,
                EfectivoContadoSoles = 650m,
                FechaCorte = BaseTiempo.AddHours(2).AddMinutes(10)
            };

            var cerrada = MotorCalculoTesoreria.CalcularEstadoCaja(
                new[] { apertura1 },
                new[] { corteParcial, corteCierre, aclaracion });
            Assert.Equal(EstadoCajaTesoreria.Cerrada, cerrada.Estado);
            Assert.Null(cerrada.AperturaActiva);
            Assert.Equal(2, cerrada.UltimoCorteCierre?.Id);

            var apertura2 = new AperturaCajaTesoreria
            {
                Id = 2,
                EventoId = 1,
                FondoInicialEfectivoSoles = 300m,
                FechaApertura = BaseTiempo.AddHours(3)
            };

            var reabierta = MotorCalculoTesoreria.CalcularEstadoCaja(
                new[] { apertura1, apertura2 },
                new[] { corteParcial, corteCierre, aclaracion });
            Assert.Equal(EstadoCajaTesoreria.Abierta, reabierta.Estado);
            Assert.Equal(2, reabierta.AperturaActiva?.Id);
            Assert.Equal(300m, reabierta.FondoInicialEfectivoSoles);
        }

        [Fact]
        public void PreviaCorteSeparaEfectivoDeDigitalYAplicaDeltasDeAjustesPosteriores()
        {
            var apertura = new AperturaCajaTesoreria
            {
                Id = 1,
                EventoId = 1,
                FondoInicialEfectivoSoles = 500m,
                FechaApertura = BaseTiempo
            };

            var m1Efectivo = CrearMovimiento(1, TipoMovimientoTesoreria.Ingreso, "Entrega de fondos", 200m, "Efectivo", BaseTiempo.AddMinutes(10));
            m1Efectivo.AperturaCajaId = 1;

            var m2Yape = CrearMovimiento(2, TipoMovimientoTesoreria.Ingreso, "Recepcion de taquilla", 450m, "Yape o Plin", BaseTiempo.AddMinutes(20));
            m2Yape.AperturaCajaId = 1;

            var previa1 = MotorCalculoTesoreria.CalcularPreviaCorte(
                new[] { apertura },
                Array.Empty<CorteCajaTesoreria>(),
                new[] { m1Efectivo, m2Yape });

            // Los S/ 450 de Yape NO deben inflar el efectivo esperado del cajón.
            Assert.Equal(500m, previa1.SaldoInicialEfectivoSoles);
            Assert.Equal(200m, previa1.IngresosEfectivoPeriodoSoles);
            Assert.Equal(0m, previa1.EgresosEfectivoPeriodoSoles);
            Assert.Equal(700m, previa1.EfectivoEsperadoSoles);
            Assert.Equal(450m, previa1.TotalDigitalPeriodoSoles);

            var corte1 = new CorteCajaTesoreria
            {
                Id = 1,
                EventoId = 1,
                AperturaCajaId = 1,
                TipoCorte = TipoCorteCajaTesoreria.Parcial,
                SaldoInicialSoles = 500m,
                SaldoSistemaSoles = 700m,
                EfectivoContadoSoles = 700m,
                DiferenciaSoles = 0m,
                FechaCorte = BaseTiempo.AddMinutes(30)
            };

            // Luego del corte #1 se corrige m1: en realidad fueron S/ 150 por Yape y no S/ 200 en Efectivo.
            var correccionM1 = new MovimientoTesoreria
            {
                Id = 3,
                EventoId = 1,
                AperturaCajaId = 1,
                Tipo = TipoMovimientoTesoreria.Ingreso,
                Naturaleza = NaturalezaMovimientoTesoreria.Correccion,
                MovimientoOrigenId = 1,
                Categoria = "Entrega de fondos",
                Concepto = "Corrección de medio y monto",
                MontoSoles = 150m,
                MetodoPago = "Yape o Plin",
                NombreUsuarioResponsable = "Tesorero",
                FechaRegistro = BaseTiempo.AddMinutes(40),
                MotivoAjuste = "Se verificó voucher de Yape por S/ 150.00."
            };

            var previa2 = MotorCalculoTesoreria.CalcularPreviaCorte(
                new[] { apertura },
                new[] { corte1 },
                new[] { m1Efectivo, m2Yape, correccionM1 });

            Assert.Equal(700m, previa2.SaldoInicialEfectivoSoles);
            Assert.Equal(0m, previa2.IngresosEfectivoPeriodoSoles);
            Assert.Equal(200m, previa2.EgresosEfectivoPeriodoSoles);
            Assert.Equal(500m, previa2.EfectivoEsperadoSoles);
            Assert.Equal(150m, previa2.TotalDigitalPeriodoSoles);
        }

        [Fact]
        public void AislamientoPermisosTesoreroNoOperaApuestasYControladoresSonInmutables()
        {
            var conciliarUna = typeof(ApuestasController).GetMethod(nameof(ApuestasController.ConciliarConTesoreria));
            var conciliarLote = typeof(ApuestasController).GetMethod(nameof(ApuestasController.ConciliarPendientesTesoreria));

            Assert.NotNull(conciliarUna);
            Assert.NotNull(conciliarLote);

            var rolesUna = conciliarUna!.GetCustomAttribute<RolesPermitidos>();
            var rolesLote = conciliarLote!.GetCustomAttribute<RolesPermitidos>();

            Assert.NotNull(rolesUna);
            Assert.NotNull(rolesLote);
            Assert.DoesNotContain(RolUsuario.Tesorero, rolesUna!.Roles);
            Assert.DoesNotContain(RolUsuario.Tesorero, rolesLote!.Roles);
            Assert.Contains(RolUsuario.OperadorApuestas, rolesUna.Roles);
            Assert.Contains(RolUsuario.Administrador, rolesUna.Roles);
            Assert.Contains(RolUsuario.OperadorApuestas, rolesLote.Roles);
            Assert.Contains(RolUsuario.Administrador, rolesLote.Roles);

            // Ningún controlador de Tesorería debe exponer DELETE, PUT ni PATCH.
            var controladoresTesoreria = new[] { typeof(TesoreriaController), typeof(CortesCajaController) };
            foreach (var tipo in controladoresTesoreria)
            {
                var rolesClase = tipo.GetCustomAttribute<RolesPermitidos>();
                Assert.NotNull(rolesClase);
                Assert.Contains(RolUsuario.Tesorero, rolesClase!.Roles);
                Assert.Contains(RolUsuario.Administrador, rolesClase.Roles);

                var metodos = tipo.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                foreach (var metodo in metodos)
                {
                    Assert.Null(metodo.GetCustomAttribute<HttpDeleteAttribute>());
                    Assert.Null(metodo.GetCustomAttribute<HttpPutAttribute>());
                    Assert.Null(metodo.GetCustomAttribute<HttpPatchAttribute>());
                }
            }
        }

        private static MovimientoTesoreria CrearMovimiento(
            int id,
            TipoMovimientoTesoreria tipo,
            string categoria,
            decimal monto,
            string metodoPago,
            DateTimeOffset fecha)
        {
            return new MovimientoTesoreria
            {
                Id = id,
                EventoId = 1,
                Tipo = tipo,
                Naturaleza = NaturalezaMovimientoTesoreria.RegistroOriginal,
                Categoria = categoria,
                Concepto = $"Concepto #{id}",
                MontoSoles = monto,
                MetodoPago = metodoPago,
                NombreUsuarioResponsable = "Tesorero Prueba",
                FechaRegistro = fecha
            };
        }
    }
}
