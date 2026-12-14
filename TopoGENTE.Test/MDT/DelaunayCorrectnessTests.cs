using System;
using System.Linq;
using TopoGENTE.Domain.Exceptions;
using TopoGENTE.Domain.ValueObjects;
using TopoGENTE.Infrastructure.Adapters;
using Xunit;

namespace TopoGente.Test.MDT;

/// <summary>
/// CT-MDT-001: Verifica que a malha gerada é uma triangulação de Delaunay (Restrita, quando há
/// breaklines) completa do casco convexo.
///
/// Oráculos independentes do motor (<see cref="MalhaInvariantes"/>):
///   1. Critério do circuncírculo vazio — na CDT, relaxado para pontos não visíveis do triângulo
///      (a visibilidade é bloqueada por breaklines).
///   2. Relação de Euler: qualquer triangulação de n pontos com h no casco tem T = 2n − 2 − h.
///      A CDT pura (sem pontos de Steiner) não altera essa contagem.
///   3. A soma das áreas dos triângulos é igual à área do casco convexo (malha sem buracos
///      nem sobreposições).
///
/// As nuvens são aleatórias (posição geral): uma grade regular é cocircular e aceitaria quase
/// qualquer triangulação, tornando o critério do circuncírculo incapaz de falhar.
/// </summary>
public class DelaunayCorrectnessTests
{
    private const double E0 = 720_000.0, N0 = 7_700_000.0;

    private static TerrainVertex[] NuvemAleatoria(int n, int seed, double dx = 0, double dy = 0)
    {
        var rng = new Random(seed);
        return Enumerable.Range(0, n)
            .Select(i => new TerrainVertex(dx + rng.NextDouble() * 200.0, dy + rng.NextDouble() * 200.0,
                                           650.0 + rng.NextDouble() * 20.0, i))
            .ToArray();
    }

    [Theory]
    [InlineData(11, 0.0, 0.0)]
    [InlineData(12, 0.0, 0.0)]
    [InlineData(13, E0, N0)] // coordenadas UTM
    public void GenerateMesh_NuvemAleatoria_SatisfazCircuncirculoVazioEulerEArea(int seed, double dx, double dy)
    {
        var pontos = NuvemAleatoria(300, seed, dx, dy);

        var (vertices, triangulos) = new RichFeatureTinfourAdapter()
            .GenerateBaseDelaunayMesh(pontos, [], toleranceThreshold: 0.001);

        Assert.Equal(0, MalhaInvariantes.ViolacoesDelaunayRestrito(vertices, triangulos, []));
        Assert.Equal(MalhaInvariantes.TriangulosEsperadosPorEuler(vertices), triangulos.Length);
        Assert.Equal(
            MalhaInvariantes.AreaPoligono(MalhaInvariantes.CascoConvexo(vertices)),
            MalhaInvariantes.AreaTotal(vertices, triangulos),
            precision: 6);
    }

    [Theory]
    [InlineData(21)]
    [InlineData(22)]
    public void GenerateMesh_ComPolilinhaDeBreaklines_SatisfazDelaunayRestritoEulerEArea(int seed)
    {
        var pontos = NuvemAleatoria(300, seed);

        // Polilinha de 5 segmentos ligando vértices de campo ordenados de oeste para leste
        var cadeia = pontos.OrderBy(p => p.X).Where((_, i) => i % 60 == 0).Select(p => p.Id).ToArray();
        var breaklines = cadeia.Zip(cadeia.Skip(1), (a, b) => new Breakline(a, b)).ToArray();

        var (vertices, triangulos) = new RichFeatureTinfourAdapter()
            .GenerateBaseDelaunayMesh(pontos, breaklines, toleranceThreshold: 0.001);

        Assert.All(breaklines, b => Assert.True(
            MalhaInvariantes.ArestaExiste(triangulos, b.StartVertexId, b.EndVertexId),
            $"Breakline ({b.StartVertexId} → {b.EndVertexId}) ausente como aresta."));
        Assert.Equal(0, MalhaInvariantes.ViolacoesDelaunayRestrito(vertices, triangulos, breaklines));
        Assert.Equal(MalhaInvariantes.TriangulosEsperadosPorEuler(vertices), triangulos.Length);
        Assert.Equal(
            MalhaInvariantes.AreaPoligono(MalhaInvariantes.CascoConvexo(vertices)),
            MalhaInvariantes.AreaTotal(vertices, triangulos),
            precision: 6);
    }

    [Fact]
    public void GenerateMesh_ComBreaklines_ViolaDelaunayClassicoSoOndeAVisibilidadeEBloqueada()
    {
        // Controle do oráculo: com breaklines, a malha NÃO é Delaunay clássica em geral
        // (se fosse, o teste de CDT acima não distinguiria nada).
        var pontos = NuvemAleatoria(300, 21);
        var cadeia = pontos.OrderBy(p => p.X).Where((_, i) => i % 60 == 0).Select(p => p.Id).ToArray();
        var breaklines = cadeia.Zip(cadeia.Skip(1), (a, b) => new Breakline(a, b)).ToArray();

        var (vertices, triangulos) = new RichFeatureTinfourAdapter()
            .GenerateBaseDelaunayMesh(pontos, breaklines, toleranceThreshold: 0.001);

        Assert.True(MalhaInvariantes.ViolacoesDelaunayRestrito(vertices, triangulos, []) > 0,
            "Com breaklines longas numa nuvem densa, algum triângulo deveria violar o Delaunay clássico.");
    }

    [Fact]
    public void GenerateMesh_ReturnedVertexCount_MatchesInputCount()
    {
        var pontos = NuvemAleatoria(100, 31);

        var (vertices, _) = new RichFeatureTinfourAdapter()
            .GenerateBaseDelaunayMesh(pontos, [], toleranceThreshold: 0.001);

        // Todos os pontos físicos devem estar presentes (nenhum descartado silenciosamente)
        Assert.Equal(pontos.Select(p => p.Id).OrderBy(i => i), vertices.Select(v => v.Id));
    }

    [Fact]
    public void GenerateMesh_EmptyInput_ThrowsDomainException()
    {
        var ex = Assert.Throws<TopoGenteDomainException>(() =>
            new RichFeatureTinfourAdapter().GenerateBaseDelaunayMesh([], [], 0.001));

        Assert.Contains("vazia", ex.Message, StringComparison.OrdinalIgnoreCase);
    }
}
