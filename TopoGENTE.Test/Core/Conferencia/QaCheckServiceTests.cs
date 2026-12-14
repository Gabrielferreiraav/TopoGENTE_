using System;
using System.Collections.Generic;
using FluentAssertions;
using TopoGente.Core.Entities;
using TopoGente.Core.Entities.Pericia;
using TopoGente.Core.Services;
using TopoGente.Test.Builders;
using Xunit;

namespace TopoGente.Test
{
    public sealed class QaCheckServiceTests
    {
        [Fact]
        public void GerarRelatorioQaChecks_AoTrocarParaClasseIP_DeveRecalcularToleranciaAngularSemReaproveitarMemorialClasseIVP()
        {
            // Arrange: poligonal fechada com n = 4 estacoes (Classe IV-P Ta = 120", Classe I-P Ta = 12")
            // e erro angular de 18" (aprovado na IV-P, reprovado na I-P).
            var resultado = new ResultadoLevantamentoQaBuilder()
                .ComPoligonalFechada(estacoesDistintas: 4, perimetroMetros: 400.0)
                .ComErroAngularEmSegundos(18.0)
                .ComMemorialAjustamentoHistorico(
                    toleranciaAngularSegundos: 120.0,
                    angularAprovado: true,
                    tipo: TipoEstrategiaAjustamento.Bowditch)
                .Build();

            var qaService = new QaCheckService();
            var toleranciaClasseIP = ParametrosTolerancia.ClasseIP;

            // Act
            RelatorioQA relatorio = qaService.GerarRelatorioQaChecks(
                new List<Estacao>(),
                resultado,
                new Dictionary<string, PontoCoordenada>(),
                toleranciaClasseIP);

            // Assert: oraculo independente pré-calculado manualmente para n = 4 na Classe I-P (6" * sqrt(4) = 12")
            relatorio.ToleranciaAngularSegundos.Should().BeApproximately(12.0, 1e-4);
            relatorio.ToleranciaAngularAdmissivel.Should().BeApproximately(0.0033333333333333335, 1e-9);
            relatorio.AngularConforme.Should().BeFalse();

            // Salvaguarda de integridade: o memorial historico do ajustamento permanece inalterado
            resultado.Memorial.Ajustamento!.ToleranciaAngularSegundos.Should().BeApproximately(120.0, 1e-4);
            resultado.Memorial.Ajustamento.AngularAprovado.Should().BeTrue();
        }

        [Fact]
        public void GerarRelatorioQaChecks_AuditaAmarracaoRePartidaEHomologos()
        {
            var e1 = new Estacao { Nome = "E1", NumeroSessao = 1, AlturaInstrumento = 1.50 };
            e1.AdicionarVisada(new LeituraEstacaoTotal
            {
                EstacaoOcupada = "E1",
                PontoVisado = "E4",
                Tipo = TipoLeitura.Re,
                Purpose = "re",
                AnguloHorizontal = 0.0,
                AnguloVertical = 90.0,
                DistanciaInclinada = 100.025, // Divergência de 25 mm em relação a 100.000 m
                AlturaInstrumento = 1.50,
                AlturaPrisma = 1.50
            });
            e1.AdicionarVisada(new LeituraEstacaoTotal
            {
                EstacaoOcupada = "E1",
                PontoVisado = "H1",
                Tipo = TipoLeitura.Irradiacao,
                AnguloHorizontal = 90.0,
                AnguloVertical = 90.0,
                DistanciaInclinada = 50.0,
                AlturaInstrumento = 1.50,
                AlturaPrisma = 1.50
            });
            e1.AdicionarVisada(new LeituraEstacaoTotal
            {
                EstacaoOcupada = "E1",
                PontoVisado = "H1",
                Tipo = TipoLeitura.Irradiacao,
                AnguloHorizontal = 90.0,
                AnguloVertical = 90.0,
                DistanciaInclinada = 50.50, // Divergência de 0.50 m no homólogo H1
                AlturaInstrumento = 1.50,
                AlturaPrisma = 1.50
            });

            var poligonal = new List<PontoCoordenada>
            {
                new() { Nome = "E1", X = 1000, Y = 1000, Z = 100, AzimuteChegada = 0.0 }
            };

            var conhecidos = new Dictionary<string, PontoCoordenada>(StringComparer.OrdinalIgnoreCase)
            {
                ["E4"] = new() { Nome = "E4", X = 1000, Y = 1100, Z = 100 }
            };

            // A conferência compara os pontos calculados pelo motor (não recalcula irradiações).
            var visitor = new CalculoIrradiacaoVisitor(poligonal, conhecidos, azimuteInicial: 0.0);
            e1.Accept(visitor);

            var resultado = new ResultadoLevantamento
            {
                Poligonal = poligonal,
                Irradiacoes = visitor.IrradiacoesCalculadas
            };

            var rel = new QaCheckService().GerarRelatorioQaChecks(
                new List<Estacao> { e1 },
                resultado,
                conhecidos,
                ParametrosTolerancia.PoligonalPrincipalPP);

            // A conferência da ré compara DISTÂNCIAS (medida × calculada pelas coordenadas), não posições.
            rel.Checks.Should().Contain(c => c.Tipo == TipoConferenciaQa.ConferenciaRe && c.ExcedeuDeltaXY
                && c.DistanciaMedidaMetros.HasValue && c.DistanciaCalculadaMetros.HasValue
                && Math.Abs(Math.Abs(c.DistanciaMedidaMetros!.Value - c.DistanciaCalculadaMetros!.Value) - c.DeltaXY!.Value) < 1e-9);
            // 0,50 m passa do limite de nome repetido (0,10 m): são pontos diferentes, não falha de conferência.
            rel.Checks.Should().Contain(c => c.Tipo == TipoConferenciaQa.NomeRepetidoPontosDiferentes && c.TargetPoint == "H1" && !c.ExcedeuDeltaXY);
            rel.Checks.Should().NotContain(c => c.Mensagem.Contains("Homólogo") || c.Mensagem.Contains("Amarração") || c.Mensagem.Contains("dXY"),
                "as mensagens devem usar a linguagem de campo");
        }

        [Fact]
        public void FormatadorMemorialPericial_PoligonalFechadaReprovada_PreservaCenarioFechadaEExibeFormulas()
        {
            var ajustamento = new TopoGente.Core.Entities.Pericia.MemoriaAjustamentoDto
            {
                Tipo = TopoGente.Core.Entities.Pericia.TipoEstrategiaAjustamento.SemAjustamento,
                CenarioTopologico = TipoCenarioPoligonal.Fechada,
                DescricaoNormativa = "NBR 13133:2021 (Vigente)",
                FormulaAngularDescricao = "Ta = (3 * 5\" * √4) + 10\"",
                FormulaLinearDescricao = "TP = L / 12000 (Item 5.6.6)",
                AngularAprovado = false
            };

            string texto = new FormatadorMemorialPericialService().FormatarCapitulo3Ajustamento(ajustamento);

            // Fechada reprovada nunca pode ser descrita como aberta, mesmo sem a tolerância registrada.
            texto.Should().NotContain("aberta");
            texto.Should().Contain("Não compensada: o erro de fechamento angular ficou fora da tolerância.");
        }
    }
}
