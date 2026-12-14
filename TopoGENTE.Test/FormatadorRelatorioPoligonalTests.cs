using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FluentAssertions;
using TopoGente.Core.Entities;
using TopoGente.Core.Interfaces;
using TopoGente.Core.Services;
using TopoGente.Core.Strategies;
using TopoGente.Infrastructure.Adapters.Leitores;
using TopoGente.PresentationCore.Relatorio;
using TopoGente.Test.Builders;
using Xunit;

namespace TopoGente.Test
{
    /// <summary>
    /// Relatório da poligonal: o texto tem de dizer o que o motor decidiu e mostrar o que foi aplicado,
    /// em vocabulário de campo, sem dar ao leitor motivo para desconfiar de um resultado correto.
    /// </summary>
    public class FormatadorRelatorioPoligonalTests
    {
        private static readonly string[] Jargoes =
        {
            "LAUDO", "PERICIAL", "Homólogo", "dXY", "VETORIAL", "PARCIAL", "INSPEÇÃO", "Amarração", "Sessão", "CAPÍTULO", "Desnível Total"
        };

        // ------------------------------------------------------------ cadernetas reais

        [Fact]
        public void Caderneta113503_RelatorioAprovado_ComResultadoNoTopoEConferenciaDaReEmDistancias()
        {
            var (resultado, rel) = Processar("113503.FBK", "E1", "E4", usarCoordenadaRe: true);

            string texto = Formatar(resultado, rel, "113503.FBK");

            texto.Should().Contain("RESULTADO: APROVADO — poligonal compensada");
            texto.IndexOf("RESULTADO:", StringComparison.Ordinal).Should().BeLessThan(texto.IndexOf("1. ESTAÇÕES OCUPADAS", StringComparison.Ordinal),
                "o resultado vem antes do detalhe (revelação progressiva)");

            var re = rel.Checks.Single(c => c.Tipo == TipoConferenciaQa.ConferenciaRe);
            texto.Should().Contain($"distância medida ({re.DistanciaMedidaMetros!.Value:F3} m)".Replace(',', '.'));
            texto.Should().Contain($"calculada pelas coordenadas ({re.DistanciaCalculadaMetros!.Value:F3} m)".Replace(',', '.'));
            texto.Should().Contain("o azimute de partida e a orientação de toda a poligonal também estarão",
                "a consequência da coordenada da ré errada deve ser dita, de forma condicional");
            texto.Should().Contain("não muda o resultado acima", "a conferência fora não pode parecer reprovação");
            texto.Should().Contain("do projeto, não da NBR");

            foreach (var jargao in Jargoes)
            {
                texto.Should().NotContain(jargao);
            }
        }

        [Fact]
        public void Caderneta113503_ToleranciaIgualNaTabelaENasFormulas()
        {
            var (resultado, rel) = Processar("113503.FBK", "E1", "E4", usarCoordenadaRe: true);
            string texto = Formatar(resultado, rel, "113503.FBK");

            string tz = $"{rel.ToleranciaAltimetricaAdmissivel * 1000.0:F2} mm".Replace(',', '.');
            ContarOcorrencias(texto, tz).Should().BeGreaterThanOrEqualTo(2,
                "o mesmo número, com as mesmas casas, na tabela de erros e na fórmula substituída");
            texto.Should().Contain($"√{rel.NumeroEstacoesAngulares}", "a fórmula angular mostra o n usado");
        }

        [Fact]
        public void Caderneta113503_MemorialMostraACorrecaoDeCotaAplicada_ProporcionalADistancia()
        {
            var (resultado, rel) = Processar("113503.FBK", "E1", "E4", usarCoordenadaRe: true);
            var ajuste = resultado.Memorial!.Ajustamento!;
            var lances = resultado.Memorial!.Lances!.Lances;
            double perimetro = resultado.Memorial!.Lances!.PerimetroTotal;

            for (int i = 1; i < ajuste.RateioVertices.Count; i++)
            {
                var r = ajuste.RateioVertices[i];
                double esperado = -rel.ErroAltimetrico * r.DistanciaAcumulada / perimetro * 1000.0;
                r.CorrecaoZMilimetros.Should().BeApproximately(esperado, 1e-6, "NBR 13133:2021, 5.5.2.12: proporcional à distância");

                double aplicada = (r.CoordenadaZCompensada - lances[i - 1].CoordenadaZBruta) * 1000.0;
                r.CorrecaoZMilimetros.Should().BeApproximately(aplicada, 1e-6,
                    "o memorial deve mostrar exatamente a correção aplicada à cota");
            }
        }

