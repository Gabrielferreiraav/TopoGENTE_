using System;
using System.Collections.Generic;
using TopoGENTE.Domain.Exceptions;
using TopoGENTE.Domain.ValueObjects;

namespace TopoGente.Core.Services
{
    /// <summary>
    /// Validação topológica de breaklines antes da triangulação de Delaunay Restrita (CDT).
    ///
    /// Uma breakline só pode ser representada como UMA aresta restrita entre dois vértices
    /// de campo se nenhum outro elemento tocar o seu interior. São rejeitados:
    ///   1. Cruzamento próprio entre duas breaklines.
    ///   2. Junção em T: extremo de uma breakline sobre o interior de outra.
    ///   3. Sobreposição colinear (inclusive breaklines duplicadas ou invertidas).
    ///   4. Vértice de campo sobre o interior de uma breakline.
    /// Em todos os casos o motor de triangulação subdividiria ou descartaria a restrição em
    /// silêncio (comportamento verificado no Tinfour.NET 0.99.0-rc1).
    ///
    /// ALGORITMO: varredura por eventos em X com lista de segmentos ativos — cada novo segmento
    /// é testado contra todos os ativos. Custo O(n log n + n·k), k = segmentos ativos simultâneos;
    /// pior caso O(n²). NÃO é Bentley-Ottmann (que exigiria árvore ordenada em Y e eventos de
    /// interseção). Os vértices sobre breaklines são localizados por busca binária em X.
    ///
    /// TOLERÂNCIA: os testes de orientação usam distância perpendicular (em unidades de
    /// coordenada), comparada ao maior valor entre
    ///   (a) a tolerância planimétrica do levantamento, quando informada (a mesma que rege a
    ///       coincidência de vértices no MDT), e
    ///   (b) um piso numérico relativo à extensão do conjunto de vértices
    ///       (<see cref="FatorToleranciaRelativa"/> × maior lado do retângulo envolvente).
    /// O motor Tinfour.NET 0.99.0-rc1 encaminha uma restrição por qualquer vértice a menos de
    /// ~(espaçamento nominal × 10⁻⁵) dela; com a tolerância (a) ≥ esse valor, o domínio rejeita
    /// o caso com mensagem explícita antes que o motor o altere em silêncio.
    /// </summary>
    public static class SweepLineValidator
    {
        /// <summary>
        /// Fator aplicado à extensão do levantamento para obter a tolerância de colinearidade.
        /// Para um levantamento de 1 km resulta em 1 µm: acima do ruído de ponto flutuante de
        /// coordenadas UTM (ulp(7·10⁶) ≈ 10⁻⁹ m) e muito abaixo de qualquer precisão de campo.
        /// </summary>
        public const double FatorToleranciaRelativa = 1e-9;

        private sealed class Segment
        {
            public required TerrainVertex A { get; init; }
            public required TerrainVertex B { get; init; }
            public required Breakline Original { get; init; }
            public double MinX => Math.Min(A.X, B.X);
            public double MaxX => Math.Max(A.X, B.X);
        }

        private readonly record struct Event(double X, int Type, Segment Segment) : IComparable<Event>
        {
            // Início (0) antes de fim (1) na mesma abscissa: segmentos que apenas se tocam
            // ficam ativos ao mesmo tempo e são comparados.
            public int CompareTo(Event other)
            {
                int c = X.CompareTo(other.X);
                return c != 0 ? c : Type.CompareTo(other.Type);
            }
        }

        // ---------------------------------------------------------------------
        // API pública
        // ---------------------------------------------------------------------

        /// <summary>
        /// Valida conflitos entre breaklines. Os extremos de cada breakline são resolvidos
        /// pelo <see cref="TerrainVertex.Id"/>, nunca pela posição no span.
        /// </summary>
        /// <exception cref="TopoGenteDomainException">Ids de vértice duplicados.</exception>
        /// <exception cref="InvalidBreaklineException">Breakline referencia Id inexistente.</exception>
        /// <exception cref="BreaklineConflictException">Cruzamento, junção em T ou sobreposição.</exception>
        public static void ValidarCruzamentos(ReadOnlySpan<TerrainVertex> vertices, ReadOnlySpan<Breakline> breaklines)
        {
            if (breaklines.Length < 2) return;
            ValidarCruzamentos(IndexarPorId(vertices), breaklines.ToArray());
        }

