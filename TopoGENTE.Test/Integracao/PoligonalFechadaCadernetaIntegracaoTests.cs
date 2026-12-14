using System;
using System.Collections.Generic;
using System.Linq;
using TopoGente.Core.Entities;
using TopoGente.Core.Services;
using TopoGente.Core.Strategies;
using TopoGente.Infrastructure.Adapters.Leitores;
using Xunit;

namespace TopoGente.Test
{
    /// <summary>
    /// Teste de integração (Pressman, 2011, pp. 415–416): leitura de caderneta FBK pelo
    /// <see cref="LeitorFbk"/> real, encaminhamento das estações obtidas ao <see cref="LevantamentoProcessor"/>
    /// real e julgamento sob o perfil PP da ABNT NBR 13.133:2021.
    ///
    /// A caderneta é sintética e pequena para que o resultado seja calculável à mão a partir das
    /// observações. Ela descreve o mesmo retângulo do teste de unidade
    /// <see cref="CompensacaoPoligonalFechadaPlanimetricaTests"/>, transladado para E1 = (E 1 000; N 5 000).
    /// </summary>
    public class PoligonalFechadaCadernetaIntegracaoTests
    {
        private const double MargemNumericaMetros = 1e-6;

        // Ângulos horizontais em leitura de limbo: ré zerada (0°) e vante a 90° em todas as estações,
        // zenital 90° e hi = hp = 1,500 m (desnível nulo). Distâncias: 100,02 / 200,03 / 100,00 / 200,00 m.
        private static readonly string[] CadernetaFbk =
        {
            "UNIT METER DECDEG",
            "NEZ \"E1\" 5000.000 1000.000 100.000",
            "PRISM 1.500",
            "STN \"E1\" 1.500",
            "BS \"P3\" 0.0000",
            "AD VA \"P1\" 90.0000 100.020 90.0000 \"V\"",
            "STN \"P1\" 1.500",
            "BS \"E1\" 0.0000",
            "AD VA \"P2\" 90.0000 200.030 90.0000 \"V\"",
            "STN \"P2\" 1.500",
            "BS \"P1\" 0.0000",
            "AD VA \"P3\" 90.0000 100.000 90.0000 \"V\"",
            "STN \"P3\" 1.500",
            "BS \"P2\" 0.0000",
            "AD VA \"E1\" 90.0000 200.000 90.0000 \"V\""
        };

        // Oráculo (cálculo manual a partir das observações):
        //   Az(E1→P3) = 0° (ré inicial)  → Az. dos lances: 90°, 0°, 270°, 180°.
        //   Fechamento angular: Σα = 4·90° = 360° = (4 − 2)·180° → e_α = 0".
        //   L = 600,05 m;  e_X = +0,02 m;  e_Y = +0,03 m;  e_L = √0,0013 = 0,036 055 513 m.
        //   T_L = 600,05 / 12 000 = 0,050 004 m → aprovado.
        //   P2 ajustado = P2 bruto + correção acumulada (ΣL = 300,05 m):
        //     E = 1 100,02 − 0,02·300,05/600,05 = 1 100,009 999 167 ;  N = 5 200,03 − 0,03·300,05/600,05 = 5 200,014 998 750
        private const double PerimetroEsperado = 600.05;
        private const double ErroXEsperado = 0.02;
        private const double ErroYEsperado = 0.03;
        private const double ErroLinearEsperado = 0.036055512754640;
        private const double P2EsteAjustado = 1100.009999166736;
        private const double P2NorteAjustado = 5200.014998750104;

        [Fact]
        public void ProcessarCadernetaFbk_PoligonalFechadaPP2021_ReproduzFechamentoECoordenadasCalculadosManualmente()
        {
            // Arrange — leitura real da caderneta
            var leitor = new LeitorFbk();
            var estacoes = leitor.Ler(CadernetaFbk, ConfiguracaoImportacao.PadraoFbk);
            var pontosConhecidos = new Dictionary<string, PontoCoordenada>(leitor.UltimosPontosConhecidos, StringComparer.OrdinalIgnoreCase);

            // Assert — dados relevantes extraídos da caderneta
            Assert.Equal(4, estacoes.Count);
            var e1Conhecido = pontosConhecidos["E1"];
            Assert.Equal(1000.000, e1Conhecido.X, 1e-9);
            Assert.Equal(5000.000, e1Conhecido.Y, 1e-9);
            Assert.Equal(100.000, e1Conhecido.Z, 1e-9);
            var vanteP1P2 = estacoes.Single(e => e.Nome == "P1").Leituras.Single(l => l.PontoVisado == "P2");
            Assert.Equal(200.030, vanteP1P2.DistanciaInclinada, 1e-9);
            Assert.Equal(90.0, vanteP1P2.AnguloHorizontal, 1e-9);
            Assert.Equal(90.0, vanteP1P2.AnguloVertical, 1e-9);

            var sequencia = new List<string> { "E1", "P1", "P2", "P3", "E1" };
            var seqs = new List<SequenciaPoligonal>
            {
                new()
                {
                    Nome = "Poligonal fechada sintética",
                    EhPrincipal = true,
                    Estacoes = sequencia,
                    Metadados = new MetadadosCenario
                    {
                        TipoCenario = TipoCenarioPoligonal.Fechada,
                        Tolerancias = ParametrosTolerancia.PoligonalPrincipalPP,
                        PartidaX = e1Conhecido.X,
                        PartidaY = e1Conhecido.Y,
                        PartidaZ = e1Conhecido.Z,
                        AzimutePartida = 0.0, // Az(E1→P3), ré inicial
                        NomeRe = "P3",
                        SequenciaEstacoesSelecionadas = sequencia
                    }
                }
            };

            var processor = new LevantamentoProcessor(new ClassificadorGrafo(), new CompensacaoStrategyFactory());

            // Act
            var resultado = processor.Processar(seqs, estacoes, pontosConhecidos);

            // Assert — perfil efetivamente aplicado
            Assert.Equal(EdicaoNorma13133Enum.Nbr13133_2021, resultado.Tolerancias.EdicaoNorma);
            Assert.Equal(PresetToleranciaEnum.PoligonalPrincipalPP, resultado.Tolerancias.Preset);

            // Assert — resultado numérico do processamento
            Assert.True(resultado.PoligonalFechada);
            Assert.Equal(0.0, resultado.ErroAngular, 1e-9);
            Assert.Equal(PerimetroEsperado, resultado.Perimetro, MargemNumericaMetros);
            Assert.Equal(ErroXEsperado, resultado.ErroFechamentoX, MargemNumericaMetros);
            Assert.Equal(ErroYEsperado, resultado.ErroFechamentoY, MargemNumericaMetros);
            Assert.Equal(ErroLinearEsperado, resultado.ErroLinear, MargemNumericaMetros);
            Assert.True(resultado.AprovadoNorma, string.Join("; ", resultado.Alertas));

            var p2 = resultado.Poligonal.Single(p => p.Nome == "P2");
            Assert.Equal(P2EsteAjustado, p2.X, MargemNumericaMetros);
            Assert.Equal(P2NorteAjustado, p2.Y, MargemNumericaMetros);

            var chegada = resultado.Poligonal[^1];
            Assert.Equal(e1Conhecido.X, chegada.X, MargemNumericaMetros);
            Assert.Equal(e1Conhecido.Y, chegada.Y, MargemNumericaMetros);
        }
    }
}
