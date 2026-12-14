using System;
using System.Collections.Generic;
using System.Linq;
using TopoGENTE.Domain.Exceptions;
using TopoGENTE.Domain.ValueObjects;
using TopoGENTE.Infrastructure.Adapters;
using TopoGente.Core.Services;
using Xunit;

namespace TopoGente.Test.MDT;

/// <summary>
/// Fases 4 e 5 do plano de correção do MDT.
///
/// Fase 4 — validação topológica de breaklines (SweepLineValidator + pós-condição do adaptador):
///   uma breakline só é representável como UMA aresta restrita se nada tocar o seu interior.
///   O Tinfour.NET 0.99.0-rc1 descarta ou subdivide restrições em silêncio nesses casos.
///
/// Fase 5 — interpolação: o NaturalNeighborInterpolator devolve NaN sobre arestas restritas e
///   sobre a borda do casco; o adaptador usa o plano do triângulo nesses pontos e só declara
///   "fora do casco" quando também a interpolação linear devolve NaN.
/// </summary>
public class BreaklineTopologiaTests
{
    // -------------------------------------------------------------------------
    // Fixtures
    // -------------------------------------------------------------------------

    private static Dictionary<int, TerrainVertex> Vertices(params TerrainVertex[] v) => v.ToDictionary(p => p.Id);

    private static BreaklineConflictException ConflitoEntre(
        Dictionary<int, TerrainVertex> vertices, params Breakline[] breaklines) =>
        Assert.Throws<BreaklineConflictException>(() =>
            SweepLineValidator.ValidarCruzamentos(vertices, breaklines));

    /// <summary>Quadrado 10×10 com plano z = 100 + x + 2y (Interpolação linear exata).</summary>
    private static TerrainVertex[] QuadradoPlano() =>
    [
        new(0, 0, 100, 0), new(10, 0, 110, 1), new(10, 10, 130, 2),
        new(0, 10, 120, 3), new(5, 5, 115, 4),
    ];

    // -------------------------------------------------------------------------
    // Fase 4 — Conflitos entre breaklines
    // -------------------------------------------------------------------------

    [Fact]
    public void JuncaoEmT_ExtremoSobreInteriorDeOutraBreakline_LancaConflito()
    {
        var v = Vertices(new(0, 0, 0, 0), new(2, 2, 0, 1), new(1, 1, 0, 2), new(2, 0, 0, 3));

        var ex = ConflitoEntre(v, new Breakline(0, 1), new Breakline(2, 3));

        Assert.Contains("Junção em T", ex.Message);
    }

    [Fact]
    public void SobreposicaoColinear_SemVerticeComum_LancaConflito()
    {
        var v = Vertices(new(0, 0, 0, 0), new(2, 0, 0, 1), new(1, 0, 0, 2), new(3, 0, 0, 3));

        var ex = ConflitoEntre(v, new Breakline(0, 1), new Breakline(2, 3));

        Assert.Contains("Sobreposição colinear", ex.Message);
    }

    [Fact]
    public void SobreposicaoColinear_ComVerticeComumNaMesmaDirecao_LancaConflito()
    {
        var v = Vertices(new(0, 0, 0, 0), new(2, 0, 0, 1), new(1, 0, 0, 2));

        var ex = ConflitoEntre(v, new Breakline(0, 1), new Breakline(0, 2));

        Assert.Contains("Sobreposição colinear", ex.Message);
    }

    [Fact]
    public void BreaklinesDuplicadasInvertidas_LancaConflito()
    {
        var v = Vertices(new(0, 0, 0, 0), new(2, 0, 0, 1));

        var ex = ConflitoEntre(v, new Breakline(0, 1), new Breakline(1, 0));

        Assert.Contains("duplicadas", ex.Message);
    }

    [Fact]
    public void Encadeamento_ColinearEmSentidosOpostosENaoColinear_NaoLancaConflito()
    {
        // Talvegue reto 0→1→2 e uma ramificação 1→3: encadeamentos legítimos.
        var v = Vertices(new(0, 0, 0, 0), new(1, 0, 0, 1), new(2, 0, 0, 2), new(1, 1, 0, 3));

        SweepLineValidator.ValidarCruzamentos(v, [new(0, 1), new(1, 2), new(1, 3)]);
    }

    [Fact]
    public void CoordenadasUtm_CruzamentoDetectado_ParalelasAUmMilimetroAceitas()
    {
        const double e0 = 720_000.0, n0 = 7_700_000.0;
        var v = Vertices(
            new(e0, n0, 0, 0), new(e0 + 100, n0 + 100, 0, 1),
            new(e0 + 100, n0, 0, 2), new(e0, n0 + 100, 0, 3),
            new(e0, n0 + 0.001, 0, 4), new(e0 + 100, n0 + 100.001, 0, 5));

        ConflitoEntre(v, new Breakline(0, 1), new Breakline(2, 3));
        SweepLineValidator.ValidarCruzamentos(v, [new(0, 1), new(4, 5)]); // 1 mm ao lado: válida
    }

