using System;
using System.Linq;
using TopoGENTE.Domain.Exceptions;
using TopoGENTE.Domain.ValueObjects;
using TopoGENTE.Infrastructure.Adapters;
using TopoGente.Test.Builders;
using Xunit;

namespace TopoGente.Test.MDT;

/// <summary>
/// CT-MDT-002: Verifica que as Breaklines (linhas de quebra morfológicas) são preservadas como
/// arestas da triangulação resultante, mesmo onde o critério de Delaunay escolheria outra aresta.
///
/// CT-MDT-005: Verifica que breaklines que se cruzam (em ponto não-vértice) disparam
/// BreaklineConflictException como falha-rápida (Fail-Fast).
/// </summary>
public class BreaklineConstraintTests
{
    private static TerrainVertex[] NuvemAleatoria(int n, int seed)
    {
        var rng = new Random(seed);
        return Enumerable.Range(0, n)
            .Select(i => new TerrainVertex(rng.NextDouble() * 100.0, rng.NextDouble() * 100.0, 100.0 + rng.NextDouble() * 10.0, i))
            .ToArray();
    }

    // -------------------------------------------------------------------------
    // CT-MDT-002: Breakline Preservada
    // -------------------------------------------------------------------------

    [Fact]
    public void GenerateMesh_BreaklineQueDelaunayNaoEscolheria_EPreservadaComoAresta()
    {
        // Losango achatado: Delaunay escolhe a diagonal curta (1–3); a breakline impõe a longa (0–2).
        var pontos = new TerrainVertex[]
        {
            new(0, 0, 100, 0), new(5, -1, 101, 1), new(10, 0, 102, 2), new(5, 1, 101, 3),
        };

        var (_, semRestricao) = new RichFeatureTinfourAdapter().GenerateBaseDelaunayMesh(pontos, [], 0.001);
        var (_, comRestricao) = new RichFeatureTinfourAdapter().GenerateBaseDelaunayMesh(pontos, [new Breakline(0, 2)], 0.001);

        Assert.True(MalhaInvariantes.ArestaExiste(semRestricao, 1, 3), "Controle: sem restrição, Delaunay usa a diagonal 1–3.");
        Assert.True(MalhaInvariantes.ArestaExiste(comRestricao, 0, 2), "A breakline 0–2 deve ser aresta.");
        Assert.False(MalhaInvariantes.ArestaExiste(comRestricao, 1, 3), "A diagonal 1–3 cruzaria a breakline.");
    }

    [Theory]
    [InlineData(41)]
    [InlineData(42)]
    public void GenerateMesh_PolilinhaEmNuvemDensa_TodosOsSegmentosSaoArestas(int seed)
    {
        var pontos = NuvemAleatoria(500, seed);
        var cadeia = pontos.OrderBy(p => p.Y).Where((_, i) => i % 100 == 0).Select(p => p.Id).ToArray();
        var breaklines = cadeia.Zip(cadeia.Skip(1), (a, b) => new Breakline(a, b)).ToArray();

        var (_, triangulos) = new RichFeatureTinfourAdapter().GenerateBaseDelaunayMesh(pontos, breaklines, 0.001);

        Assert.All(breaklines, b => Assert.True(
            MalhaInvariantes.ArestaExiste(triangulos, b.StartVertexId, b.EndVertexId),
            $"Breakline ({b.StartVertexId} → {b.EndVertexId}) ausente como aresta."));
    }

    [Fact]
    public void GenerateMesh_QuadradoComCentroSemBreaklines_QuatroTriangulos()
    {
        var pontos = new TerrenoTestBuilder().ComQuadradoUnitario().BuildVertices();

        var (_, triangulos) = new RichFeatureTinfourAdapter().GenerateBaseDelaunayMesh(pontos, [], 0.001);

        // Euler: n = 5, h = 4 → T = 2·5 − 2 − 4 = 4
        Assert.Equal(4, triangulos.Length);
    }

    // -------------------------------------------------------------------------
    // CT-MDT-005: Breaklines Cruzadas → BreaklineConflictException
    // -------------------------------------------------------------------------

    [Fact]
    public void GenerateMesh_CrossingBreaklines_ThrowsBreaklineConflictException()
    {
        // Diagonais 0→2 e 1→3 do quadrado unitário cruzam em (0,5; 0,5), que não é vértice.
        var quatroCantos = new TerrenoTestBuilder().ComQuadradoUnitario().BuildVertices().Take(4).ToArray();

        var ex = Assert.Throws<BreaklineConflictException>(() =>
            new RichFeatureTinfourAdapter().GenerateBaseDelaunayMesh(
                quatroCantos, [new Breakline(0, 2), new Breakline(1, 3)], toleranceThreshold: 0.001));

        Assert.Contains("intercepta", ex.Message);
    }

    [Fact]
    public void Breakline_SameStartAndEnd_ThrowsInvalidBreaklineException()
    {
        // Validação do Value Object no Core (antes mesmo de chegar ao adaptador)
        Assert.Throws<InvalidBreaklineException>(() => new Breakline(3, 3));
    }
}
