using System;
using System.Collections.Generic;
using System.Linq;
using TopoGENTE.Domain.Exceptions;
using TopoGENTE.Domain.ValueObjects;
using TopoGENTE.Infrastructure.Adapters;
using Xunit;

namespace TopoGente.Test.MDT;

/// <summary>
/// Fase 0 do plano de correção do RichFeatureTinfourAdapter: testes de caracterização.
///
/// Cada teste expressa o comportamento CORRETO esperado de um MDT por Delaunay Restrita (CDT)
/// e falha enquanto o defeito correspondente existir. Comportamento do Tinfour.NET 0.99.0-rc1
/// que fundamenta cada caso:
///   D1 — Lock() é só uma flag; Add() lança InvalidOperationException com a malha selada,
///        e o adaptador já mutou a coleção mestre antes da falha.
///   D2 — breaklines são resolvidas pela posição no array, não pelo Id do vértice.
///   D3 — AddConstraints(restoreConformity: true) insere vértices sintéticos (Steiner) e o
///        adaptador descarta os triângulos que os tocam, abrindo buracos ao longo da breakline.
///   D4 — o Tinfour descarta em silêncio restrições que se cruzam; AddConstraint não valida.
///   D5 — NaturalNeighborInterpolator devolve NaN sobre uma aresta restrita (interior à malha),
///        e o adaptador traduz isso como "fora do casco convexo".
///
/// Filtrar: dotnet test --filter "Fase=0-Caracterizacao"
/// </summary>
[Trait("Fase", "0-Caracterizacao")]
public class TinfourAdapterCaracterizacaoTests
{
    // -------------------------------------------------------------------------
    // Fixtures
    // -------------------------------------------------------------------------

    private static TerrainVertex[] NuvemAleatoria(int n, int seed, int idInicial = 0)
    {
        var rng = new Random(seed);
        return Enumerable.Range(0, n)
            .Select(i => new TerrainVertex(
                rng.NextDouble() * 100.0,
                rng.NextDouble() * 100.0,
                100.0 + rng.NextDouble() * 10.0,
                i + idInicial))
            .ToArray();
    }

    /// <summary>
    /// Vale em "V" com talvegue em x = 50: z = |x − 50|. Pontos de campo afastados ≥ 3 m do
    /// talvegue; o talvegue é levantado por 11 vértices (y = 0..100) encadeados como breakline.
    /// Com a restrição, a superfície exata é linear por partes e o talvegue tem cota 0.
    /// </summary>
    private static (TerrainVertex[] Pontos, Breakline[] Breaklines) ValeComTalvegue()
    {
        var rng = new Random(9);
        var pontos = new List<TerrainVertex>();
        int id = 0;
        for (int i = 0; i < 300; i++)
        {
            double x = rng.NextDouble() * 100.0, y = rng.NextDouble() * 100.0;
            if (Math.Abs(x - 50.0) < 3.0) continue;
            pontos.Add(new TerrainVertex(x, y, Math.Abs(x - 50.0), id++));
        }

        int primeiroTalvegue = id;
        for (int k = 0; k <= 10; k++)
            pontos.Add(new TerrainVertex(50.0, k * 10.0, 0.0, id++));

        var breaklines = Enumerable.Range(primeiroTalvegue, 10)
            .Select(i => new Breakline(i, i + 1))
            .ToArray();

        return (pontos.ToArray(), breaklines);
    }

    private static bool ArestaExiste(IEnumerable<TerrainTriangle> triangulos, int a, int b) =>
        triangulos.Any(t =>
        {
            int[] v = [t.V0, t.V1, t.V2];
            return v.Contains(a) && v.Contains(b);
        });

    private static double AreaTotal(TerrainVertex[] vertices, TerrainTriangle[] triangulos)
    {
        var porId = vertices.ToDictionary(v => v.Id);
        return triangulos.Sum(t =>
        {
            var a = porId[t.V0]; var b = porId[t.V1]; var c = porId[t.V2];
            return Math.Abs((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X)) / 2.0;
        });
    }

    // -------------------------------------------------------------------------
    // D1 — Inserção incremental após a geração da malha
    // -------------------------------------------------------------------------