        [Fact]
        public void Caderneta121377_ReprovadoNoAngular_LinearComoDiagnosticoEReprovacaoSemRepeticao()
        {
            var (resultado, rel) = Processar("121377.FBK", "E1", "E4", usarCoordenadaRe: false, azimutePartida: 340.0);

            string texto = Formatar(resultado, rel, "121377.FBK");

            texto.Should().Contain("RESULTADO: REPROVADO — erro de fechamento angular fora da tolerância; poligonal não compensada");
            texto.Should().Contain("só diagnóstico");
            texto.Should().Contain("calculado como se os ângulos tivessem sido corrigidos");
            texto.Should().NotContain("não houve correção angular", "o motor corrige os azimutes para medir o erro linear");
            texto.Should().Contain("sem nenhuma correção, o fechamento das coordenadas em 2.2 é 3.4", "ΔE 3,0 mm e ΔN 1,7 mm em 2.2");
            texto.Should().NotContain("MENSAGENS DO CÁLCULO\r\n  - Erro de fechamento angular")
                .And.NotContain("MENSAGENS DO CÁLCULO\n  - Erro de fechamento angular", "a reprovação já é o RESULTADO; repetir confunde");
            texto.Should().Contain("4.3 Mesmo nome em pontos diferentes", "nome repetido acima do limite do projeto são pontos diferentes");
            texto.Should().NotContain("41206.8 mm", "distâncias acima de 1 m vão em metros");
        }

        // ------------------------------------------------------------ resultado derivado do motor

        [Fact]
        public void Resultado_AltimetriaReprovada_DizQueAPlanimetriaFoiCompensada()
        {
            var rel = RelatorioBase();
            rel.AltimetricoConforme = false;

            string texto = new FormatadorRelatorioPoligonal().Formatar(new DadosRelatorioPoligonal { Relatorio = rel });

            texto.Should().Contain("RESULTADO: REPROVADO NA ALTIMETRIA — planimetria compensada; cotas não compensadas");
        }

        [Fact]
        public void Resultado_LinearReprovado_NaoCompensada()
        {
            var rel = RelatorioBase();
            rel.AprovadoRelativo = false;
            rel.ErroLinear = 0.020;

            string texto = new FormatadorRelatorioPoligonal().Formatar(new DadosRelatorioPoligonal { Relatorio = rel });

            texto.Should().Contain("RESULTADO: REPROVADO — erro de fechamento linear fora da tolerância; poligonal não compensada");
        }

        [Fact]
        public void Resultado_PoligonalAberta_SemVerificacaoESemTabelaDeErros()
        {
            string texto = new FormatadorRelatorioPoligonal().Formatar(new DadosRelatorioPoligonal
            {
                Relatorio = RelatorioBase(),
                Cenario = TipoCenarioPoligonal.AbertaOrientada
            });

            texto.Should().Contain("RESULTADO: SEM VERIFICAÇÃO — poligonal aberta");
            texto.Should().NotContain("ERROS DE FECHAMENTO").And.NotContain("TOLERÂNCIAS USADAS");
        }

        [Fact]
        public void Resultado_AprovadoSemConferencias_DizQueNaoHouveConferencia()
        {
            string texto = new FormatadorRelatorioPoligonal().Formatar(new DadosRelatorioPoligonal
            {
                Relatorio = RelatorioBase(),
                TotalTriangulosMdt = 0
            });

            texto.Should().Contain("RESULTADO: APROVADO");
            texto.Should().Contain("nenhuma conferência de ré, ponto de controle ou ponto visado duas vezes");
            texto.Should().Contain("MDT não gerado");
        }

        // ------------------------------------------------------------ regras do Core usadas pelo relatório

        [Fact]
        public void Enquadrada_CorrecaoLinearEhSoAParcelaBowditch_ProporcionalADistancia()
        {
            var entrada = new PoligonalTestBuilder()
                .ComoEnquadrada("E0", (0, 0, 0), "E4", (400, 0, 0), azimutePartida: 270.0)
                .ComAzimuteChegada(270.0)
                .ComEstacao("E0", hi: 0).VisandoVante("E1", anguloHz: 180, distanciaInclinada: 100, anguloVt: 90, hp: 0)
                .ComEstacao("E1", hi: 0).VisandoVante("E2", anguloHz: 180, distanciaInclinada: 100, anguloVt: 90, hp: 0)
                .ComEstacao("E2", hi: 0).VisandoVante("E3", anguloHz: 180, distanciaInclinada: 100, anguloVt: 90, hp: 0)
                .ComEstacao("E3", hi: 0).VisandoVante("E4", anguloHz: 180, distanciaInclinada: 100.01, anguloVt: 90, hp: 0)
                .BuildDto();

            var resultado = new CompensacaoEnquadradaStrategy().Compensar(entrada);

            resultado.AprovadoNorma.Should().BeTrue(resultado.AlertaReprovacao);
            var rateio = resultado.Memorial!.Ajustamento!.RateioVertices;
            var ultimo = rateio[^1];
            double total = Math.Sqrt(ultimo.CorrecaoEMilimetros * ultimo.CorrecaoEMilimetros + ultimo.CorrecaoNMilimetros * ultimo.CorrecaoNMilimetros);
            total.Should().BeApproximately(10.0, 0.5, "no último vértice a correção linear anula o erro de 10 mm");

            foreach (var r in rateio.Skip(1))
            {
                double fator = r.DistanciaAcumulada / ultimo.DistanciaAcumulada;
                r.CorrecaoEMilimetros.Should().BeApproximately(ultimo.CorrecaoEMilimetros * fator, 1e-6);
                r.CorrecaoNMilimetros.Should().BeApproximately(ultimo.CorrecaoNMilimetros * fator, 1e-6);
            }
        }

