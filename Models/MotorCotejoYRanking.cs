using System;
using System.Collections.Generic;
using System.Linq;

namespace SilogisApi.Models
{
    public sealed class CrucePropuestoCotejo
    {
        public GalloCombate GalloRojo { get; init; } = null!;
        public GalloCombate GalloAzul { get; init; } = null!;
        public decimal DiferenciaPesoGramos { get; init; }
    }

    public sealed class ResultadoEmparejamientoOptimo
    {
        public List<CrucePropuestoCotejo> Cruces { get; init; } = new();
        public List<GalloCombate> SinPareja { get; init; } = new();
    }

    public sealed class ElementoClasificacionCalculada
    {
        public int Posicion { get; set; }
        public int GalponId { get; init; }
        public string NombreGalpon { get; init; } = string.Empty;
        public string NombreDuenio { get; init; } = string.Empty;
        public string Ciudad { get; init; } = string.Empty;
        public string Pais { get; init; } = string.Empty;
        public string? FotoUrl { get; init; }
        public int PeleasDisputadas { get; set; }
        public int PeleasGanadas { get; set; }
        public int PeleasEmpatadas { get; set; }
        public int PeleasPerdidas { get; set; }
        public int PuntosTotales { get; set; }
        public int TiempoTotalVictoriaSegundos { get; set; }
        public string TiempoTotalVictoriaFormateado { get; set; } = "00:00";
        public bool EmpateTecnico { get; set; }
    }

    public static class MotorCotejoYRanking
    {
        private const int LIMITE_NODOS_PROGRAMACION_DINAMICA = 18;

        /// <summary>
        /// Determina si dos ejemplares pertenecen a la misma galpon o al mismo propietario (por DNI).
        /// </summary>
        public static bool EsMismoDuenioOGalpon(GalloCombate primero, GalloCombate segundo)
        {
            if (primero.GalponId == segundo.GalponId)
            {
                return true;
            }

            var docPrimero = primero.Galpon?.DocumentoIdentidad?.Trim();
            var docSegundo = segundo.Galpon?.DocumentoIdentidad?.Trim();
            if (!string.IsNullOrEmpty(docPrimero) && !string.IsNullOrEmpty(docSegundo))
            {
                return string.Equals(docPrimero, docSegundo, StringComparison.OrdinalIgnoreCase);
            }

            return false;
        }