    [Fact]
    public void D1_InsertVertex_SemBreaklines_VerticeEntraNaMalha()
    {
        var adapter = new RichFeatureTinfourAdapter();
        adapter.GenerateBaseDelaunayMesh(NuvemAleatoria(50, 1), [], 0.001);
        int triangulosAntes = adapter.GetCurrentMesh().Triangles.Length;

        adapter.InsertVertex(new TerrainVertex(50.1, 50.2, 105.0, 999));

        var (vertices, triangulos) = adapter.GetCurrentMesh();
        Assert.Contains(vertices, v => v.Id == 999);
        Assert.Contains(triangulos, t => t.V0 == 999 || t.V1 == 999 || t.V2 == 999);
        Assert.Equal(triangulosAntes + 2, triangulos.Length); // ponto interior: +2 triângulos
    }

    [Fact]
    public void D1_InsertVertex_ComBreaklineAtiva_VerticeEntraEBreaklinePermanece()
    {
        var pontos = NuvemAleatoria(50, 1);
        var breakline = new Breakline(0, 1);
        var adapter = new RichFeatureTinfourAdapter();
        adapter.GenerateBaseDelaunayMesh(pontos, [breakline], 0.001);

        // Ponto afastado da breakline para não interferir na aresta restrita
        var a = pontos[0]; var b = pontos[1];
        double mx = (a.X + b.X) / 2.0, my = (a.Y + b.Y) / 2.0;
        double nx = -(b.Y - a.Y), ny = b.X - a.X, len = Math.Sqrt(nx * nx + ny * ny);
        var novo = new TerrainVertex(mx + nx / len * 0.3, my + ny / len * 0.3, 104.0, 999);

        adapter.InsertVertex(novo);

        var (vertices, triangulos) = adapter.GetCurrentMesh();
        Assert.Contains(vertices, v => v.Id == 999);
        Assert.Contains(triangulos, t => t.V0 == 999 || t.V1 == 999 || t.V2 == 999);
        Assert.True(ArestaExiste(triangulos, 0, 1), "A breakline (0,1) deve continuar como aresta após a inserção.");
        Assert.True(adapter.ExisteBreakline(breakline));
    }

    [Fact]
    public void D1_InsertVertex_TodoVerticeDeDominioPertenceAAlgumTriangulo()
    {
        // Invariante de consistência: a coleção mestre e a malha não podem divergir,
        // nem mesmo quando uma operação falha no meio.
        var adapter = new RichFeatureTinfourAdapter();
        adapter.GenerateBaseDelaunayMesh(NuvemAleatoria(50, 1), [], 0.001);

        try { adapter.InsertVertex(new TerrainVertex(50.1, 50.2, 105.0, 999)); }
        catch (Exception) { /* a falha em si é coberta por outro teste; aqui só importa o estado */ }

        var (vertices, triangulos) = adapter.GetCurrentMesh();
        var referenciados = triangulos.SelectMany(t => new[] { t.V0, t.V1, t.V2 }).ToHashSet();
        var orfaos = vertices.Where(v => !referenciados.Contains(v.Id)).Select(v => v.Id).ToArray();

        Assert.True(orfaos.Length == 0,
            $"Vértices na coleção mestre sem triângulo na malha: [{string.Join(", ", orfaos)}]");
    }

    // -------------------------------------------------------------------------
    // D2 — Breaklines resolvidas por Id, não por posição
    // -------------------------------------------------------------------------

    [Fact]
    public void D2_IdsNaoContiguos_BreaklineResolvidaPorId()
    {
        var pontos = NuvemAleatoria(50, 2, idInicial: 1000);
        var adapter = new RichFeatureTinfourAdapter();

        var (_, triangulos) = adapter.GenerateBaseDelaunayMesh(pontos, [new Breakline(1000, 1001)], 0.001);

        Assert.True(ArestaExiste(triangulos, 1000, 1001), "A breakline (1000,1001) deve existir como aresta.");
    }

