using System;
using System.Collections.Generic;
using System.Linq;
using TopoGENTE.Domain.ValueObjects;

namespace TopoGente.Test.MDT;

/// <summary>
/// Invariantes geométricos de uma triangulação de Delaunay Restrita (CDT), usados como oráculo
/// nos testes de MDT. Os triângulos referenciam vértices por Id (nunca por posição no array).
/// </summary>
internal static class MalhaInvariantes
{
    public static Dictionary<int, TerrainVertex> PorId(TerrainVertex[] vertices) => vertices.ToDictionary(v => v.Id);

    /// <summary>Conjunto canônico de triângulos (Ids ordenados), independente da orientação e da ordem.</summary>
    public static HashSet<(int, int, int)> TriangulosCanonicos(IEnumerable<TerrainTriangle> triangulos) =>
        triangulos.Select(t =>
        {
            int[] v = [t.V0, t.V1, t.V2];
            Array.Sort(v);
            return (v[0], v[1], v[2]);
        }).ToHashSet();

    public static bool ArestaExiste(IEnumerable<TerrainTriangle> triangulos, int a, int b) =>
        triangulos.Any(t =>
        {
            int[] v = [t.V0, t.V1, t.V2];
            return v.Contains(a) && v.Contains(b);
        });

    public static double AreaTotal(TerrainVertex[] vertices, TerrainTriangle[] triangulos)
    {
        var p = PorId(vertices);
        return triangulos.Sum(t => Math.Abs(Cruz(p[t.V0], p[t.V1], p[t.V2])) / 2.0);
    }

    /// <summary>Vértices do casco convexo (cadeia monótona de Andrew), sem pontos colineares.</summary>
    public static TerrainVertex[] CascoConvexo(TerrainVertex[] vertices)
    {
        var pts = vertices.OrderBy(v => v.X).ThenBy(v => v.Y).ToArray();
        if (pts.Length < 3) return pts;

        var casco = new List<TerrainVertex>(2 * pts.Length);
        for (int fase = 0; fase < 2; fase++)
        {
            int inicio = casco.Count;
            foreach (var p in fase == 0 ? pts : pts.Reverse())
            {
                while (casco.Count >= inicio + 2 && Cruz(casco[^2], casco[^1], p) <= 0)
                    casco.RemoveAt(casco.Count - 1);
                casco.Add(p);
            }
            casco.RemoveAt(casco.Count - 1);
        }
        return casco.ToArray();
    }

    public static double AreaPoligono(TerrainVertex[] poligono)
    {
        // Fórmula de Gauss em coordenadas relativas ao primeiro vértice: com coordenadas UTM,
        // os produtos absolutos (~5·10¹²) perderiam ~10⁻³ m² de resolução.
        double s = 0, ox = poligono[0].X, oy = poligono[0].Y;
        for (int i = 0; i < poligono.Length; i++)
        {
            var a = poligono[i];
            var b = poligono[(i + 1) % poligono.Length];
            s += (a.X - ox) * (b.Y - oy) - (b.X - ox) * (a.Y - oy);
        }
        return Math.Abs(s) / 2.0;
    }

    /// <summary>
    /// Número de triângulos de qualquer triangulação de n pontos com h vértices no casco
    /// (relação de Euler para triangulações planas): T = 2n − 2 − h.
    /// </summary>
    public static int TriangulosEsperadosPorEuler(TerrainVertex[] vertices) =>
        2 * vertices.Length - 2 - CascoConvexo(vertices).Length;

    /// <summary>
    /// Pares (triângulo, vértice) que violam o critério de Delaunay Restrito: o vértice está
    /// estritamente dentro do circuncírculo do triângulo E é visível do interior do triângulo
    /// (o segmento baricentro → vértice não cruza nenhuma breakline).
    /// Sem breaklines, equivale ao critério de Delaunay clássico.
    /// </summary>
    public static int ViolacoesDelaunayRestrito(
        TerrainVertex[] vertices, TerrainTriangle[] triangulos, IReadOnlyCollection<Breakline> breaklines)
    {
        var p = PorId(vertices);
        var segmentos = breaklines.Select(b => (A: p[b.StartVertexId], B: p[b.EndVertexId])).ToArray();
        int violacoes = 0;

        foreach (var t in triangulos)
        {
            var a = p[t.V0]; var b = p[t.V1]; var c = p[t.V2];
            var (cx, cy, r2) = Circuncirculo(a, b, c);
            double gx = (a.X + b.X + c.X) / 3.0, gy = (a.Y + b.Y + c.Y) / 3.0;

            foreach (var q in vertices)
            {
                if (q.Id == a.Id || q.Id == b.Id || q.Id == c.Id) continue;

                double d2 = (q.X - cx) * (q.X - cx) + (q.Y - cy) * (q.Y - cy);
                if (d2 >= r2 * (1.0 - 1e-9)) continue; // fora ou sobre o círculo (folga relativa)

                bool visivel = !segmentos.Any(s =>
                    s.A.Id != q.Id && s.B.Id != q.Id && CruzamentoProprio(gx, gy, q.X, q.Y, s.A, s.B));
                if (visivel) violacoes++;
            }
        }

        return violacoes;
    }

    /// <summary>Maior raio de circuncírculo entre os triângulos da malha.</summary>
    public static double RaioCircunscritoMaximo(TerrainVertex[] vertices, TerrainTriangle[] triangulos)
    {
        var p = PorId(vertices);
        return triangulos.Max(t => Math.Sqrt(Circuncirculo(p[t.V0], p[t.V1], p[t.V2]).r2));
    }

    private static (double cx, double cy, double r2) Circuncirculo(TerrainVertex a, TerrainVertex b, TerrainVertex c)
    {
        // Em coordenadas relativas a 'a' para não perder precisão com coordenadas UTM.
        double bx = b.X - a.X, by = b.Y - a.Y, cx = c.X - a.X, cy = c.Y - a.Y;
        double d = 2.0 * (bx * cy - by * cx);
        double ux = (cy * (bx * bx + by * by) - by * (cx * cx + cy * cy)) / d;
        double uy = (bx * (cx * cx + cy * cy) - cx * (bx * bx + by * by)) / d;
        return (ux + a.X, uy + a.Y, ux * ux + uy * uy);
    }

    private static bool CruzamentoProprio(double px, double py, double qx, double qy, TerrainVertex a, TerrainVertex b)
    {
        static double Or(double ax, double ay, double bx, double by, double cx, double cy) =>
            (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);

        double d1 = Or(px, py, qx, qy, a.X, a.Y), d2 = Or(px, py, qx, qy, b.X, b.Y);
        double d3 = Or(a.X, a.Y, b.X, b.Y, px, py), d4 = Or(a.X, a.Y, b.X, b.Y, qx, qy);
        return d1 * d2 < 0 && d3 * d4 < 0;
    }

    private static double Cruz(TerrainVertex o, TerrainVertex a, TerrainVertex b) =>
        (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
}
