using System;
using System.Linq;
using TopoGENTE.Domain.Exceptions;
using TopoGENTE.Domain.ValueObjects;
using TopoGENTE.Infrastructure.Adapters;
using Xunit;

namespace TopoGente.Test.MDT;

/// <summary>
/// Fase 6 do plano de correção do MDT — tolerâncias e precisão numérica.
///
///   - toleranceThreshold é a tolerância planimétrica de coincidência do domínio: pares de
///     vértices de Ids distintos mais próximos que ela são rejeitados com mensagem explícita,
///     em vez de fundidos em silêncio pelo Tinfour.
///   - O espaçamento nominal do Tinfour é derivado da nuvem e limitado para que a tolerância
///     de fusão do motor nunca exceda a do domínio.
///   - Coordenadas UTM (NBR 13133:2021, Anexo O) e de plano topográfico local (Anexo N) produzem
///     o mesmo MDT para a mesma geometria: a triangulação do Tinfour.NET 0.99.0-rc1 é exata com
///     magnitudes de ~7·10⁶ m, dispensando translação para origem local.
/// </summary>
public class ToleranciaCoordenadasMdtTests
{
    private const double E0 = 720_000.0, N0 = 7_700_000.0; // UTM fuso 23S (região de Viçosa-MG)

    private static TerrainVertex[] Nuvem(int n, double lado, int seed, double dx = 0, double dy = 0)
    {
        var rng = new Random(seed);
        return Enumerable.Range(0, n)
            .Select(i =>
            {
                double x = rng.NextDouble() * lado, y = rng.NextDouble() * lado;
                return new TerrainVertex(x + dx, y + dy, 650.0 + 0.02 * x + 0.01 * y, i);
            })
            .ToArray();
    }

    private static int[] VerticesSemTriangulo(TerrainVertex[] vertices, TerrainTriangle[] triangulos)
    {
        var usados = triangulos.SelectMany(t => new[] { t.V0, t.V1, t.V2 }).ToHashSet();
        return vertices.Where(v => !usados.Contains(v.Id)).Select(v => v.Id).ToArray();
    }