    [Fact]
    public void ValidarCruzamentos_BreaklineComIdInexistente_LancaInvalidBreakline()
    {
        var v = Vertices(new(0, 0, 0, 0), new(1, 0, 0, 1), new(0, 1, 0, 2));

        Assert.Throws<InvalidBreaklineException>(() =>
            SweepLineValidator.ValidarCruzamentos(v, [new(0, 1), new(2, 77)]));
    }

    // -------------------------------------------------------------------------
    // Fase 4 — Vértice de campo sobre breakline
    // -------------------------------------------------------------------------

    [Fact]
    public void GenerateMesh_VerticeSobreInteriorDaBreakline_LancaConflitoIdentificandoOVertice()
    {
        var pontos = QuadradoPlano(); // vértice 4 (5,5) está sobre a diagonal 0→2

        var ex = Assert.Throws<BreaklineConflictException>(() =>
            new RichFeatureTinfourAdapter().GenerateBaseDelaunayMesh(pontos, [new Breakline(0, 2)], 0.001));

        Assert.Contains("vértice 4", ex.Message);
    }

    [Fact]
    public void GenerateMesh_VerticeAbaixoDaToleranciaDaBreakline_RejeitadoComoSobreEla()
    {
        // (5; 5,001) fica a 0,71 mm da diagonal 0→2: abaixo da tolerância de 1 mm do levantamento.
        var pontos = QuadradoPlano();
        pontos[4] = new TerrainVertex(5.0, 5.001, 115.0, 4);

        var ex = Assert.Throws<BreaklineConflictException>(() =>
            new RichFeatureTinfourAdapter().GenerateBaseDelaunayMesh(pontos, [new Breakline(0, 2)], 0.001));

        Assert.Contains("vértice 4", ex.Message);
    }

    [Fact]
    public void GenerateMesh_VerticeAcimaDaToleranciaDaBreakline_AceitoEArestaPreservada()
    {
        // (5; 5,003) fica a 2,1 mm da diagonal 0→2: acima da tolerância de 1 mm.
        var pontos = QuadradoPlano();
        pontos[4] = new TerrainVertex(5.0, 5.003, 115.0, 4);

        var (_, triangulos) = new RichFeatureTinfourAdapter()
            .GenerateBaseDelaunayMesh(pontos, [new Breakline(0, 2)], 0.001);

        Assert.Contains(triangulos, t =>
            new[] { t.V0, t.V1, t.V2 }.Contains(0) && new[] { t.V0, t.V1, t.V2 }.Contains(2));
    }

    [Fact]
    public void AddConstraint_PassandoSobreVertice_LancaConflitoEMantemEstado()
    {
        var adapter = new RichFeatureTinfourAdapter();
        var (_, antes) = adapter.GenerateBaseDelaunayMesh(QuadradoPlano(), [], 0.001);

        Assert.Throws<BreaklineConflictException>(() => adapter.AddConstraint(new Breakline(1, 3)));

        Assert.Empty(adapter.GetActiveBreaklines());
        Assert.Equal(antes.Length, adapter.GetCurrentMesh().Triangles.Length);
    }

    // -------------------------------------------------------------------------
    // Fase 5 — Interpolação na borda e fora do casco
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData(5.0, 0.0)]   // borda sul
    [InlineData(10.0, 5.0)]  // borda leste
    [InlineData(2.5, 10.0)]  // borda norte
    public void Sibson_PontoSobreBordaDoCasco_RetornaCotaDoPlano(double x, double y)
    {
        var adapter = new RichFeatureTinfourAdapter();
        adapter.GenerateBaseDelaunayMesh(QuadradoPlano(), [], 0.001);

        double z = adapter.InterpolateExactElevationUsingSibson(x, y);

        Assert.Equal(100.0 + x + 2.0 * y, z, precision: 9);
    }

    [Fact]
    public void Sibson_PontoForaDoCasco_ContinuaLancandoExcecao()
    {
        var adapter = new RichFeatureTinfourAdapter();
        adapter.GenerateBaseDelaunayMesh(QuadradoPlano(), [], 0.001);

        var ex = Assert.Throws<TopoGenteDomainException>(() =>
            adapter.InterpolateExactElevationUsingSibson(20.0, 20.0));

        Assert.Contains("casco convexo", ex.Message);
    }

    [Fact]
    public void Raster_CelulasForaDoCasco_PermanecemNaN_CelulasNaBordaTemCota()
    {
        var adapter = new RichFeatureTinfourAdapter();
        adapter.GenerateBaseDelaunayMesh(QuadradoPlano(), [], 0.001);

        // passo de 5: x,y ∈ {0, 5, 10, 15}; a última coluna e a última linha estão fora do casco
        var raster = adapter.RasterizarGridParalelo(0, 0, 15, 15, colunas: 4, linhas: 4);

        for (int r = 0; r < 4; r++)
        {
            for (int c = 0; c < 4; c++)
            {
                double x = c * 5.0, y = r * 5.0;
                if (r == 3 || c == 3)
                    Assert.True(double.IsNaN(raster[r, c]), $"Célula ({x}, {y}) fora do casco deveria ser NaN.");
                else
                    Assert.Equal(100.0 + x + 2.0 * y, raster[r, c], precision: 9);
            }
        }
    }
}