    [Fact]
    public void D2_IdsPermutados_BreaklineLigaOsVerticesCorretos()
    {
        var pontos = NuvemAleatoria(50, 2).Reverse().ToArray(); // Ids 49..0 — posição ≠ Id
        var adapter = new RichFeatureTinfourAdapter();

        var (_, triangulos) = adapter.GenerateBaseDelaunayMesh(pontos, [new Breakline(0, 1)], 0.001);

        Assert.True(ArestaExiste(triangulos, 0, 1), "A breakline (0,1) deve ligar os vértices de Id 0 e 1.");
    }

    // -------------------------------------------------------------------------
    // D3 — Breakline sem buracos (CDT pura)
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void D3_BreaklineEmNuvemDensa_MalhaSemBuracosEAretaUnica(int seed)
    {
        var pontos = NuvemAleatoria(400, seed);
        var oeste = pontos.MinBy(p => p.X);
        var leste = pontos.MaxBy(p => p.X);

        var semRestricao = new RichFeatureTinfourAdapter()
            .GenerateBaseDelaunayMesh(pontos, [], 0.001);
        var comRestricao = new RichFeatureTinfourAdapter()
            .GenerateBaseDelaunayMesh(pontos, [new Breakline(oeste.Id, leste.Id)], 0.001);

        // CDT sobre o mesmo conjunto de pontos: mesma contagem (Euler: T = 2n − 2 − h) e mesma área.
        Assert.Equal(semRestricao.Triangles.Length, comRestricao.Triangles.Length);
        Assert.Equal(
            AreaTotal(semRestricao.Vertices, semRestricao.Triangles),
            AreaTotal(comRestricao.Vertices, comRestricao.Triangles),
            precision: 6);
        Assert.True(ArestaExiste(comRestricao.Triangles, oeste.Id, leste.Id),
            "A breakline deve existir como aresta única entre os vértices de campo.");
    }

    // -------------------------------------------------------------------------
    // D4 — Validação de cruzamento também na edição interativa
    // -------------------------------------------------------------------------

    [Fact]
    public void D4_AddConstraint_QueCruzaBreaklineAtiva_LancaConflitoEMantemEstado()
    {
        var pontos = new TerrainVertex[]
        {
            new(0, 0, 100.0, 0), new(1, 0, 101.0, 1), new(1, 1, 102.0, 2),
            new(0, 1, 101.5, 3), new(0.5, 0.2, 100.5, 4),
        };
        var adapter = new RichFeatureTinfourAdapter();
        adapter.GenerateBaseDelaunayMesh(pontos, [new Breakline(0, 2)], 0.001);

        Assert.Throws<BreaklineConflictException>(() => adapter.AddConstraint(new Breakline(1, 3)));

        Assert.Single(adapter.GetActiveBreaklines());
        Assert.False(adapter.ExisteBreakline(new Breakline(1, 3)));
    }

    // -------------------------------------------------------------------------
    // D5 — Interpolação sobre a breakline
    // -------------------------------------------------------------------------

    [Fact]
    public void D5_Sibson_PontoSobreBreakline_RetornaCotaDoTalvegue()
    {
        var (pontos, breaklines) = ValeComTalvegue();
        var adapter = new RichFeatureTinfourAdapter();
        adapter.GenerateBaseDelaunayMesh(pontos, breaklines, 0.001);

        for (double y = 5.0; y < 95.0; y += 3.0)
        {
            double z = adapter.InterpolateExactElevationUsingSibson(50.0, y);
            Assert.Equal(0.0, z, precision: 6);
        }
    }

    [Fact]
    public void D5_Raster_ColunaSobreBreakline_SemNaN()
    {
        var (pontos, breaklines) = ValeComTalvegue();
        var adapter = new RichFeatureTinfourAdapter();
        adapter.GenerateBaseDelaunayMesh(pontos, breaklines, 0.001);

        // passo de 1 m em X a partir de 10: a coluna 40 cai exatamente em x = 50 (talvegue)
        var raster = adapter.RasterizarGridParalelo(10.0, 10.0, 90.0, 90.0, colunas: 81, linhas: 41);

        int nan = 0;
        for (int r = 0; r < raster.GetLength(0); r++)
            for (int c = 0; c < raster.GetLength(1); c++)
                if (double.IsNaN(raster[r, c])) nan++;

        Assert.Equal(0, nan);
    }
}