        /// <summary>
        /// Valida conflitos entre breaklines resolvendo os extremos por Id no dicionário informado.
        /// </summary>
        /// <exception cref="InvalidBreaklineException">Breakline referencia Id inexistente.</exception>
        /// <exception cref="BreaklineConflictException">Cruzamento, junção em T ou sobreposição.</exception>
        /// <param name="toleranciaPlanimetrica">
        /// Tolerância planimétrica do levantamento (unidades de coordenada). Opcional: sem ela,
        /// vale só o piso numérico relativo.
        /// </param>
        public static void ValidarCruzamentos(
            IReadOnlyDictionary<int, TerrainVertex> verticesPorId,
            IReadOnlyCollection<Breakline> breaklines,
            double toleranciaPlanimetrica = 0)
        {
            if (breaklines.Count < 2) return;

            double eps = CalcularTolerancia(verticesPorId.Values, toleranciaPlanimetrica);
            var events = new List<Event>(breaklines.Count * 2);

            foreach (var bl in breaklines)
            {
                var seg = new Segment
                {
                    A = ResolverExtremo(verticesPorId, bl, bl.StartVertexId),
                    B = ResolverExtremo(verticesPorId, bl, bl.EndVertexId),
                    Original = bl
                };
                // Intervalo em X alargado por eps: toques dentro da tolerância não escapam da varredura.
                events.Add(new Event(seg.MinX - eps, 0, seg));
                events.Add(new Event(seg.MaxX + eps, 1, seg));
            }

            events.Sort();

            var ativos = new List<Segment>();
            foreach (var ev in events)
            {
                if (ev.Type == 0)
                {
                    foreach (var outro in ativos)
                        VerificarPar(ev.Segment, outro, eps);
                    ativos.Add(ev.Segment);
                }
                else
                {
                    ativos.Remove(ev.Segment);
                }
            }
        }

        /// <summary>
        /// Rejeita vértices de campo que caem sobre o interior de uma breakline sem serem seus extremos.
        /// O correto, topograficamente, é dividir a breakline nesse vértice.
        /// </summary>
        /// <exception cref="InvalidBreaklineException">Breakline referencia Id inexistente.</exception>
        /// <exception cref="BreaklineConflictException">Vértice sobre o interior de uma breakline.</exception>
        /// <param name="toleranciaPlanimetrica">
        /// Tolerância planimétrica do levantamento: um vértice a menos dessa distância do interior
        /// da breakline é considerado sobre ela. Opcional: sem ela, vale só o piso numérico relativo.
        /// </param>
        public static void ValidarVerticesSobreBreaklines(
            IReadOnlyDictionary<int, TerrainVertex> verticesPorId,
            IReadOnlyCollection<Breakline> breaklines,
            double toleranciaPlanimetrica = 0)
        {
            if (breaklines.Count == 0 || verticesPorId.Count < 3) return;

            double eps = CalcularTolerancia(verticesPorId.Values, toleranciaPlanimetrica);

            var ordenados = new List<TerrainVertex>(verticesPorId.Values).ToArray();
            Array.Sort(ordenados, (p, q) => p.X.CompareTo(q.X));

            foreach (var bl in breaklines)
            {
                var a = ResolverExtremo(verticesPorId, bl, bl.StartVertexId);
                var b = ResolverExtremo(verticesPorId, bl, bl.EndVertexId);
                double minX = Math.Min(a.X, b.X) - eps, maxX = Math.Max(a.X, b.X) + eps;
                double minY = Math.Min(a.Y, b.Y) - eps, maxY = Math.Max(a.Y, b.Y) + eps;

                for (int i = PrimeiroComXMaiorOuIgual(ordenados, minX); i < ordenados.Length && ordenados[i].X <= maxX; i++)
                {
                    var p = ordenados[i];
                    if (p.Id == a.Id || p.Id == b.Id) continue;
                    if (p.Y < minY || p.Y > maxY) continue;

                    if (Orientacao(a, b, p, eps) == 0 && EstaNoSegmento(a, b, p, eps))
                    {
                        throw new BreaklineConflictException(
                            $"O vértice {p.Id} está sobre a breakline ({bl.StartVertexId} → {bl.EndVertexId}) " +
                            "sem ser um de seus extremos. Divida a breakline nesse vértice.");
                    }
                }
            }
        }

        // ---------------------------------------------------------------------
        // Geometria
        // ---------------------------------------------------------------------