        /// <summary>
        /// Calcula el emparejamiento máximo con mínima diferencia total de peso respetando tolerancia y compadres.
        /// </summary>
        public static ResultadoEmparejamientoOptimo CalcularEmparejamientoOptimo(
            IReadOnlyList<GalloCombate> candidatos,
            decimal toleranciaGramos)
        {
            var ordenados = candidatos
                .OrderBy(g => g.PesoGramos)
                .ThenBy(g => g.Id)
                .ToList();

            var n = ordenados.Count;
            if (n < 2)
            {
                return new ResultadoEmparejamientoOptimo
                {
                    SinPareja = ordenados
                };
            }

            var adyacencia = new List<int>[n];
            for (var i = 0; i < n; i++)
            {
                adyacencia[i] = new List<int>();
            }

            for (var i = 0; i < n; i++)
            {
                for (var j = i + 1; j < n; j++)
                {
                    if (EsMismoDuenioOGalpon(ordenados[i], ordenados[j]))
                    {
                        continue;
                    }

                    var diferencia = Math.Abs(ordenados[i].PesoGramos - ordenados[j].PesoGramos);
                    if (diferencia <= toleranciaGramos)
                    {
                        adyacencia[i].Add(j);
                        adyacencia[j].Add(i);
                    }
                }
            }

            var visitado = new bool[n];
            var emparejadosGlobal = new bool[n];
            var cruces = new List<CrucePropuestoCotejo>();

            for (var inicio = 0; inicio < n; inicio++)
            {
                if (visitado[inicio])
                {
                    continue;
                }

                var componente = new List<int>();
                var cola = new Queue<int>();
                visitado[inicio] = true;
                cola.Enqueue(inicio);

                while (cola.Count > 0)
                {
                    var actual = cola.Dequeue();
                    componente.Add(actual);
                    foreach (var vecino in adyacencia[actual])
                    {
                        if (!visitado[vecino])
                        {
                            visitado[vecino] = true;
                            cola.Enqueue(vecino);
                        }
                    }
                }

                if (componente.Count < 2)
                {
                    continue;
                }

                componente.Sort();
                var paresComponente = componente.Count <= LIMITE_NODOS_PROGRAMACION_DINAMICA
                    ? ResolverComponenteExacta(componente, ordenados, adyacencia)
                    : ResolverComponenteGrande(componente, ordenados, adyacencia);

                foreach (var (indiceA, indiceB) in paresComponente)
                {
                    emparejadosGlobal[indiceA] = true;
                    emparejadosGlobal[indiceB] = true;
                    var galloRojo = ordenados[indiceA];
                    var galloAzul = ordenados[indiceB];
                    if (galloRojo.PesoGramos > galloAzul.PesoGramos)
                    {
                        (galloRojo, galloAzul) = (galloAzul, galloRojo);
                    }

                    cruces.Add(new CrucePropuestoCotejo
                    {
                        GalloRojo = galloRojo,
                        GalloAzul = galloAzul,
                        DiferenciaPesoGramos = Math.Abs(galloRojo.PesoGramos - galloAzul.PesoGramos)
                    });
                }
            }

            var sinPareja = new List<GalloCombate>();
            for (var i = 0; i < n; i++)
            {
                if (!emparejadosGlobal[i])
                {
                    sinPareja.Add(ordenados[i]);
                }
            }

            cruces = cruces
                .OrderBy(c => Math.Min(c.GalloRojo.PesoGramos, c.GalloAzul.PesoGramos))
                .ThenBy(c => c.DiferenciaPesoGramos)
                .ThenBy(c => c.GalloRojo.Id)
                .ToList();

            return new ResultadoEmparejamientoOptimo
            {
                Cruces = cruces,
                SinPareja = sinPareja
            };
        }

        /// <summary>
        /// Resuelve ganador oficial (gallo y galpon) contemplando victorias directas y por descalificación del rival.
        /// </summary>
        public static (int? GalloId, int? GalponId) ObtenerGanador(PeleaCombate pelea)
        {
            if (pelea.Resultado == ResultadoPelea.VictoriaRoja
                || pelea.Resultado == ResultadoPelea.DescalificacionAzul)
            {
                return (pelea.GalloRojoId, pelea.GalloRojo?.GalponId);
            }

            if (pelea.Resultado == ResultadoPelea.VictoriaAzul
                || pelea.Resultado == ResultadoPelea.DescalificacionRoja)
            {
                return (pelea.GalloAzulId, pelea.GalloAzul?.GalponId);
            }

            return (null, null);
        }

