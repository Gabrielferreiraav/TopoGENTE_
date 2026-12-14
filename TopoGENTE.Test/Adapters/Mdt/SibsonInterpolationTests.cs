using System;
using System.Linq;
using TopoGENTE.Domain.Exceptions;
using TopoGENTE.Domain.ValueObjects;
using TopoGENTE.Infrastructure.Adapters;
using Xunit;

namespace TopoGente.Test.MDT;

/// <summary>
/// CT-MDT-003: Propriedades matemáticas da interpolação por Vizinhos Naturais (Sibson).
///
/// Fundamentação (não normativa — a NBR 13133:2021 não define PEC nem limite de interpolação de
/// MDT; o Padrão de Exatidão Cartográfica vem do Decreto 89.817/1984 e da ET-CQDG e avalia o
/// produto cartográfico contra pontos de controle, não o interpolador):
///
///   1. Precisão linear: as coordenadas de Sibson λᵢ satisfazem Σλᵢ = 1 e Σλᵢ·xᵢ = p, logo
///      funções lineares são reproduzidas exatamente em aritmética exata. O Tinfour.NET armazena
///      o Z em float; o adaptador subtrai uma cota de referência para que o float represente só
///      o relevo. Resta um ruído da ordem de 10⁻⁷ m, coberto por <see cref="RuidoNumerico"/> = 1 µm.
///   2. Limite de erro para a quádrica f(p) = a·|p − c|²: das mesmas identidades,
///        e(p) = Σλᵢ f(xᵢ) − f(p) = a·Σλᵢ·|xᵢ − p|²,
///      portanto 0 ≤ e(p) ≤ a·máx|xᵢ − p|². Todo vizinho natural xᵢ está no circuncírculo de um
///      triângulo de Delaunay que contém p, então |xᵢ − p| ≤ 2R e 0 ≤ e(p) ≤ 4·a·R²,
///      com R o maior raio circunscrito da malha.
/// </summary>
public class SibsonInterpolationTests
{
    private const double A = 0.002;           // curvatura da bacia (m⁻¹): 600 m no centro, ~610 m nos cantos
    private const double Cx = 50.0, Cy = 50.0;
    private const double RuidoNumerico = 1e-6; // m — ver fundamentação no cabeçalho

    private static double Bacia(double x, double y) => 600.0 + A * ((x - Cx) * (x - Cx) + (y - Cy) * (y - Cy));

    /// <summary>Grade 5 m perturbada (posição geral) sobre [0, 100]².</summary>
    private static TerrainVertex[] GradePerturbada(Func<double, double, double> lei, int seed)
    {
        var rng = new Random(seed);
        int id = 0;
        return Enumerable.Range(0, 21).SelectMany(r => Enumerable.Range(0, 21).Select(c =>
        {
            double x = c * 5.0 + (c is > 0 and < 20 ? (rng.NextDouble() - 0.5) : 0.0);
            double y = r * 5.0 + (r is > 0 and < 20 ? (rng.NextDouble() - 0.5) : 0.0);
            return new TerrainVertex(x, y, lei(x, y), id++);
        })).ToArray();
    }

    [Fact]
    public void Sibson_SuperficieQuadratica_ErroDentroDoLimiteTeorico()
    {
        var adapter = new RichFeatureTinfourAdapter();
        var (vertices, triangulos) = adapter.GenerateBaseDelaunayMesh(GradePerturbada(Bacia, 1), [], 0.001);
        double limite = 4.0 * A * Math.Pow(MalhaInvariantes.RaioCircunscritoMaximo(vertices, triangulos), 2);

        var rng = new Random(2);
        var erros = Enumerable.Range(0, 2000).Select(_ =>
        {
            double x = 1.0 + rng.NextDouble() * 98.0, y = 1.0 + rng.NextDouble() * 98.0;
            return adapter.InterpolateExactElevationUsingSibson(x, y) - Bacia(x, y);
        }).ToArray();

        Assert.All(erros, e => Assert.InRange(e, -RuidoNumerico, limite + RuidoNumerico));

        // Controle: a superfície não é linear, então o erro não pode ser trivialmente nulo.
        Assert.True(erros.Count(e => e > 1e-6) > erros.Length / 2,
            "Na bacia quadrática o interpolador deveria superestimar a cota na maioria dos pontos.");
    }

    [Fact]
    public void Sibson_SuperficieLinear_ReproduzidaDentroDoRuidoNumerico()
    {
        static double Plano(double x, double y) => 650.0 + 0.05 * x - 0.03 * y;
        var adapter = new RichFeatureTinfourAdapter();
        adapter.GenerateBaseDelaunayMesh(GradePerturbada(Plano, 3), [], 0.001);

        var rng = new Random(4);
        for (int k = 0; k < 500; k++)
        {
            double x = 1.0 + rng.NextDouble() * 98.0, y = 1.0 + rng.NextDouble() * 98.0;
            Assert.InRange(adapter.InterpolateExactElevationUsingSibson(x, y) - Plano(x, y), -RuidoNumerico, RuidoNumerico);
        }
    }

    [Fact]
    public void SibsonInterpolation_OnExactVertex_ReturnsVertexElevation()
    {
        var adapter = new RichFeatureTinfourAdapter();
        var pts = new[]
        {
            new TerrainVertex(0.0, 0.0, 100.00, 0),
            new TerrainVertex(5.0, 0.0, 105.00, 1),
            new TerrainVertex(5.0, 5.0, 107.50, 2),
            new TerrainVertex(0.0, 5.0, 102.50, 3),
            new TerrainVertex(2.5, 2.5, 103.75, 4), // centro
        };
        adapter.GenerateBaseDelaunayMesh(pts, Array.Empty<Breakline>(), 0.001);

        Assert.Equal(103.75, adapter.InterpolateExactElevationUsingSibson(2.5, 2.5), precision: 9);
    }

    [Fact]
    public void SibsonInterpolation_OutsideConvexHull_ThrowsDomainException()
    {
        var adapter = new RichFeatureTinfourAdapter();
        var pts = new[]
        {
            new TerrainVertex(0.0, 0.0, 100.0, 0),
            new TerrainVertex(1.0, 0.0, 101.0, 1),
            new TerrainVertex(0.5, 1.0, 100.5, 2),
        };
        adapter.GenerateBaseDelaunayMesh(pts, Array.Empty<Breakline>(), 0.001);

        var ex = Assert.Throws<TopoGenteDomainException>(() =>
            adapter.InterpolateExactElevationUsingSibson(10.0, 10.0));

        Assert.Contains("casco convexo", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SibsonInterpolation_BeforeMeshGeneration_ThrowsDomainException()
    {
        var adapter = new RichFeatureTinfourAdapter();
        Assert.Throws<TopoGenteDomainException>(() =>
            adapter.InterpolateExactElevationUsingSibson(0, 0));
    }
}
