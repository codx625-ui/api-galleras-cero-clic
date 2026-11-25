namespace SilogisApi.Models
{
    public sealed class MovimientoAnalizadoTesoreria
    {
        public required MovimientoTesoreria Movimiento { get; init; }
        public required EstadoVigenciaMovimientoTesoreria EstadoVigencia { get; init; }
        public required OrigenMovimientoTesoreria Origen { get; init; }
        public required bool AnuladoEfectivo { get; init; }
        public required bool PuedeAnularOCorregir { get; init; }
        public required int RaizCadenaId { get; init; }
        public int? MovimientoReemplazoId { get; init; }
        public int? MovimientoAnulacionId { get; init; }
        public DateTimeOffset? FechaAnulacionEfectiva { get; init; }
        public string? UsuarioAnulacionEfectivo { get; init; }
        public string? MotivoAnulacionEfectivo { get; init; }
    }

    public sealed class DesgloseMetodoTesoreria
    {
        public required string MetodoPago { get; init; }
        public required bool EsEfectivo { get; init; }
        public decimal IngresosSoles { get; init; }
        public decimal EgresosSoles { get; init; }
        public decimal NetoSoles { get; init; }
        public int CantidadMovimientos { get; init; }
    }

    public sealed class DesgloseCategoriaTesoreria
    {
        public required TipoMovimientoTesoreria Tipo { get; init; }
        public required string Categoria { get; init; }
        public decimal TotalSoles { get; init; }
        public int CantidadMovimientos { get; init; }
    }

    public sealed class AnalisisMovimientosTesoreria
    {
        public required IReadOnlyList<MovimientoAnalizadoTesoreria> Movimientos { get; init; }
        public required IReadOnlyDictionary<int, MovimientoAnalizadoTesoreria> PorId { get; init; }
        public decimal TotalIngresosVigentesSoles { get; init; }
        public decimal TotalIngresosPropiosCajaSoles { get; init; }
        public decimal TotalComisionApuestasConciliadaSoles { get; init; }
        public decimal TotalEgresosVigentesSoles { get; init; }
        public decimal SaldoDisponibleSoles { get; init; }
        public decimal IngresosEfectivoVigentesSoles { get; init; }
        public decimal EgresosEfectivoVigentesSoles { get; init; }
        public decimal SaldoEfectivoMovimientosSoles { get; init; }
        public decimal IngresosDigitalVigentesSoles { get; init; }
        public decimal EgresosDigitalVigentesSoles { get; init; }
        public decimal SaldoDigitalSoles { get; init; }
        public decimal TotalAnuladoSoles { get; init; }
        public decimal TotalReemplazadoSoles { get; init; }
        public int CantidadVigentes { get; init; }
        public int CantidadAnulados { get; init; }
        public int CantidadCorregidos { get; init; }
        public required IReadOnlyList<DesgloseMetodoTesoreria> DesglosePorMetodo { get; init; }
        public required IReadOnlyList<DesgloseCategoriaTesoreria> DesglosePorCategoria { get; init; }
    }

    public sealed class EstadoCajaCalculado
    {
        public required EstadoCajaTesoreria Estado { get; init; }
        public AperturaCajaTesoreria? AperturaActiva { get; init; }
        public AperturaCajaTesoreria? UltimaApertura { get; init; }
        public CorteCajaTesoreria? UltimoCorteArqueo { get; init; }
        public CorteCajaTesoreria? UltimoCorteCierre { get; init; }
        public decimal FondoInicialEfectivoSoles { get; init; }
    }

    public sealed class PreviaCorteCajaCalculada
    {
        public required EstadoCajaTesoreria EstadoCaja { get; init; }
        public int? AperturaCajaId { get; init; }
        public DateTimeOffset? FechaInicioPeriodo { get; init; }
        public decimal SaldoInicialEfectivoSoles { get; init; }
        public decimal IngresosEfectivoPeriodoSoles { get; init; }
        public decimal EgresosEfectivoPeriodoSoles { get; init; }
        public decimal EfectivoEsperadoSoles { get; init; }
        public decimal TotalDigitalPeriodoSoles { get; init; }
        public int CantidadMovimientosPeriodo { get; init; }
        public required IReadOnlyList<DesgloseMetodoTesoreria> DesglosePorMetodoPeriodo { get; init; }
    }

    /// <summary>
    /// Motor puro de cálculo contable inmutable (append-only) para el módulo independiente de Tesorería.
    /// </summary>
    public static class MotorCalculoTesoreria
    {
        public static bool EsOrigenSistemaApuestas(MovimientoTesoreria movimiento)
        {
            return CatalogosTesoreria.EsCategoriaComisionApuestas(movimiento.Categoria);
        }

        public static AnalisisMovimientosTesoreria AnalizarMovimientos(
            IReadOnlyList<MovimientoTesoreria> movimientos)
        {
            var porIdRaw = movimientos.ToDictionary(m => m.Id);

            var anulacionPorOrigen = new Dictionary<int, MovimientoTesoreria>();
            var correccionPorOrigen = new Dictionary<int, MovimientoTesoreria>();

            foreach (var mov in movimientos.OrderBy(m => m.FechaRegistro).ThenBy(m => m.Id))
            {
                if (!mov.MovimientoOrigenId.HasValue)
                {
                    continue;
                }

                var origenId = mov.MovimientoOrigenId.Value;
                if (mov.Naturaleza == NaturalezaMovimientoTesoreria.Anulacion
                    && !anulacionPorOrigen.ContainsKey(origenId))
                {
                    anulacionPorOrigen[origenId] = mov;
                }
                else if (mov.Naturaleza == NaturalezaMovimientoTesoreria.Correccion
                    && !correccionPorOrigen.ContainsKey(origenId))
                {
                    correccionPorOrigen[origenId] = mov;
                }
            }

            var analizados = new List<MovimientoAnalizadoTesoreria>(movimientos.Count);

            foreach (var mov in movimientos.OrderByDescending(m => m.FechaRegistro).ThenByDescending(m => m.Id))
            {
                var esSistema = EsOrigenSistemaApuestas(mov);
                var origen = esSistema
                    ? OrigenMovimientoTesoreria.SistemaApuestas
                    : OrigenMovimientoTesoreria.CajaPropia;

                var raizId = ResolverRaizCadena(mov, porIdRaw);

                EstadoVigenciaMovimientoTesoreria estado;
                bool anuladoEfectivo;
                int? reemplazoId = null;
                int? anulacionId = null;
                DateTimeOffset? fechaAnulacion = null;
                string? usuarioAnulacion = null;
                string? motivoAnulacion = null;

                if (mov.Naturaleza == NaturalezaMovimientoTesoreria.Anulacion)
                {
                    estado = EstadoVigenciaMovimientoTesoreria.RegistroAnulacion;
                    anuladoEfectivo = true;
                    fechaAnulacion = mov.FechaRegistro;
                    usuarioAnulacion = mov.NombreUsuarioResponsable;
                    motivoAnulacion = mov.MotivoAjuste ?? mov.MotivoAnulacion;
                }
                else if (anulacionPorOrigen.TryGetValue(mov.Id, out var hijoAnulacion))
                {
                    estado = EstadoVigenciaMovimientoTesoreria.Anulado;
                    anuladoEfectivo = true;
                    anulacionId = hijoAnulacion.Id;
                    fechaAnulacion = hijoAnulacion.FechaRegistro;
                    usuarioAnulacion = hijoAnulacion.NombreUsuarioResponsable;
                    motivoAnulacion = hijoAnulacion.MotivoAjuste ?? hijoAnulacion.MotivoAnulacion;
                }
                else if (mov.Anulado)
                {
                    // Compatibilidad con registros anulados con el modelo previo a la migración inmutable.
                    estado = EstadoVigenciaMovimientoTesoreria.Anulado;
                    anuladoEfectivo = true;
                    fechaAnulacion = mov.FechaAnulacion;
                    usuarioAnulacion = mov.UsuarioAnulacion;
                    motivoAnulacion = mov.MotivoAnulacion;
                }
                else if (correccionPorOrigen.TryGetValue(mov.Id, out var hijoCorreccion))
                {
                    estado = EstadoVigenciaMovimientoTesoreria.Reemplazado;
                    anuladoEfectivo = false;
                    reemplazoId = hijoCorreccion.Id;
                }
                else
                {
                    estado = EstadoVigenciaMovimientoTesoreria.Vigente;
                    anuladoEfectivo = false;
                }

                analizados.Add(new MovimientoAnalizadoTesoreria
                {
                    Movimiento = mov,
                    EstadoVigencia = estado,
                    Origen = origen,
                    AnuladoEfectivo = anuladoEfectivo,
                    PuedeAnularOCorregir = !esSistema && estado == EstadoVigenciaMovimientoTesoreria.Vigente,
                    RaizCadenaId = raizId,
                    MovimientoReemplazoId = reemplazoId,
                    MovimientoAnulacionId = anulacionId,
                    FechaAnulacionEfectiva = fechaAnulacion,
                    UsuarioAnulacionEfectivo = usuarioAnulacion,
                    MotivoAnulacionEfectivo = motivoAnulacion
                });
            }

            var vigentes = analizados
                .Where(item => item.EstadoVigencia == EstadoVigenciaMovimientoTesoreria.Vigente)
                .ToList();

            var totalIngresos = vigentes
                .Where(item => item.Movimiento.Tipo == TipoMovimientoTesoreria.Ingreso)
                .Sum(item => item.Movimiento.MontoSoles);

            var totalComisiones = vigentes
                .Where(item =>
                    item.Movimiento.Tipo == TipoMovimientoTesoreria.Ingreso
                    && item.Origen == OrigenMovimientoTesoreria.SistemaApuestas)
                .Sum(item => item.Movimiento.MontoSoles);

            var totalIngresosPropios = totalIngresos - totalComisiones;

            var totalEgresos = vigentes
                .Where(item => item.Movimiento.Tipo == TipoMovimientoTesoreria.Egreso)
                .Sum(item => item.Movimiento.MontoSoles);

            var ingresosEfectivo = vigentes
                .Where(item =>
                    item.Movimiento.Tipo == TipoMovimientoTesoreria.Ingreso
                    && CatalogosTesoreria.EsMetodoEfectivo(item.Movimiento.MetodoPago))
                .Sum(item => item.Movimiento.MontoSoles);

            var egresosEfectivo = vigentes
                .Where(item =>
                    item.Movimiento.Tipo == TipoMovimientoTesoreria.Egreso
                    && CatalogosTesoreria.EsMetodoEfectivo(item.Movimiento.MetodoPago))
                .Sum(item => item.Movimiento.MontoSoles);

            var ingresosDigital = totalIngresos - ingresosEfectivo;
            var egresosDigital = totalEgresos - egresosEfectivo;

            var totalAnulado = analizados
                .Where(item => item.EstadoVigencia == EstadoVigenciaMovimientoTesoreria.Anulado)
                .Sum(item => item.Movimiento.MontoSoles);

            var totalReemplazado = analizados
                .Where(item => item.EstadoVigencia == EstadoVigenciaMovimientoTesoreria.Reemplazado)
                .Sum(item => item.Movimiento.MontoSoles);

            var desgloseMetodo = vigentes
                .GroupBy(item => CatalogosTesoreria.NormalizarMetodoPago(item.Movimiento.MetodoPago) ?? item.Movimiento.MetodoPago)
                .Select(grupo =>
                {
                    var ing = grupo
                        .Where(x => x.Movimiento.Tipo == TipoMovimientoTesoreria.Ingreso)
                        .Sum(x => x.Movimiento.MontoSoles);
                    var egr = grupo
                        .Where(x => x.Movimiento.Tipo == TipoMovimientoTesoreria.Egreso)
                        .Sum(x => x.Movimiento.MontoSoles);
                    return new DesgloseMetodoTesoreria
                    {
                        MetodoPago = grupo.Key,
                        EsEfectivo = CatalogosTesoreria.EsMetodoEfectivo(grupo.Key),
                        IngresosSoles = decimal.Round(ing, 2),
                        EgresosSoles = decimal.Round(egr, 2),
                        NetoSoles = decimal.Round(ing - egr, 2),
                        CantidadMovimientos = grupo.Count()
                    };
                })
                .OrderByDescending(item => item.EsEfectivo)
                .ThenByDescending(item => Math.Abs(item.NetoSoles))
                .ThenBy(item => item.MetodoPago, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var desgloseCategoria = vigentes
                .GroupBy(item => new { item.Movimiento.Tipo, item.Movimiento.Categoria })
                .Select(grupo => new DesgloseCategoriaTesoreria
                {
                    Tipo = grupo.Key.Tipo,
                    Categoria = grupo.Key.Categoria,
                    TotalSoles = decimal.Round(grupo.Sum(x => x.Movimiento.MontoSoles), 2),
                    CantidadMovimientos = grupo.Count()
                })
                .OrderBy(item => item.Tipo)
                .ThenByDescending(item => item.TotalSoles)
                .ThenBy(item => item.Categoria, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return new AnalisisMovimientosTesoreria
            {
                Movimientos = analizados,
                PorId = analizados.ToDictionary(item => item.Movimiento.Id),
                TotalIngresosVigentesSoles = decimal.Round(totalIngresos, 2),
                TotalIngresosPropiosCajaSoles = decimal.Round(totalIngresosPropios, 2),
                TotalComisionApuestasConciliadaSoles = decimal.Round(totalComisiones, 2),
                TotalEgresosVigentesSoles = decimal.Round(totalEgresos, 2),
                SaldoDisponibleSoles = decimal.Round(totalIngresos - totalEgresos, 2),
                IngresosEfectivoVigentesSoles = decimal.Round(ingresosEfectivo, 2),
                EgresosEfectivoVigentesSoles = decimal.Round(egresosEfectivo, 2),
                SaldoEfectivoMovimientosSoles = decimal.Round(ingresosEfectivo - egresosEfectivo, 2),
                IngresosDigitalVigentesSoles = decimal.Round(ingresosDigital, 2),
                EgresosDigitalVigentesSoles = decimal.Round(egresosDigital, 2),
                SaldoDigitalSoles = decimal.Round(ingresosDigital - egresosDigital, 2),
                TotalAnuladoSoles = decimal.Round(totalAnulado, 2),
                TotalReemplazadoSoles = decimal.Round(totalReemplazado, 2),
                CantidadVigentes = vigentes.Count,
                CantidadAnulados = analizados.Count(item => item.EstadoVigencia == EstadoVigenciaMovimientoTesoreria.Anulado),
                CantidadCorregidos = analizados.Count(item => item.EstadoVigencia == EstadoVigenciaMovimientoTesoreria.Reemplazado),
                DesglosePorMetodo = desgloseMetodo,
                DesglosePorCategoria = desgloseCategoria
            };
        }

        public static decimal CalcularSaldoDisponibleParaEgresos(AnalisisMovimientosTesoreria analisis)
        {
            return decimal.Round(
                analisis.TotalIngresosPropiosCajaSoles - analisis.TotalEgresosVigentesSoles,
                2);
        }

        public static bool TieneSaldoSuficienteParaEgreso(
            decimal saldoDisponibleSoles,
            decimal montoSoles)
        {
            return montoSoles <= saldoDisponibleSoles;
        }

        public static string? ValidarPuedeAjustarMovimiento(
            MovimientoAnalizadoTesoreria objetivo)
        {
            if (objetivo.Origen == OrigenMovimientoTesoreria.SistemaApuestas)
            {
                return "Los ingresos por comisiones de Apuestas son de solo lectura en Tesorería y no pueden anularse ni corregirse desde caja.";
            }

            return objetivo.EstadoVigencia switch
            {
                EstadoVigenciaMovimientoTesoreria.Vigente => null,
                EstadoVigenciaMovimientoTesoreria.Anulado => "El movimiento ya se encuentra anulado en el historial.",
                EstadoVigenciaMovimientoTesoreria.Reemplazado => "El movimiento ya fue corregido por un asiento posterior. Realice el ajuste sobre el registro vigente más reciente.",
                EstadoVigenciaMovimientoTesoreria.RegistroAnulacion => "Un asiento de anulación forma parte del historial permanente y no puede anularse ni corregirse.",
                _ => "El movimiento no admite ajustes."
            };
        }

        public static EstadoCajaCalculado CalcularEstadoCaja(
            IReadOnlyList<AperturaCajaTesoreria> aperturas,
            IReadOnlyList<CorteCajaTesoreria> cortes)
        {
            var aperturasOrdenadas = aperturas
                .OrderBy(a => a.FechaApertura)
                .ThenBy(a => a.Id)
                .ToList();

            var cortesArqueo = cortes
                .Where(c => c.TipoCorte != TipoCorteCajaTesoreria.Aclaracion)
                .OrderBy(c => c.FechaCorte)
                .ThenBy(c => c.Id)
                .ToList();

            var ultimoArqueo = cortesArqueo.LastOrDefault();

            if (aperturasOrdenadas.Count == 0)
            {
                return new EstadoCajaCalculado
                {
                    Estado = EstadoCajaTesoreria.SinAbrir,
                    AperturaActiva = null,
                    UltimaApertura = null,
                    UltimoCorteArqueo = ultimoArqueo,
                    UltimoCorteCierre = cortesArqueo.LastOrDefault(c => c.TipoCorte == TipoCorteCajaTesoreria.Cierre),
                    FondoInicialEfectivoSoles = 0m
                };
            }

            var ultimaApertura = aperturasOrdenadas[^1];
            var corteCierreDeApertura = cortesArqueo.LastOrDefault(c =>
                c.TipoCorte == TipoCorteCajaTesoreria.Cierre
                && (c.AperturaCajaId == ultimaApertura.Id
                    || (!c.AperturaCajaId.HasValue && c.FechaCorte >= ultimaApertura.FechaApertura)));

            if (corteCierreDeApertura is not null)
            {
                return new EstadoCajaCalculado
                {
                    Estado = EstadoCajaTesoreria.Cerrada,
                    AperturaActiva = null,
                    UltimaApertura = ultimaApertura,
                    UltimoCorteArqueo = ultimoArqueo,
                    UltimoCorteCierre = corteCierreDeApertura,
                    FondoInicialEfectivoSoles = ultimaApertura.FondoInicialEfectivoSoles
                };
            }

            return new EstadoCajaCalculado
            {
                Estado = EstadoCajaTesoreria.Abierta,
                AperturaActiva = ultimaApertura,
                UltimaApertura = ultimaApertura,
                UltimoCorteArqueo = ultimoArqueo,
                UltimoCorteCierre = cortesArqueo.LastOrDefault(c => c.TipoCorte == TipoCorteCajaTesoreria.Cierre),
                FondoInicialEfectivoSoles = ultimaApertura.FondoInicialEfectivoSoles
            };
        }

        /// <summary>
        /// Calcula el arqueo esperado del periodo actual considerando únicamente efectivo físico para
        /// el conteo del cajón y separando los medios digitales en un desglose informativo.
        /// Incluye deltas exactos de anulaciones y correcciones ocurridas en el periodo.
        /// </summary>
        public static PreviaCorteCajaCalculada CalcularPreviaCorte(
            IReadOnlyList<AperturaCajaTesoreria> aperturas,
            IReadOnlyList<CorteCajaTesoreria> cortes,
            IReadOnlyList<MovimientoTesoreria> movimientos)
        {
            var estadoCaja = CalcularEstadoCaja(aperturas, cortes);
            var porId = movimientos.ToDictionary(m => m.Id);

            var cortesArqueo = cortes
                .Where(c => c.TipoCorte != TipoCorteCajaTesoreria.Aclaracion)
                .OrderBy(c => c.FechaCorte)
                .ThenBy(c => c.Id)
                .ToList();

            var ultimoArqueo = cortesArqueo.LastOrDefault();

            decimal saldoInicialEfectivo;
            DateTimeOffset? fechaInicioPeriodo;
            List<MovimientoTesoreria> movimientosPeriodo;

            if (estadoCaja.Estado == EstadoCajaTesoreria.Abierta && estadoCaja.AperturaActiva is not null)
            {
                var apertura = estadoCaja.AperturaActiva;
                var ultimoArqueoEnApertura = cortesArqueo.LastOrDefault(c =>
                    c.AperturaCajaId == apertura.Id
                    || (!c.AperturaCajaId.HasValue && c.FechaCorte >= apertura.FechaApertura));

                if (ultimoArqueoEnApertura is not null)
                {
                    saldoInicialEfectivo = ultimoArqueoEnApertura.EfectivoContadoSoles;
                    fechaInicioPeriodo = ultimoArqueoEnApertura.FechaCorte;
                    movimientosPeriodo = movimientos
                        .Where(m => m.FechaRegistro > ultimoArqueoEnApertura.FechaCorte)
                        .OrderBy(m => m.FechaRegistro)
                        .ThenBy(m => m.Id)
                        .ToList();
                }
                else
                {
                    saldoInicialEfectivo = apertura.FondoInicialEfectivoSoles;
                    fechaInicioPeriodo = apertura.FechaApertura;

                    if (ultimoArqueo is not null)
                    {
                        movimientosPeriodo = movimientos
                            .Where(m =>
                                m.FechaRegistro > ultimoArqueo.FechaCorte
                                && (m.AperturaCajaId == apertura.Id || m.FechaRegistro >= apertura.FechaApertura))
                            .OrderBy(m => m.FechaRegistro)
                            .ThenBy(m => m.Id)
                            .ToList();
                    }
                    else
                    {
                        // Si es la primera apertura de un evento que ya tenía movimientos previos sin corte,
                        // se incluyen todos los movimientos para no perder trazabilidad.
                        movimientosPeriodo = movimientos
                            .OrderBy(m => m.FechaRegistro)
                            .ThenBy(m => m.Id)
                            .ToList();
                    }
                }
            }
            else
            {
                saldoInicialEfectivo = ultimoArqueo?.EfectivoContadoSoles ?? 0m;
                fechaInicioPeriodo = ultimoArqueo?.FechaCorte;
                movimientosPeriodo = ultimoArqueo is null
                    ? movimientos.OrderBy(m => m.FechaRegistro).ThenBy(m => m.Id).ToList()
                    : movimientos
                        .Where(m => m.FechaRegistro > ultimoArqueo.FechaCorte)
                        .OrderBy(m => m.FechaRegistro)
                        .ThenBy(m => m.Id)
                        .ToList();
            }

            decimal ingresosEfectivo = 0m;
            decimal egresosEfectivo = 0m;
            decimal netoDigital = 0m;
            var mapaMetodos = new Dictionary<string, (decimal ingresos, decimal egresos, int cantidad)>(
                StringComparer.OrdinalIgnoreCase);

            foreach (var mov in movimientosPeriodo)
            {
                var deltas = CalcularDeltasPorMetodo(mov, porId);
                foreach (var (metodo, delta) in deltas)
                {
                    if (delta == 0m)
                    {
                        continue;
                    }

                    var metodoCanonico = CatalogosTesoreria.NormalizarMetodoPago(metodo) ?? metodo;
                    if (CatalogosTesoreria.EsMetodoEfectivo(metodoCanonico))
                    {
                        if (delta > 0m)
                        {
                            ingresosEfectivo += delta;
                        }
                        else
                        {
                            egresosEfectivo += Math.Abs(delta);
                        }
                    }
                    else
                    {
                        netoDigital += delta;
                    }

                    mapaMetodos.TryGetValue(metodoCanonico, out var acumulado);
                    if (delta > 0m)
                    {
                        acumulado.ingresos += delta;
                    }
                    else
                    {
                        acumulado.egresos += Math.Abs(delta);
                    }
                    acumulado.cantidad += 1;
                    mapaMetodos[metodoCanonico] = acumulado;
                }
            }

            var efectivoEsperado = decimal.Round(saldoInicialEfectivo + ingresosEfectivo - egresosEfectivo, 2);

            var desglosePeriodo = mapaMetodos
                .Select(par => new DesgloseMetodoTesoreria
                {
                    MetodoPago = par.Key,
                    EsEfectivo = CatalogosTesoreria.EsMetodoEfectivo(par.Key),
                    IngresosSoles = decimal.Round(par.Value.ingresos, 2),
                    EgresosSoles = decimal.Round(par.Value.egresos, 2),
                    NetoSoles = decimal.Round(par.Value.ingresos - par.Value.egresos, 2),
                    CantidadMovimientos = par.Value.cantidad
                })
                .OrderByDescending(item => item.EsEfectivo)
                .ThenByDescending(item => Math.Abs(item.NetoSoles))
                .ThenBy(item => item.MetodoPago, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return new PreviaCorteCajaCalculada
            {
                EstadoCaja = estadoCaja.Estado,
                AperturaCajaId = estadoCaja.AperturaActiva?.Id,
                FechaInicioPeriodo = fechaInicioPeriodo,
                SaldoInicialEfectivoSoles = decimal.Round(saldoInicialEfectivo, 2),
                IngresosEfectivoPeriodoSoles = decimal.Round(ingresosEfectivo, 2),
                EgresosEfectivoPeriodoSoles = decimal.Round(egresosEfectivo, 2),
                EfectivoEsperadoSoles = efectivoEsperado,
                TotalDigitalPeriodoSoles = decimal.Round(netoDigital, 2),
                CantidadMovimientosPeriodo = movimientosPeriodo.Count,
                DesglosePorMetodoPeriodo = desglosePeriodo
            };
        }

        private static IEnumerable<(string MetodoPago, decimal Delta)> CalcularDeltasPorMetodo(
            MovimientoTesoreria mov,
            IReadOnlyDictionary<int, MovimientoTesoreria> porId)
        {
            if (mov.Naturaleza == NaturalezaMovimientoTesoreria.RegistroOriginal)
            {
                // Registros históricos anulados con el flag anterior antes del modelo append-only.
                if (mov.Anulado)
                {
                    yield break;
                }

                yield return (mov.MetodoPago, ObtenerEfectoConSigno(mov));
                yield break;
            }

            if (mov.Naturaleza == NaturalezaMovimientoTesoreria.Anulacion)
            {
                if (mov.MovimientoOrigenId.HasValue && porId.TryGetValue(mov.MovimientoOrigenId.Value, out var origen))
                {
                    yield return (origen.MetodoPago, -ObtenerEfectoConSigno(origen));
                }
                else
                {
                    yield return (mov.MetodoPago, -ObtenerEfectoConSigno(mov));
                }
                yield break;
            }

            if (mov.Naturaleza == NaturalezaMovimientoTesoreria.Correccion)
            {
                var efectoNuevo = ObtenerEfectoConSigno(mov);
                if (mov.MovimientoOrigenId.HasValue && porId.TryGetValue(mov.MovimientoOrigenId.Value, out var origen))
                {
                    var efectoAnterior = ObtenerEfectoConSigno(origen);
                    if (string.Equals(mov.MetodoPago.Trim(), origen.MetodoPago.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        var deltaMismoMetodo = efectoNuevo - efectoAnterior;
                        if (deltaMismoMetodo != 0m)
                        {
                            yield return (mov.MetodoPago, deltaMismoMetodo);
                        }
                    }
                    else
                    {
                        yield return (origen.MetodoPago, -efectoAnterior);
                        yield return (mov.MetodoPago, efectoNuevo);
                    }
                }
                else
                {
                    yield return (mov.MetodoPago, efectoNuevo);
                }
            }
        }

        private static decimal ObtenerEfectoConSigno(MovimientoTesoreria movimiento)
        {
            return movimiento.Tipo == TipoMovimientoTesoreria.Ingreso
                ? movimiento.MontoSoles
                : -movimiento.MontoSoles;
        }

        private static int ResolverRaizCadena(
            MovimientoTesoreria movimiento,
            IReadOnlyDictionary<int, MovimientoTesoreria> porId)
        {
            var actual = movimiento;
            var visitados = new HashSet<int> { actual.Id };

            while (actual.MovimientoOrigenId.HasValue
                && porId.TryGetValue(actual.MovimientoOrigenId.Value, out var padre)
                && visitados.Add(padre.Id))
            {
                actual = padre;
            }

            return actual.Id;
        }
    }
}
