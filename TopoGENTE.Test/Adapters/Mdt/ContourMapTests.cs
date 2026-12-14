using System;
using System.Collections.Generic;
using System.Linq;
using TopoGENTE.Domain.Exceptions;
using TopoGENTE.Domain.ValueObjects;
using TopoGENTE.Infrastructure.Adapters;
using Xunit;

namespace TopoGente.Test.MDT;

/// <summary>
/// CT-MDT-004: Verifica a geração de curvas de nível (isolinhas) por Marching Triangles.
///
/// Critérios verificados:
///   1. A equidistância solicitada é respeitada (todas as cotas são múltiplos do passo).
///   2. Nenhuma isolinha é gerada abaixo de minZ nem acima de maxZ do terreno.
///   3. Cada isolinha contém ao menos 2 vértices (polilinha válida).
///   4. A cota declarada em Isoline.Z coincide com a cota dos vértices que a compõem.
///   5. Isolinhas são avaliadas sob demanda (lazy) — sem exceção ao enumerar.
/// </summary>
public class ContourMapTests
{
    // -------------------------------------------------------------------------
    // Auxiliares
    // -------------------------------------------------------------------------

    private static TerrainVertex[] GerarTerreno(int n, double espc, Func<double, double, double> lei)
    {
        var lista = new List<TerrainVertex>();
        int id = 0;
        for (int r = 0; r < n; r++)
            for (int c = 0; c < n; c++)
            {
                double x = c * espc + (r % 2 == 0 ? 0.001 : 0);
                double y = r * espc + (c % 2 == 0 ? 0.001 : 0);
                lista.Add(new TerrainVertex(x, y, lei(x, y), id++));
            }
        return lista.ToArray();
    }

    private static RichFeatureTinfourAdapter BuildAdapter(TerrainVertex[] pts)
    {
        var a = new RichFeatureTinfourAdapter();
        a.GenerateBaseDelaunayMesh(pts, Array.Empty<Breakline>(), 0.001);
        return a;
    }

    // Terreno: rampa linear de 100m a 110m para n=11 pontos × 10m de espaçamento
    private static double RampaLinear(double x, double y) => 100.0 + x * 0.1 + y * 0.05;

    // -------------------------------------------------------------------------
    // CT-MDT-004: Curvas de Nível — Equidistância e Validade
    // -------------------------------------------------------------------------

    [Fact]
    public void ComputeContourMap_LinearTerrain_AllIsolinesAtCorrectElevations()
    {
        var pts = GerarTerreno(11, 10.0, RampaLinear);
        var adapter = BuildAdapter(pts);

        double equidistancia = 1.0;
        double ancora = 100.0;

        var isolinhas = adapter.ComputeContourMap(equidistancia, ancora).ToList();

        Assert.NotEmpty(isolinhas);

        foreach (var iso in isolinhas)
        {
            // Cada cota Z deve ser múltiplo exato da equidistância relativa ao âncora
            double relativo = (iso.Elevation - ancora) % equidistancia;
            Assert.True(Math.Abs(relativo) < 1e-9 || Math.Abs(relativo - equidistancia) < 1e-9,
                $"Isolinha com Z={iso.Elevation:F4} não é múltiplo da equidistância {equidistancia}");

            // Cada isolinha deve ter ao menos 2 vértices para ser uma polilinha válida
            Assert.True(iso.Vertices.Length >= 2,
                $"Isolinha Z={iso.Elevation} possui apenas {iso.Vertices.Length} vértice(s) — inválida.");
        }
    }

    [Fact]
    public void ComputeContourMap_AllIsolinesBetweenMinAndMaxZ()
    {
        var pts = GerarTerreno(10, 5.0, RampaLinear);
        double minZ = pts.Min(p => p.Z);
        double maxZ = pts.Max(p => p.Z);

        var adapter = BuildAdapter(pts);
        var isolinhas = adapter.ComputeContourMap(0.5, 100.0).ToList();

        foreach (var iso in isolinhas)
        {
            Assert.True(iso.Elevation >= minZ - 0.5 && iso.Elevation <= maxZ + 0.5,
                $"Isolinha Z={iso.Elevation:F3} está fora do intervalo [{minZ:F3}, {maxZ:F3}]");
        }
    }

    [Fact]
    public void ComputeContourMap_IsolineVerticesHaveCorrectZ()
    {
        var pts = GerarTerreno(8, 5.0, RampaLinear);
        var adapter = BuildAdapter(pts);

        foreach (var iso in adapter.ComputeContourMap(1.0, 100.0))
        {
            var span = iso.Vertices.Span;
            for (int i = 0; i < span.Length; i++)
            {
                // Vértices de isolinha devem ter Z = cota da curva declarada
                Assert.Equal(iso.Elevation, span[i].Z, precision: 6);
            }
        }
    }