        /// <summary>
        /// Calcula el ranking oficial del torneo aplicando puntos y desempates por Factor Tiempo.
        /// </summary>
        public static List<ElementoClasificacionCalculada> CalcularLeaderboard(
            EventoGallera evento,
            IReadOnlyList<Galpon> galpones,
            IReadOnlyList<PeleaCombate> peleasOficialesFinalizadas,
            Func<Galpon, string?>? resolverFotoUrl = null)
        {
            var elementos = galpones.Select(t => new ElementoClasificacionCalculada
            {
                GalponId = t.Id,
                NombreGalpon = t.NombreGalpon,
                NombreDuenio = t.NombreDuenio,
                Ciudad = t.Ciudad,
                Pais = t.Pais,
                FotoUrl = resolverFotoUrl is not null ? resolverFotoUrl(t) : t.FotoUrl
            }).ToList();

            var porGalpon = elementos.ToDictionary(e => e.GalponId);

            foreach (var pelea in peleasOficialesFinalizadas)
            {
                if (pelea.Estado != EstadoPelea.Finalizada || pelea.TipoPelea != TipoPelea.TorneoOficial)
                {
                    continue;
                }

                var galponRojaId = pelea.GalloRojo?.GalponId;
                var galponAzulId = pelea.GalloAzul?.GalponId;

                var participantes = new HashSet<int>();
                if (galponRojaId.HasValue)
                {
                    participantes.Add(galponRojaId.Value);
                }
                if (galponAzulId.HasValue)
                {
                    participantes.Add(galponAzulId.Value);
                }

                foreach (var galponId in participantes)
                {
                    if (!porGalpon.TryGetValue(galponId, out var elemento))
                    {
                        continue;
                    }

                    var esRojo = galponRojaId == galponId;
                    var esAzul = galponAzulId == galponId;
                    elemento.PeleasDisputadas++;

                    if (pelea.Resultado == ResultadoPelea.Tablas)
                    {
                        elemento.PeleasEmpatadas++;
                        elemento.PuntosTotales += evento.PuntosEmpate;
                    }
                    else if ((esRojo && pelea.Resultado is ResultadoPelea.VictoriaRoja or ResultadoPelea.DescalificacionAzul) ||
                             (esAzul && pelea.Resultado is ResultadoPelea.VictoriaAzul or ResultadoPelea.DescalificacionRoja))
                    {
                        elemento.PeleasGanadas++;
                        elemento.PuntosTotales += evento.PuntosVictoria;
                        elemento.TiempoTotalVictoriaSegundos += Math.Max(0, pelea.DuracionSegundos);
                    }
                    else if ((esRojo && pelea.Resultado is ResultadoPelea.VictoriaAzul or ResultadoPelea.DescalificacionRoja) ||
                             (esAzul && pelea.Resultado is ResultadoPelea.VictoriaRoja or ResultadoPelea.DescalificacionAzul) ||
                             pelea.Resultado == ResultadoPelea.DobleDescalificacion)
                    {
                        elemento.PeleasPerdidas++;
                        elemento.PuntosTotales += evento.PuntosDerrota;
                    }
                }
            }

            foreach (var elemento in elementos)
            {
                var minutos = elemento.TiempoTotalVictoriaSegundos / 60;
                var segundos = elemento.TiempoTotalVictoriaSegundos % 60;
                elemento.TiempoTotalVictoriaFormateado = $"{minutos:D2}:{segundos:D2}";
            }

            var ranking = elementos
                .OrderByDescending(r => r.PuntosTotales)
                .ThenBy(r => r.PeleasGanadas == 0 ? int.MaxValue : r.TiempoTotalVictoriaSegundos)
                .ThenByDescending(r => r.PeleasGanadas)
                .ThenBy(r => r.PeleasPerdidas)
                .ThenByDescending(r => r.PeleasDisputadas)
                .ThenBy(r => r.NombreGalpon, StringComparer.OrdinalIgnoreCase)
                .ToList();

            for (var i = 0; i < ranking.Count; i++)
            {
                ranking[i].Posicion = i + 1;
            }

            for (var i = 1; i < ranking.Count; i++)
            {
                var anterior = ranking[i - 1];
                var actual = ranking[i];
                if (actual.PeleasDisputadas > 0
                    && anterior.PuntosTotales == actual.PuntosTotales
                    && anterior.PeleasGanadas == actual.PeleasGanadas
                    && anterior.PeleasPerdidas == actual.PeleasPerdidas
                    && (actual.PeleasGanadas == 0
                        || anterior.TiempoTotalVictoriaSegundos == actual.TiempoTotalVictoriaSegundos))
                {
                    anterior.EmpateTecnico = true;
                    actual.EmpateTecnico = true;
                }
            }

            return ranking;
        }