        private static void VerificarPar(Segment s1, Segment s2, double eps)
        {
            var b1 = s1.Original; var b2 = s2.Original;
            string nome1 = $"({b1.StartVertexId} → {b1.EndVertexId})";
            string nome2 = $"({b2.StartVertexId} → {b2.EndVertexId})";

            // Extremos compartilhados por Id
            int compartilhados = 0;
            TerrainVertex? comum = null;
            foreach (var p in new[] { s1.A, s1.B })
                foreach (var q in new[] { s2.A, s2.B })
                    if (p.Id == q.Id) { compartilhados++; comum = p; }

            if (compartilhados == 2)
                throw new BreaklineConflictException(
                    $"Breaklines duplicadas: {nome1} e {nome2} ligam os mesmos vértices.");

            if (compartilhados == 1)
            {
                // Só há conflito se a outra extremidade de cada uma seguir na mesma direção
                // a partir do vértice comum (sobreposição colinear parcial).
                var c = comum!.Value;
                var o1 = s1.A.Id == c.Id ? s1.B : s1.A;
                var o2 = s2.A.Id == c.Id ? s2.B : s2.A;
                bool colinear = Orientacao(c, o1, o2, eps) == 0;
                double produtoEscalar = (o1.X - c.X) * (o2.X - c.X) + (o1.Y - c.Y) * (o2.Y - c.Y);
                if (colinear && produtoEscalar > 0)
                    throw new BreaklineConflictException(
                        $"Sobreposição colinear: as breaklines {nome1} e {nome2} partem do vértice {c.Id} " +
                        "na mesma direção. Encadeie-as pelo vértice intermediário.");
                return;
            }

            int d1 = Orientacao(s1.A, s1.B, s2.A, eps);
            int d2 = Orientacao(s1.A, s1.B, s2.B, eps);
            int d3 = Orientacao(s2.A, s2.B, s1.A, eps);
            int d4 = Orientacao(s2.A, s2.B, s1.B, eps);

            if (d1 * d2 < 0 && d3 * d4 < 0)
                throw new BreaklineConflictException(
                    $"Conflito geometrico de linhas de quebra detectado. Segmento A (Vertices {b1.StartVertexId}-{b1.EndVertexId}) " +
                    $"intercepta Segmento B (Vertices {b2.StartVertexId}-{b2.EndVertexId}) fora de um vertice comum.");

            bool toque =
                (d1 == 0 && EstaNoSegmento(s1.A, s1.B, s2.A, eps)) ||
                (d2 == 0 && EstaNoSegmento(s1.A, s1.B, s2.B, eps)) ||
                (d3 == 0 && EstaNoSegmento(s2.A, s2.B, s1.A, eps)) ||
                (d4 == 0 && EstaNoSegmento(s2.A, s2.B, s1.B, eps));

            if (!toque) return;

            if (d1 == 0 && d2 == 0)
                throw new BreaklineConflictException(
                    $"Sobreposição colinear: as breaklines {nome1} e {nome2} compartilham um trecho.");

            throw new BreaklineConflictException(
                $"Junção em T: um extremo de {nome1} ou {nome2} toca o interior da outra breakline " +
                "(ou dois vértices distintos ocupam o mesmo ponto). Divida a breakline no ponto de contato.");
        }

        /// <summary>
        /// Sinal da orientação de p em relação à reta orientada a→b, com zona morta de largura eps
        /// medida como distância perpendicular. Retorna −1, 0 ou +1.
        /// </summary>
        private static int Orientacao(TerrainVertex a, TerrainVertex b, TerrainVertex p, double eps)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y;
            double comprimento = Math.Sqrt(dx * dx + dy * dy);
            if (comprimento <= eps) return 0;

            double distancia = (dx * (p.Y - a.Y) - dy * (p.X - a.X)) / comprimento;
            if (Math.Abs(distancia) <= eps) return 0;
            return Math.Sign(distancia);
        }

        /// <summary>
        /// Para p (aproximadamente) colinear com a→b: indica se p está no segmento fechado [a, b].
        /// </summary>
        private static bool EstaNoSegmento(TerrainVertex a, TerrainVertex b, TerrainVertex p, double eps) =>
            p.X >= Math.Min(a.X, b.X) - eps && p.X <= Math.Max(a.X, b.X) + eps &&
            p.Y >= Math.Min(a.Y, b.Y) - eps && p.Y <= Math.Max(a.Y, b.Y) + eps;

        private static double CalcularTolerancia(IEnumerable<TerrainVertex> vertices, double toleranciaPlanimetrica)
        {
            double minX = double.MaxValue, maxX = double.MinValue, minY = double.MaxValue, maxY = double.MinValue;
            foreach (var v in vertices)
            {
                if (v.X < minX) minX = v.X; if (v.X > maxX) maxX = v.X;
                if (v.Y < minY) minY = v.Y; if (v.Y > maxY) maxY = v.Y;
            }

            double extensao = Math.Max(maxX - minX, maxY - minY);
            if (!(extensao > 0)) extensao = 1.0;
            double piso = FatorToleranciaRelativa * extensao;
            return toleranciaPlanimetrica > piso ? toleranciaPlanimetrica : piso;
        }

        // ---------------------------------------------------------------------
        // Auxiliares
        // ---------------------------------------------------------------------

        private static Dictionary<int, TerrainVertex> IndexarPorId(ReadOnlySpan<TerrainVertex> vertices)
        {
            var porId = new Dictionary<int, TerrainVertex>(vertices.Length);
            foreach (var v in vertices)
            {
                if (!porId.TryAdd(v.Id, v))
                    throw new TopoGenteDomainException(
                        $"Id de vértice duplicado na nuvem de pontos: {v.Id}. Cada vértice de campo deve ter Id único.");
            }
            return porId;
        }

        private static TerrainVertex ResolverExtremo(
            IReadOnlyDictionary<int, TerrainVertex> verticesPorId, Breakline bl, int vertexId)
        {
            if (!verticesPorId.TryGetValue(vertexId, out var v))
                throw new InvalidBreaklineException(
                    $"Breakline ({bl.StartVertexId} → {bl.EndVertexId}) referencia o vértice {vertexId}, " +
                    "inexistente na nuvem de pontos.");
            return v;
        }

        private static int PrimeiroComXMaiorOuIgual(TerrainVertex[] ordenados, double x)
        {
            int lo = 0, hi = ordenados.Length;
            while (lo < hi)
            {
                int mid = (lo + hi) >>> 1;
                if (ordenados[mid].X < x) lo = mid + 1; else hi = mid;
            }
            return lo;
        }
    }
}