    // -------------------------------------------------------------------------
    // toleranceThreshold
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData(0.0)]
    [InlineData(-0.001)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void GenerateMesh_ToleranciaInvalida_LancaExcecaoDeDominio(double tolerancia)
    {
        var ex = Assert.Throws<TopoGenteDomainException>(() =>
            new RichFeatureTinfourAdapter().GenerateBaseDelaunayMesh(Nuvem(20, 100, 1), [], tolerancia));

        Assert.Contains("tolerância", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void GenerateMesh_VerticesAbaixoDaTolerancia_RejeitaIdentificandoOPar()
    {
        var pontos = Nuvem(50, 100, 2).Append(new TerrainVertex(50.0, 50.0, 651.0, 100))
                                       .Append(new TerrainVertex(50.0005, 50.0, 651.0, 101))
                                       .ToArray();

        var ex = Assert.Throws<TopoGenteDomainException>(() =>
            new RichFeatureTinfourAdapter().GenerateBaseDelaunayMesh(pontos, [], toleranceThreshold: 0.001));

        Assert.Contains("100", ex.Message);
        Assert.Contains("101", ex.Message);
        Assert.Contains("0,500 mm", ex.Message.Replace('.', ','));
    }

    [Fact]
    public void GenerateMesh_LevantamentoExtensoComParAcimaDaTolerancia_NenhumVerticeFundido()
    {
        // 10 km de lado com 100 pontos: espaçamento médio de 1 km. Sem o teto do espaçamento,
        // a tolerância de fusão do Tinfour seria 1 km × 10⁻⁵ = 1 cm e fundiria o par a 1,5 mm.
        var pontos = Nuvem(100, 10_000, 3, E0, N0)
            .Append(new TerrainVertex(E0 + 5_000.0, N0 + 5_000.0, 700.0, 500))
            .Append(new TerrainVertex(E0 + 5_000.0015, N0 + 5_000.0, 700.0, 501))
            .ToArray();

        var (vertices, triangulos) = new RichFeatureTinfourAdapter()
            .GenerateBaseDelaunayMesh(pontos, [], toleranceThreshold: 0.001);

        Assert.Empty(VerticesSemTriangulo(vertices, triangulos));
    }

    [Fact]
    public void InsertVertex_CoincidenteSemBreaklines_LancaExcecaoEMantemEstado()
    {
        var adapter = new RichFeatureTinfourAdapter();
        var pontos = Nuvem(50, 100, 4);
        adapter.GenerateBaseDelaunayMesh(pontos, [], toleranceThreshold: 0.001);
        var alvo = pontos[10];

        Assert.Throws<TopoGenteDomainException>(() =>
            adapter.InsertVertex(new TerrainVertex(alvo.X + 0.0002, alvo.Y, alvo.Z, 999)));

        var (vertices, triangulos) = adapter.GetCurrentMesh();
        Assert.DoesNotContain(vertices, v => v.Id == 999);
        Assert.Empty(VerticesSemTriangulo(vertices, triangulos));
    }

    [Fact]
    public void GenerateMesh_BreaklineAMenosDaToleranciaDeVerticeIntermediario_DominioRejeitaAntesDoMotor()
    {
        // Diagonal de grade com ruído de 0,1 mm: os nós intermediários ficam abaixo da tolerância
        // de 1 mm. Sem a tolerância do levantamento no validador, o Tinfour encaminharia a
        // restrição por esses nós em silêncio (medido: divide a restrição para d ≲ espaçamento × 10⁻⁵).
        var rng = new Random(6);
        var grade = Enumerable.Range(0, 100).Select(i =>
        {
            double x = (i % 10) * 5.0 + rng.NextDouble() * 1e-4, y = (i / 10) * 5.0 + rng.NextDouble() * 1e-4;
            return new TerrainVertex(x + E0, y + N0, 650.0, i);
        }).ToArray();

        var ex = Assert.Throws<BreaklineConflictException>(() =>
            new RichFeatureTinfourAdapter().GenerateBaseDelaunayMesh(grade, [new Breakline(0, 99)], 0.001));

        Assert.Contains("está sobre a breakline (0 → 99)", ex.Message);
    }

    // -------------------------------------------------------------------------
    // Precisão altimétrica: Z em float no Tinfour
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData(650.0)]
    [InlineData(2_800.0)] // ordem de grandeza do Pico da Bandeira
    public void Interpolacao_AltitudeElevada_SemQuantizacaoDoFloat(double cotaBase)
    {
        // O Tinfour guarda Z em float: sem a cota de referência do adaptador, a 2 800 m o erro
        // de quantização chega a ~10⁻⁴ m mesmo numa superfície plana (medido na 0.99.0-rc1).
        double Plano(double x, double y) => cotaBase + 0.05 * x - 0.03 * y;
        var rng = new Random(8);
        var pontos = Enumerable.Range(0, 400)
            .Select(i => { double x = rng.NextDouble() * 100, y = rng.NextDouble() * 100; return new TerrainVertex(x + E0, y + N0, Plano(x, y), i); })
            .ToArray();
        var adapter = new RichFeatureTinfourAdapter();
        adapter.GenerateBaseDelaunayMesh(pontos, [], 0.001);

        var q = new Random(9);
        for (int k = 0; k < 500; k++)
        {
            double x = 10 + q.NextDouble() * 80, y = 10 + q.NextDouble() * 80;
            Assert.InRange(adapter.InterpolateExactElevationUsingSibson(x + E0, y + N0) - Plano(x, y), -1e-6, 1e-6);
        }

        var raster = adapter.RasterizarGridParalelo(E0 + 10, N0 + 10, E0 + 90, N0 + 90, colunas: 9, linhas: 9);
        for (int r = 0; r < 9; r++)
            for (int c = 0; c < 9; c++)
                Assert.InRange(raster[r, c] - Plano(10 + c * 10.0, 10 + r * 10.0), -1e-6, 1e-6);
    }

    // -------------------------------------------------------------------------
    // UTM (Anexo O) × plano topográfico local (Anexo N)
    // -------------------------------------------------------------------------

    [Fact]
    public void Mdt_MesmaGeometriaEmUtmEEmSistemaLocal_ProduzMesmaMalhaECotas()
    {
        // Grade quase cocircular (ruído de 10⁻⁴ m): o caso mais sensível do predicado do circuncírculo.
        var rng = new Random(5);
        var local = Enumerable.Range(0, 400).Select(i =>
        {
            double x = (i % 20) * 5.0 + rng.NextDouble() * 1e-4, y = (i / 20) * 5.0 + rng.NextDouble() * 1e-4;
            return new TerrainVertex(x, y, 650.0 + 0.02 * x + 0.01 * y, i);
        }).ToArray();
        var utm = local.Select(v => v with { X = v.X + E0, Y = v.Y + N0 }).ToArray();
        // (0,0) → (95,5): direção (19,1) não passa perto de nenhum nó da grade (mínimo 5/√362 ≈ 0,26 m)
        var talvegue = new Breakline(0, 39);

        var malhaLocal = new RichFeatureTinfourAdapter();
        var malhaUtm = new RichFeatureTinfourAdapter();
        var (_, tLocal) = malhaLocal.GenerateBaseDelaunayMesh(local, [talvegue], 0.001);
        var (_, tUtm) = malhaUtm.GenerateBaseDelaunayMesh(utm, [talvegue], 0.001);

        Assert.Equal(tLocal.Length, tUtm.Length);

        for (double x = 7.3; x < 90; x += 11.1)
        {
            for (double y = 6.1; y < 90; y += 13.7)
            {
                double zLocal = malhaLocal.InterpolateExactElevationUsingSibson(x, y);
                double zUtm = malhaUtm.InterpolateExactElevationUsingSibson(x + E0, y + N0);
                Assert.Equal(zLocal, zUtm, precision: 6);
            }
        }
    }
}
