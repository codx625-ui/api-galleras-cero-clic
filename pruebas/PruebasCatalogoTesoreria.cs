using SilogisApi.Models;
using Xunit;

namespace SilogisApi.Pruebas
{
    public class PruebasCatalogoTesoreria
    {
        [Theory]
        [InlineData("Entrega de fondos")]
        [InlineData("Aporte de organizacion")]
        [InlineData("Venta de boletos")]
        [InlineData("Otro ingreso")]
        [InlineData("  venta de boletos  ")]
        public void AceptaCategoriasDeIngresoDelCatalogo(string categoria)
        {
            Assert.True(CatalogosTesoreria.EsCategoriaValida(TipoMovimientoTesoreria.Ingreso, categoria));
        }

        [Theory]
        [InlineData("Pago a proveedor")]
        [InlineData("Pago de servicio")]
        [InlineData("Premio")]
        [InlineData("Pago de personal")]
        [InlineData("Otro egreso")]
        public void AceptaCategoriasDeEgresoDelCatalogo(string categoria)
        {
            Assert.True(CatalogosTesoreria.EsCategoriaValida(TipoMovimientoTesoreria.Egreso, categoria));
        }

        [Fact]
        public void RechazaCategoriaDeEgresoEnIngreso()
        {
            Assert.False(CatalogosTesoreria.EsCategoriaValida(TipoMovimientoTesoreria.Ingreso, "Premio"));
        }

        [Fact]
        public void RechazaCategoriaDeIngresoEnEgreso()
        {
            Assert.False(CatalogosTesoreria.EsCategoriaValida(TipoMovimientoTesoreria.Egreso, "Venta de boletos"));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("Categoria inventada")]
        public void RechazaCategoriasVaciasOFueraDelCatalogo(string? categoria)
        {
            Assert.False(CatalogosTesoreria.EsCategoriaValida(TipoMovimientoTesoreria.Ingreso, categoria));
        }

        [Theory]
        [InlineData("Efectivo")]
        [InlineData("Transferencia")]
        [InlineData("Yape o Plin")]
        [InlineData("Tarjeta")]
        [InlineData("Otro")]
        [InlineData("  efectivo  ")]
        public void AceptaMetodosDePagoDelCatalogo(string metodoPago)
        {
            Assert.True(CatalogosTesoreria.EsMetodoPagoValido(metodoPago));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("Cheque")]
        [InlineData("Bitcoin")]
        public void RechazaMetodosDePagoDesconocidos(string? metodoPago)
        {
            Assert.False(CatalogosTesoreria.EsMetodoPagoValido(metodoPago));
        }

        [Fact]
        public void LaCategoriaDeComisionCoincideConLaConstante()
        {
            Assert.Equal(CatalogosTesoreria.CategoriaComisionApuestas, "Comision Apuestas");
        }

        [Fact]
        public void LaComisionDeApuestasNoSeRegistraManualmente()
        {
            Assert.DoesNotContain(
                CatalogosTesoreria.CategoriaComisionApuestas,
                CatalogosTesoreria.CategoriasIngreso);
            Assert.False(
                CatalogosTesoreria.EsCategoriaValida(
                    TipoMovimientoTesoreria.Ingreso,
                    CatalogosTesoreria.CategoriaComisionApuestas));
        }

        [Theory]
        [InlineData("Premio")]
        [InlineData("Devolucion o reembolso")]
        [InlineData(" premio ")]
        public void IdentificaEgresosDeFondosRestringidos(string categoria)
        {
            Assert.True(CatalogosTesoreria.EsCategoriaEgresoDeFondosRestringidos(categoria));
        }

        [Fact]
        public void OtrasCategoriasDeEgresoNoSonFondosRestringidos()
        {
            Assert.False(CatalogosTesoreria.EsCategoriaEgresoDeFondosRestringidos("Pago a proveedor"));
        }

        [Theory]
        [InlineData("Recepcion de taquilla")]
        [InlineData("Recepcion de inscripciones")]
        [InlineData("Venta de boletos")]
        public void IdentificaIngresosGeneradosAutomaticamentePorOtrosModulos(string categoria)
        {
            Assert.True(CatalogosTesoreria.EsCategoriaIngresoGeneradaPorModulo(categoria));
        }

        [Fact]
        public void PermiteRegistrarEntregaDeFondosPropios()
        {
            Assert.False(
                CatalogosTesoreria.EsCategoriaIngresoGeneradaPorModulo("Entrega de fondos"));
        }
    }
}