        [Fact]
        public void ConformidadeAngular_QaEEstrategiaUsamOMesmoCriterioNaFronteira()
        {
            var tol = ParametrosTolerancia.PoligonalPrincipalPP;
            double limite = tol.CalcularToleranciaAngularGraus(4);

            tol.AvaliarConformidadeAngular(limite, 4).Should().BeTrue();
            tol.AvaliarConformidadeAngular(limite + 1e-9, 4).Should().BeFalse(
                "a folga é só para ruído de ponto flutuante (1e-10°), não 1e-6° (0.0036\")");
            tol.AvaliarConformidadeAngular(-limite, 4).Should().BeTrue("o critério é sobre o módulo do erro");
        }

        // ------------------------------------------------------------ apoio

        private static RelatorioQA RelatorioBase() => new()
        {
            ToleranciasAplicadas = ParametrosTolerancia.PoligonalPrincipalPP,
            ErroAngular = 30.0 / 3600.0,
            ToleranciaAngularAdmissivel = 40.0 / 3600.0,
            ToleranciaAngularSegundos = 40.0,
            ErroLinear = 0.005,
            ToleranciaLinearAdmissivel = 0.008,
            ToleranciaLinearAbsolutaMetros = 0.008,
            PrecisaoLinearObtidaDenominador = 19000,
            ErroAltimetrico = 0.004,
            ToleranciaAltimetricaAdmissivel = 0.037,
            NumeroEstacoesAngulares = 4,
            PerimetroMetros = 96.0
        };

        private static string Formatar(ResultadoLevantamento resultado, RelatorioQA rel, string nome) =>
            new FormatadorRelatorioPoligonal().Formatar(new DadosRelatorioPoligonal
            {
                Relatorio = rel,
                NomeArquivo = nome,
                Cenario = resultado.TipoCenario,
                MensagensCalculo = resultado.AvisosNaoBloqueantes,
                TotalPontos = resultado.TodosOsPontos.Count,
                TotalTriangulosMdt = 0
            });

        private static int ContarOcorrencias(string texto, string trecho)
        {
            int n = 0, i = 0;
            while ((i = texto.IndexOf(trecho, i, StringComparison.Ordinal)) >= 0) { n++; i += trecho.Length; }
            return n;
        }

        internal static (ResultadoLevantamento, RelatorioQA) Processar(string arquivo, string partida, string re,
            bool usarCoordenadaRe, double azimutePartida = 0.0, ParametrosTolerancia? tolerancias = null)
        {
            var caderneta = new LeituraArquivoFactory().ProcessarArquivoComResultado(FormatoArquivoEntrada.Fbk, File.ReadAllLines(ResolverCaderneta(arquivo)));
            var organizador = new OrganizarCaminhamento();
            var estacoes = organizador.UnificarEstacoes(caderneta.Estacoes);
            var conhecidos = new Dictionary<string, PontoCoordenada>(caderneta.PontosConhecidosGlobais, StringComparer.OrdinalIgnoreCase);
            var p = conhecidos[partida];
            var r = conhecidos[re];
            var tol = tolerancias ?? ParametrosTolerancia.PoligonalPrincipalPP;
            var metadados = new MetadadosCenario
            {
                TipoCenario = TipoCenarioPoligonal.Fechada,
                PartidaX = p.X, PartidaY = p.Y, PartidaZ = p.Z,
                AzimutePartida = azimutePartida,
                NomeRe = re,
                UsarCoordenadaRe = usarCoordenadaRe,
                ReX = r.X, ReY = r.Y, ReZ = r.Z,
                SequenciaEstacoesSelecionadas = new List<string> { "E1", "P1", "P2", "E1" },
                Tolerancias = tol,
                SentinelasDescartadas = caderneta.SentinelasDescartadas
            };
            var resultado = new LevantamentoProcessor(new ClassificadorGrafo(), new CompensacaoStrategyFactory(), organizador)
                .Processar(new List<SequenciaPoligonal> { new() { Nome = "Principal", EhPrincipal = true, Metadados = metadados } }, estacoes, conhecidos);
            var rel = new QaCheckService().GerarRelatorioQaChecks(estacoes, resultado, conhecidos, tol);
            return (resultado, rel);
        }

        private static string ResolverCaderneta(string nome)
        {
            var dir = AppDomain.CurrentDomain.BaseDirectory;
            foreach (var c in new[] { Path.Combine(dir, "readme", nome), Path.Combine(dir, "..", "..", "..", "..", "readme", nome), Path.Combine(dir, "..", "..", "..", "readme", nome) })
            {
                var full = Path.GetFullPath(c);
                if (File.Exists(full)) return full;
            }
            throw new FileNotFoundException(nome);
        }
    }
}
