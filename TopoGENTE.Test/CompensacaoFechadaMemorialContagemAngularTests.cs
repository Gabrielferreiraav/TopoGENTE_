using System;
using System.Collections.Generic;
using TopoGente.Core.Entities;
using TopoGente.Core.Entities.Pericia;
using TopoGente.Core.Strategies;
using Xunit;

namespace TopoGente.Test
{
    /// <summary>
    /// Regressão: no caminho aprovado e compensado da poligonal fechada, o memorial de ajustamento
    /// recebia a contagem de lances (leituras) em vez da contagem angular. Com a observação de fechamento
    /// na reocupação da partida (caso de 113503.FBK), a decisão usava n = 4 (Ta = 40,00") e o memorial
    /// registrava n = 3 (Ta = 35,98").
    /// </summary>
    public class CompensacaoFechadaMemorialContagemAngularTests
    {
        private const double Lado = 100.0;
        private const double ErroFechamentoSegundos = 10.0;

        [Fact]
        public void PoligonalFechadaAprovada_ComObservacaoDeFechamento_ResultadoEMemorialRegistramQuatroEstacoesETolerancia40()
        {
            var entrada = CriarTrianguloComObservacaoDeFechamento();
            var tol = ParametrosTolerancia.PoligonalPrincipalPP; // p = 5", Ca = 10" → Ta(4) = 3·5·√4 + 10 = 40"

            var resultado = new CompensacaoFechadaStrategy().Compensar(entrada);

            // Pré-condições: aprovada e compensada por Bowditch, com o erro angular construído.
            Assert.True(resultado.AprovadoNorma, resultado.AlertaReprovacao);
            Assert.Equal(ErroFechamentoSegundos, Math.Abs(resultado.ErroAngular) * 3600.0, 6);
            var ajuste = resultado.Memorial?.Ajustamento;
            Assert.NotNull(ajuste);
            Assert.Equal(TipoEstrategiaAjustamento.Bowditch, ajuste!.Tipo);
            Assert.NotEmpty(ajuste.RateioVertices);

            // Resultado usado no resumo (RelatorioQA / aba): 3 lances + observação de fechamento = 4.
            Assert.Equal(4, resultado.NumeroEstacoesAngulares);
            Assert.Equal(40.00, tol.CalcularToleranciaAngularSegundos(resultado.NumeroEstacoesAngulares), 2);

            // Memorial efetivamente gerado.
            Assert.Equal(4, ajuste.NumeroEstacoesAngulares);
            Assert.Equal(40.00, ajuste.ToleranciaAngularSegundos, 2);
            Assert.Contains("√4", ajuste.FormulaAngularDescricao);
            Assert.True(ajuste.AngularAprovado);
        }

        /// <summary>
        /// Triângulo equilátero E1 → P1 → P2 → E1 (lados de 100 m), três leituras de vante e a
        /// observação de fechamento em E1 (PossuiVisadaFechamentoExterna = true, sem contagem explícita:
        /// a estratégia deriva n = leituras + 1). Erro angular de fechamento = +10".
        /// Azimutes: E1→P1 = 90°, P1→P2 = 330°, P2→E1 = 210°; ré inicial E1→P2 = 30°.
        /// </summary>
        private static CompensacaoPoligonalInputDTO CriarTrianguloComObservacaoDeFechamento()
        {
            double h = Lado * Math.Sqrt(3.0) / 2.0;
            var e1 = new PontoCoordenada { Nome = "E1", X = 0.0, Y = 0.0, Z = 100.0, EhPontoPoligonal = true, AzimuteChegada = 30.0 };
            var p1 = new PontoCoordenada { Nome = "P1", X = Lado, Y = 0.0, Z = 100.0, EhPontoPoligonal = true, AzimuteChegada = 90.0 };
            var p2 = new PontoCoordenada { Nome = "P2", X = Lado / 2.0, Y = h, Z = 100.0, EhPontoPoligonal = true, AzimuteChegada = 330.0 };
            var e1Chegada = new PontoCoordenada { Nome = "E1", X = 0.0, Y = 0.0, Z = 100.0, EhPontoPoligonal = true, AzimuteChegada = 210.0 };

            return new CompensacaoPoligonalInputDTO
            {
                Metadados = new MetadadosCenario
                {
                    TipoCenario = TipoCenarioPoligonal.Fechada,
                    NomeRe = "P2",
                    Tolerancias = ParametrosTolerancia.PoligonalPrincipalPP
                },
                PontoPartida = e1,
                PontoChegada = e1,
                AzimuteInicial = 30.0,
                // Ré no retorno (210° + 180° = 30°) + ângulo de fechamento − azimute inicial = +10".
                AnguloFechamento = ErroFechamentoSegundos / 3600.0,
                PossuiVisadaFechamentoExterna = true,
                Leituras = new List<LeituraEstacaoTotal>
                {
                    CriarVante("E1", "P1"),
                    CriarVante("P1", "P2"),
                    CriarVante("P2", "E1")
                },
                PoligonalBruta = new List<PontoCoordenada> { e1, p1, p2, e1Chegada },
                Tolerancias = ParametrosTolerancia.PoligonalPrincipalPP
            };
        }

        private static LeituraEstacaoTotal CriarVante(string estacao, string visado) => new()
        {
            EstacaoOcupada = estacao,
            PontoVisado = visado,
            AnguloHorizontal = 60.0,
            AnguloVertical = 90.0,
            DistanciaInclinada = Lado,
            AlturaInstrumento = 1.50,
            AlturaPrisma = 1.50,
            Tipo = TipoLeitura.Poligonal,
            Purpose = "vante"
        };
    }
}