        /// <summary>
        /// Selecciona la pelea oficial ganada en combate (Nocaut o Abandono) con menor duración cronometrada.
        /// </summary>
        public static PeleaCombate? SeleccionarPeleaMasRapida(IEnumerable<PeleaCombate> peleas)
        {
            return peleas
                .Where(p =>
                    p.Estado == EstadoPelea.Finalizada &&
                    p.TipoPelea == TipoPelea.TorneoOficial &&
                    p.DuracionSegundos > 0 &&
                    (p.Resultado == ResultadoPelea.VictoriaRoja || p.Resultado == ResultadoPelea.VictoriaAzul) &&
                    (p.MotivoFin == MotivoFinalizacionPelea.Nocaut || p.MotivoFin == MotivoFinalizacionPelea.Abandono))
                .OrderBy(p => p.DuracionSegundos)
                .ThenBy(p => p.NumeroPelea)
                .FirstOrDefault();
        }

        /// <summary>
        /// Explica el motivo por el que un gallo quedó sin pareja tras el algoritmo.
        /// </summary>
        public static Dictionary<int, string> DiagnosticarMotivosSinPareja(
            IReadOnlyList<GalloCombate> todosCandidatos,
            IReadOnlyList<GalloCombate> sinPareja,
            decimal toleranciaGramos)
        {
            var motivos = new Dictionary<int, string>();
            foreach (var gallo in sinPareja)
            {
                var hayRivalEnPesoMismaGalpon = todosCandidatos.Any(otro =>
                    otro.Id != gallo.Id &&
                    EsMismoDuenioOGalpon(gallo, otro) &&
                    Math.Abs(gallo.PesoGramos - otro.PesoGramos) <= toleranciaGramos);

                var hayRivalValidoEnPeso = todosCandidatos.Any(otro =>
                    otro.Id != gallo.Id &&
                    !EsMismoDuenioOGalpon(gallo, otro) &&
                    Math.Abs(gallo.PesoGramos - otro.PesoGramos) <= toleranciaGramos);

                if (hayRivalValidoEnPeso)
                {
                    motivos[gallo.Id] = "Sus posibles rivales fueron emparejados con menor diferencia de peso.";
                }
                else if (hayRivalEnPesoMismaGalpon)
                {
                    motivos[gallo.Id] = "Solo tiene rivales en peso de su misma galpon o propietario (regla de compadres).";
                }
                else
                {
                    motivos[gallo.Id] = $"Sin rival disponible dentro de la tolerancia de {toleranciaGramos:0.#} g.";
                }
            }

            return motivos;
        }

        public static string FormatearMotivoFin(MotivoFinalizacionPelea motivo)
        {
            return motivo switch
            {
                MotivoFinalizacionPelea.Nocaut => "Nocaut",
                MotivoFinalizacionPelea.Abandono => "Abandono",
                MotivoFinalizacionPelea.LimiteTiempo => "Límite de tiempo",
                MotivoFinalizacionPelea.Descalificacion => "Descalificación",
                MotivoFinalizacionPelea.PactoFinalizado => "Pacto finalizado",
                _ => "Pendiente"
            };
        }

