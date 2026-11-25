namespace SilogisApi.Models
{
    public static class CatalogosTesoreria
    {
        public const string CategoriaComisionApuestas = "Comision Apuestas";
        public const string CategoriaPremio = "Premio";
        public const string CategoriaDevolucionReembolso = "Devolucion o reembolso";
        public const string CategoriaRecepcionTaquilla = "Recepcion de taquilla";
        public const string CategoriaRecepcionInscripciones = "Recepcion de inscripciones";
        public const string CategoriaVentaBoletos = "Venta de boletos";
        public const string MetodoEfectivo = "Efectivo";

        public static readonly IReadOnlyList<string> CategoriasIngreso = new[]
        {
            "Entrega de fondos",
            "Aporte de organizacion",
            "Recepcion de taquilla",
            "Recepcion de inscripciones",
            "Venta de boletos",
            "Otro ingreso"
        };

        public static readonly IReadOnlyList<string> CategoriasEgreso = new[]
        {
            "Pago a proveedor",
            "Pago de servicio",
            "Premio",
            "Pago de personal",
            "Devolucion o reembolso",
            "Otro egreso"
        };

        public static readonly IReadOnlyList<string> MetodosPago = new[]
        {
            "Efectivo",
            "Transferencia",
            "Yape o Plin",
            "Tarjeta",
            "Otro"
        };

        public static bool EsCategoriaValida(TipoMovimientoTesoreria tipo, string? categoria)
        {
            if (string.IsNullOrWhiteSpace(categoria))
            {
                return false;
            }

            var catalogo = tipo == TipoMovimientoTesoreria.Ingreso
                ? CategoriasIngreso
                : CategoriasEgreso;

            return catalogo.Any(item =>
                string.Equals(item, categoria.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        public static string? NormalizarCategoria(TipoMovimientoTesoreria tipo, string? categoria)
        {
            if (string.IsNullOrWhiteSpace(categoria))
            {
                return null;
            }

            var catalogo = tipo == TipoMovimientoTesoreria.Ingreso
                ? CategoriasIngreso
                : CategoriasEgreso;

            return catalogo.FirstOrDefault(item =>
                string.Equals(item, categoria.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        public static bool EsMetodoPagoValido(string? metodoPago)
        {
            if (string.IsNullOrWhiteSpace(metodoPago))
            {
                return false;
            }

            return MetodosPago.Any(item =>
                string.Equals(item, metodoPago.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        public static string? NormalizarMetodoPago(string? metodoPago)
        {
            if (string.IsNullOrWhiteSpace(metodoPago))
            {
                return null;
            }

            return MetodosPago.FirstOrDefault(item =>
                string.Equals(item, metodoPago.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        public static bool EsMetodoEfectivo(string? metodoPago)
        {
            return !string.IsNullOrWhiteSpace(metodoPago)
                && string.Equals(metodoPago.Trim(), MetodoEfectivo, StringComparison.OrdinalIgnoreCase);
        }

        public static bool EsCategoriaComisionApuestas(string? categoria)
        {
            return !string.IsNullOrWhiteSpace(categoria)
                && string.Equals(categoria.Trim(), CategoriaComisionApuestas, StringComparison.OrdinalIgnoreCase);
        }

        public static bool EsCategoriaEgresoDeFondosRestringidos(string? categoria)
        {
            return !string.IsNullOrWhiteSpace(categoria)
                && (string.Equals(categoria.Trim(), CategoriaPremio, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(categoria.Trim(), CategoriaDevolucionReembolso, StringComparison.OrdinalIgnoreCase));
        }

        public static bool EsCategoriaIngresoGeneradaPorModulo(string? categoria)
        {
            return !string.IsNullOrWhiteSpace(categoria)
                && (string.Equals(categoria.Trim(), CategoriaRecepcionTaquilla, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(categoria.Trim(), CategoriaRecepcionInscripciones, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(categoria.Trim(), CategoriaVentaBoletos, StringComparison.OrdinalIgnoreCase));
        }
    }
}
