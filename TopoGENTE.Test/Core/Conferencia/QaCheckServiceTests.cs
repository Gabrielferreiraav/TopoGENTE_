using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using TopoGente.Core.Entities.Pericia;
using TopoGente.Core.Entities;
using TopoGente.Core.Services;
using TopoGente.Core.Strategies;
using TopoGente.Infrastructure.Adapters.Leitores;
using TopoGente.Test.Builders;
using Xunit;

namespace TopoGente.Test
{
    /// <summary>
    /// QaCheckService: tolerância angular (fonte única com a estratégia, vértices únicos, troca de classe)
    /// e auditoria da amarração da ré e dos pontos homólogos.
    /// </summary>
    public class QaCheckServiceTests
    {
        // ===================== origem: QaCheckServiceTests.cs =====================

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

        // ===================== origem: SaneamentoDivergenciasQaTests.cs =====================



        [Fact]
        public void PoligonalFechada_ComReocupacaoEstacaoInicial_DeveContarApenasVerticesUnicos()
        {
            // Arrange: Poligonal fechada E1 -> P1 -> P2 -> E1 (4 elementos na lista, mas apenas 3 vértices geométricos únicos)
            var poligonal = new List<PontoCoordenada>
            {
                new() { Nome = "E1", X = 722020.7120, Y = 7702635.7870, Z = 651.9340 },
                new() { Nome = "P1", X = 721993.7740, Y = 7702659.1897, Z = 651.7986 },
                new() { Nome = "P2", X = 721994.9347, Y = 7702674.4410, Z = 651.8883 },
                new() { Nome = "E1", X = 722020.7120, Y = 7702635.7870, Z = 651.9340 }
            };

            var tolerancias = new ParametrosTolerancia
            {
                CoeficienteAngularB = 15.0,
                TermoCentragemCa = 5.0
            };

            var resultado = new ResultadoLevantamento
            {
                Poligonal = poligonal,
                ErroAngular = 30.96 / 3600.0,
                Perimetro = 97.44
            };

            var qaService = new QaCheckService();

            // Act: Executar QA Checks sem memorial pré-existente
            var rel = qaService.GerarRelatorioQaChecks(new List<Estacao>(), resultado, new Dictionary<string, PontoCoordenada>(), tolerancias);

            // Assert: n deve ser 3 (e não 4), logo Ta = 15.0 * sqrt(3) + 5.0 = 30.9808"
            double taEsperadoSegundos = (15.0 * Math.Sqrt(3)) + 5.0;
            rel.ToleranciaAngularSegundos.Should().BeApproximately(taEsperadoSegundos, 1e-4,
                "a tolerância angular em segundos deve calcular n=3 vértices únicos conforme NBR 13.133");
            rel.ToleranciaAngularAdmissivel.Should().BeApproximately(taEsperadoSegundos / 3600.0, 1e-4,
                "a tolerância angular em graus deve corresponder analiticamente a Ta / 3600");
        }

        [Fact]
        public void QaCheckService_DeveUtilizarToleranciaAngularDaEstrategiaComoFonteUnicaDaVerdade()
        {
            // Arrange: ResultadoLevantamento com Memorial onde a estratégia calculou Ta = 30.9808" (n=3, b=15, Ca=5)
            double taEstrategiaSegundos = 30.9808;
            var resultado = new ResultadoLevantamento
            {
                Poligonal = new List<PontoCoordenada>
                {
                    new() { Nome = "E1", X = 100, Y = 100 },
                    new() { Nome = "P1", X = 200, Y = 200 },
                    new() { Nome = "P2", X = 150, Y = 300 },
                    new() { Nome = "E1", X = 100, Y = 100 }
                },
                ErroAngular = 0.005,
                Perimetro = 100.0,
                Memorial = new MemorialRastreabilidadePericial
                {
                    Ajustamento = new MemoriaAjustamentoDto
                    {
                        Tipo = TipoEstrategiaAjustamento.Bowditch,
                        ToleranciaAngularSegundos = taEstrategiaSegundos,
                        AngularAprovado = true
                    }
                }
            };

            var qaService = new QaCheckService();
            var tolerancias = new ParametrosTolerancia
            {
                CoeficienteAngularB = 15.0,
                TermoCentragemCa = 5.0
            };

            // Act
            var rel = qaService.GerarRelatorioQaChecks(new List<Estacao>(), resultado, new Dictionary<string, PontoCoordenada>(), tolerancias);

            // Assert: QaCheckService deve convergir com a estratégia quando avaliados sob os mesmos parâmetros normativos
            rel.ToleranciaAngularSegundos.Should().BeApproximately(taEstrategiaSegundos, 1e-4,
                "a tolerância angular em segundos deve refletir a fonte única da verdade proveniente da estratégia de ajustamento");
            rel.ToleranciaAngularAdmissivel.Should().BeApproximately(taEstrategiaSegundos / 3600.0, 1e-4,
                "a tolerância admissível em graus deve refletir Ta/3600 da estratégia de ajustamento");
            rel.AngularConforme.Should().BeTrue("a aprovação angular deve convergir com a avaliação da estratégia");
        }
    }
}