        private static List<(int, int)> ResolverComponenteExacta(
            List<int> componente,
            List<GalloCombate> ordenados,
            List<int>[] adyacencia)
        {
            var k = componente.Count;
            var mapaLocal = new Dictionary<int, int>(k);
            for (var i = 0; i < k; i++)
            {
                mapaLocal[componente[i]] = i;
            }

            var vecinosLocales = new List<int>[k];
            for (var i = 0; i < k; i++)
            {
                var global = componente[i];
                vecinosLocales[i] = adyacencia[global]
                    .Select(v => mapaLocal[v])
                    .OrderBy(v => Math.Abs(ordenados[componente[i]].PesoGramos - ordenados[componente[v]].PesoGramos))
                    .ThenBy(v => v)
                    .ToList();
            }

            var memo = new Dictionary<int, (int Pares, decimal SumaDif, int Eleccion)>();

            (int Pares, decimal SumaDif, int Eleccion) Resolver(int mascara)
            {
                if (mascara == 0)
                {
                    return (0, 0m, -1);
                }

                if (memo.TryGetValue(mascara, out var cacheado))
                {
                    return cacheado;
                }

                var primero = BitOperationsTrailingZeroCount(mascara);
                var sinPrimero = mascara & ~(1 << primero);

                // Opción 1: dejar este nodo sin pareja
                var mejor = Resolver(sinPrimero);
                var resultado = (mejor.Pares, mejor.SumaDif, -1);

                // Opción 2: emparejar con cada vecino disponible
                foreach (var vecino in vecinosLocales[primero])
                {
                    if ((sinPrimero & (1 << vecino)) == 0)
                    {
                        continue;
                    }

                    var sub = Resolver(sinPrimero & ~(1 << vecino));
                    var paresCandidato = 1 + sub.Pares;
                    var difArista = Math.Abs(ordenados[componente[primero]].PesoGramos - ordenados[componente[vecino]].PesoGramos);
                    var sumaCandidato = difArista + sub.SumaDif;

                    if (paresCandidato > resultado.Pares ||
                        (paresCandidato == resultado.Pares && sumaCandidato < resultado.SumaDif))
                    {
                        resultado = (paresCandidato, sumaCandidato, vecino);
                    }
                }

                memo[mascara] = resultado;
                return resultado;
            }

            var mascaraInicial = (1 << k) - 1;
            Resolver(mascaraInicial);

            var pares = new List<(int, int)>();
            var mascaraActual = mascaraInicial;
            while (mascaraActual != 0)
            {
                var primero = BitOperationsTrailingZeroCount(mascaraActual);
                var estado = Resolver(mascaraActual);
                if (estado.Eleccion < 0)
                {
                    mascaraActual &= ~(1 << primero);
                }
                else
                {
                    pares.Add((componente[primero], componente[estado.Eleccion]));
                    mascaraActual &= ~(1 << primero);
                    mascaraActual &= ~(1 << estado.Eleccion);
                }
            }

            return pares;
        }

        private static int BitOperationsTrailingZeroCount(int valor)
        {
            var indice = 0;
            while ((valor & (1 << indice)) == 0)
            {
                indice++;
            }
            return indice;
        }

