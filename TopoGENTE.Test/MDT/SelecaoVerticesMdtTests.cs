using System;
using System.Linq;
using TopoGente.Core.Entities;
using TopoGente.Core.Services;
using TopoGENTE.Domain.Exceptions;
using TopoGENTE.Infrastructure.Adapters;
using Xunit;

namespace TopoGente.Test.MDT;

/// <summary>
/// Seleção dos vértices do MDT a partir dos pontos calculados: a reocupação da estação de
/// fechamento de uma poligonal fechada é descartada; qualquer outra coincidência chega ao
/// triangulador e é rejeitada com mensagem explícita.
/// </summary>
public class SelecaoVerticesMdtTests
{
    private static PontoCoordenada P(string nome, double x, double y, double z) => new() { Nome = nome, X = x, Y = y, Z = z };

    private static PontoCoordenada[] QuadradoFechadoComIrradiacao() =>
    [
        P("E1", 720_000, 7_700_000, 100), P("P1", 720_100, 7_700_000, 100),
        P("P2", 720_100, 7_700_100, 100), P("P3", 720_000, 7_700_100, 100),
        P("E1", 720_000, 7_700_000, 100), // reocupação no fechamento
        P("1", 720_012.247, 7_700_012.247, 110),
    ];

    [Fact]
    public void PoligonalFechada_DescartaReocupacaoEPreservaIdsComoIndices()
    {
        var (vertices, descartados) = SelecaoVerticesMdt.Selecionar(QuadradoFechadoComIrradiacao(), 0.001);

        Assert.Equal([4], descartados);
        Assert.Equal([0, 1, 2, 3, 5], vertices.Select(v => v.Id));
        Assert.Equal(110.0, vertices.Single(v => v.Id == 5).Z);
    }

    [Fact]
    public void PoligonalFechada_SelecionadaGeraMdtComTodosOsPontosFisicos()
    {
        var (vertices, _) = SelecaoVerticesMdt.Selecionar(QuadradoFechadoComIrradiacao(), 0.001);

        var (malha, triangulos) = new RichFeatureTinfourAdapter().GenerateBaseDelaunayMesh(vertices, [], 0.001);

        Assert.Equal(5, malha.Length);
        Assert.Equal(4, triangulos.Length); // Euler: 2·5 − 2 − 4
    }

    [Fact]
    public void ReocupacaoDentroDaTolerancia_Descartada()
    {
        var pontos = new[] { P("E1", 10, 10, 50), P("A", 20, 10, 50), P("B", 15, 20, 50), P("E1", 10.0004, 10, 50.0003) };

        var (vertices, descartados) = SelecaoVerticesMdt.Selecionar(pontos, 0.001);

        Assert.Equal([3], descartados);
        Assert.Equal(3, vertices.Length);
    }

    [Theory]
    [InlineData(10.002, 10.0, 50.0)]  // mesmo nome, posição planimétrica distinta
    [InlineData(10.0, 10.0, 50.01)]   // mesmo nome, cota distinta
    public void MesmoNomeForaDaTolerancia_MantidoParaOTrianguladorDecidir(double x, double y, double z)
    {
        var pontos = new[] { P("E1", 10, 10, 50), P("A", 20, 10, 50), P("B", 15, 20, 50), P("E1", x, y, z) };

        var (vertices, descartados) = SelecaoVerticesMdt.Selecionar(pontos, 0.001);

        Assert.Empty(descartados);
        Assert.Equal(4, vertices.Length);
    }

    [Fact]
    public void PontosCoincidentesComNomesDiferentes_NaoSaoFundidos_TrianguladorRejeita()
    {
        var pontos = new[] { P("E1", 10, 10, 50), P("A", 20, 10, 50), P("B", 15, 20, 50), P("POSTE", 10, 10, 50) };

        var (vertices, descartados) = SelecaoVerticesMdt.Selecionar(pontos, 0.001);

        Assert.Empty(descartados);
        var ex = Assert.Throws<TopoGenteDomainException>(() =>
            new RichFeatureTinfourAdapter().GenerateBaseDelaunayMesh(vertices, [], 0.001));
        Assert.Contains("0 e 3", ex.Message);
    }

    [Theory]
    [InlineData(-0.001)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void ToleranciaInvalida_Lanca(double tolerancia)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            SelecaoVerticesMdt.Selecionar(QuadradoFechadoComIrradiacao(), tolerancia));
    }
}