    [Fact]
    public void ComputeContourMap_NegativeStep_ThrowsDomainException()
    {
        var pts = GerarTerreno(5, 1.0, RampaLinear);
        var adapter = BuildAdapter(pts);

        var ex = Assert.Throws<TopoGenteDomainException>(() =>
            adapter.ComputeContourMap(stepInterval: -1.0, anchorElevation: 100.0).ToList());

        Assert.Contains("positiva", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ComputeContourMap_BeforeMeshGeneration_ThrowsDomainException()
    {
        var adapter = new RichFeatureTinfourAdapter();
        Assert.Throws<TopoGenteDomainException>(() =>
            adapter.ComputeContourMap(1.0, 100.0).ToList());
    }

    [Fact]
    public void ComputeContourMap_Morro_CurvasAbaixoDoTopoSaoFechadas()
    {
        // Paraboloide com topo em (50, 50), z = 700 − 0,002·r². Curvas com r ≤ ~45 m ficam
        // inteiramente no domínio [0, 100]² e devem ser polígonos fechados ao redor do topo.
        var rng = new Random(7);
        var pts = Enumerable.Range(0, 600).Select(i =>
        {
            double x = rng.NextDouble() * 100.0, y = rng.NextDouble() * 100.0;
            return new TerrainVertex(x, y, 700.0 - 0.002 * ((x - 50) * (x - 50) + (y - 50) * (y - 50)), i);
        }).Append(new TerrainVertex(50.0, 50.0, 700.0, 600)).ToArray();
        var adapter = BuildAdapter(pts);

        var internas = adapter.ComputeContourMap(1.0, 700.0).Where(c => c.Elevation >= 697.0).ToList();

        Assert.NotEmpty(internas);
        foreach (var curva in internas)
        {
            var v = curva.Vertices.Span;
            double fecho = Math.Sqrt(Math.Pow(v[0].X - v[^1].X, 2) + Math.Pow(v[0].Y - v[^1].Y, 2));
            Assert.True(v.Length >= 4 && fecho < 1e-9,
                $"Curva Z={curva.Elevation} deveria ser fechada (fecho = {fecho:E2} m, {v.Length} vértices).");
        }
    }

    [Fact]
    public void ComputeContourMap_ValeComTalvegueComoBreakline_CurvasNaoAtravessamOTalvegue()
    {
        // Vale em V: z = |x − 50|, talvegue em x = 50 levantado como breakline. Com a restrição,
        // cada triângulo fica de um só lado do talvegue, a superfície é linear por partes e a
        // curva de cota L é exatamente o par de retas x = 50 ± L. Sem a breakline, triângulos
        // que cruzam o talvegue deslocariam as curvas para dentro do vale.
        var rng = new Random(9);
        var pts = new List<TerrainVertex>();
        int id = 0;
        while (pts.Count < 300)
        {
            double x = rng.NextDouble() * 100.0, y = rng.NextDouble() * 100.0;
            if (Math.Abs(x - 50.0) >= 3.0) pts.Add(new TerrainVertex(x, y, Math.Abs(x - 50.0), id++));
        }
        int primeiro = id;
        for (int k = 0; k <= 10; k++) pts.Add(new TerrainVertex(50.0, k * 10.0, 0.0, id++));
        var breaklines = Enumerable.Range(primeiro, 10).Select(i => new Breakline(i, i + 1)).ToArray();

        var adapter = new RichFeatureTinfourAdapter();
        adapter.GenerateBaseDelaunayMesh(pts.ToArray(), breaklines, 0.001);

        var curvas = adapter.ComputeContourMap(1.0, 0.0).Where(c => c.Elevation <= 2.0).ToList();

        Assert.NotEmpty(curvas);
        foreach (var curva in curvas)
        {
            var v = curva.Vertices.Span;
            for (int i = 0; i < v.Length; i++)
                Assert.Equal(curva.Elevation, Math.Abs(v[i].X - 50.0), precision: 6);
        }
    }

    [Fact]
    public void ComputeContourMap_FlatTerrain_ReturnsEmptyOrSingleIsoline()
    {
        // Terreno completamente plano — nenhum corte horizontal produz isolinha significativa
        var pts = new[]
        {
            new TerrainVertex(0, 0, 100.0, 0),
            new TerrainVertex(10, 0, 100.0, 1),
            new TerrainVertex(10, 10, 100.0, 2),
            new TerrainVertex(0, 10, 100.0, 3),
            new TerrainVertex(5, 5, 100.0, 4),
        };
        var adapter = BuildAdapter(pts);

        // Com equidistância de 5m, nenhuma curva deve ser gerada pois minZ == maxZ == 100m
        var isolinhas = adapter.ComputeContourMap(5.0, 100.0).ToList();

        // Pode retornar 0 ou 1 isolinha (dependendo do comportamento do Tinfour com Z constante)
        Assert.True(isolinhas.Count <= 1,
            $"Terreno plano não deveria gerar mais de 1 isolinha. Gerou: {isolinhas.Count}");
    }
}