        /// <summary>
        /// Algoritmo de Edmonds (Blossom) para cardinalidad máxima en grafos generales,
        /// seguido de optimización local 2-opt para minimizar la diferencia total de peso.
        /// </summary>
        private static List<(int, int)> ResolverComponenteGrande(
            List<int> componente,
            List<GalloCombate> ordenados,
            List<int>[] adyacencia)
        {
            var k = componente.Count;
            var mapaLocal = new Dictionary<int, int>(k);
            for (var i = 0; i < k; i++)
            {
                mapaLocal[componente[i]] = i;
            }

            var grafo = new List<int>[k];
            var sonVecinos = new bool[k, k];
            for (var i = 0; i < k; i++)
            {
                grafo[i] = adyacencia[componente[i]]
                    .Select(v => mapaLocal[v])
                    .OrderBy(v => Math.Abs(ordenados[componente[i]].PesoGramos - ordenados[componente[v]].PesoGramos))
                    .ToList();
                foreach (var v in grafo[i])
                {
                    sonVecinos[i, v] = true;
                }
            }

            var pareja = Enumerable.Repeat(-1, k).ToArray();
            var padre = new int[k];
            var baseFlor = new int[k];
            var usado = new bool[k];
            var enFlor = new bool[k];

            int EncontrarAncestroComun(int a, int b)
            {
                var marcado = new bool[k];
                while (true)
                {
                    a = baseFlor[a];
                    marcado[a] = true;
                    if (pareja[a] == -1) break;
                    a = padre[pareja[a]];
                }
                while (true)
                {
                    b = baseFlor[b];
                    if (marcado[b]) return b;
                    b = padre[pareja[b]];
                }
            }

            void MarcarCamino(int v, int b, int hijos)
            {
                while (baseFlor[v] != b)
                {
                    enFlor[baseFlor[v]] = true;
                    enFlor[baseFlor[pareja[v]]] = true;
                    padre[v] = hijos;
                    hijos = pareja[v];
                    v = padre[pareja[v]];
                }
            }

            int BuscarCaminoAumentante(int raiz)
            {
                Array.Fill(usado, false);
                Array.Fill(padre, -1);
                for (var i = 0; i < k; i++) baseFlor[i] = i;

                var cola = new Queue<int>();
                usado[raiz] = true;
                cola.Enqueue(raiz);

                while (cola.Count > 0)
                {
                    var v = cola.Dequeue();
                    foreach (var u in grafo[v])
                    {
                        if (baseFlor[v] == baseFlor[u] || pareja[v] == u) continue;
                        if (u == raiz || (pareja[u] != -1 && padre[pareja[u]] != -1))
                        {
                            var b = EncontrarAncestroComun(v, u);
                            Array.Fill(enFlor, false);
                            MarcarCamino(v, b, u);
                            MarcarCamino(u, b, v);
                            for (var i = 0; i < k; i++)
                            {
                                if (enFlor[baseFlor[i]])
                                {
                                    baseFlor[i] = b;
                                    if (!usado[i])
                                    {
                                        usado[i] = true;
                                        cola.Enqueue(i);
                                    }
                                }
                            }
                        }
                        else if (padre[u] == -1)
                        {
                            padre[u] = v;
                            if (pareja[u] == -1)
                            {
                                return u;
                            }
                            var p = pareja[u];
                            if (!usado[p])
                            {
                                usado[p] = true;
                                cola.Enqueue(p);
                            }
                        }
                    }
                }
                return -1;
            }

            for (var i = 0; i < k; i++)
            {
                if (pareja[i] != -1) continue;
                var fin = BuscarCaminoAumentante(i);
                while (fin != -1)
                {
                    var pv = padre[fin];
                    var ppv = pareja[pv];
                    pareja[fin] = pv;
                    pareja[pv] = fin;
                    fin = ppv;
                }
            }

            // Refinamiento 2-opt conservando cardinalidad máxima y reduciendo suma de diferencias
            decimal Dif(int a, int b) =>
                Math.Abs(ordenados[componente[a]].PesoGramos - ordenados[componente[b]].PesoGramos);

            bool huboMejora;
            do
            {
                huboMejora = false;
                for (var a = 0; a < k; a++)
                {
                    var b = pareja[a];
                    if (b == -1 || a > b) continue;

                    for (var c = a + 1; c < k; c++)
                    {
                        if (c == b) continue;
                        var d = pareja[c];
                        if (d == -1)
                        {
                            // Reemplazo con nodo libre si mejora diferencia
                            if (sonVecinos[a, c] && Dif(a, c) < Dif(a, b))
                            {
                                pareja[b] = -1;
                                pareja[a] = c;
                                pareja[c] = a;
                                b = c;
                                huboMejora = true;
                            }
                            else if (sonVecinos[b, c] && Dif(b, c) < Dif(a, b))
                            {
                                pareja[a] = -1;
                                pareja[b] = c;
                                pareja[c] = b;
                                huboMejora = true;
                                break;
                            }
                            continue;
                        }

                        if (c > d) continue;

                        var costoActual = Dif(a, b) + Dif(c, d);
                        if (sonVecinos[a, c] && sonVecinos[b, d])
                        {
                            var costoCruzado1 = Dif(a, c) + Dif(b, d);
                            if (costoCruzado1 < costoActual)
                            {
                                pareja[a] = c;
                                pareja[c] = a;
                                pareja[b] = d;
                                pareja[d] = b;
                                b = c;
                                huboMejora = true;
                                continue;
                            }
                        }

                        if (sonVecinos[a, d] && sonVecinos[b, c])
                        {
                            var costoCruzado2 = Dif(a, d) + Dif(b, c);
                            if (costoCruzado2 < costoActual)
                            {
                                pareja[a] = d;
                                pareja[d] = a;
                                pareja[b] = c;
                                pareja[c] = b;
                                b = d;
                                huboMejora = true;
                            }
                        }
                    }
                }
            } while (huboMejora);

            var resultado = new List<(int, int)>();
            for (var i = 0; i < k; i++)
            {
                if (pareja[i] > i)
                {
                    resultado.Add((componente[i], componente[pareja[i]]));
                }
            }

            return resultado;
        }
    }
}
