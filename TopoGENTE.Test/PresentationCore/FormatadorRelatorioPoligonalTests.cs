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
    /// Relatório da poligonal (FormatadorRelatorioPoligonal): topo, tolerâncias, fechamentos, memorial,
    /// conferências em 4 blocos (cap. 4) e MDT (cap. 5), com as cadernetas 113503 e 121377 e casos sintéticos.
    /// </summary>
    public class FormatadorRelatorioPoligonalTests
    {
        // ===================== origem: FormatadorRelatorioPoligonalTests.cs =====================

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
                r.CorrecaoZMilimetros.Should().BeApproximately(esperado, 1e-6, "proporcional à distância (5.5.2.12 por analogia)");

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
            // T2b (D9): 3,4 → 3,87 mm porque E1 → P1 passa a usar as três ocupações que o mediram (antes, só duas).
            texto.Should().Contain("sem nenhuma correção, o fechamento das coordenadas em 2.2 é 3.87 mm");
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

        // ------------------------------------------------------------ instrumento usado em campo (T14/D12)

        [Fact]
        public void Instrumento_NaoInformado_MostraPerfilNominalDaClasse()
        {
            string texto = new FormatadorRelatorioPoligonal().Formatar(new DadosRelatorioPoligonal { Relatorio = RelatorioBase() });

            texto.Should().Contain("INSTRUMENTO USADO EM CAMPO (desvios-padrão a priori, NBR 13133:2021 Anexo E)")
                .And.Contain("perfil nominal da classe 2 (instrumento não informado)")
                .And.Contain("Não altera as tolerâncias acima")
                .And.NotContain("ATENÇÃO: O instrumento informado");
        }

        [Fact]
        public void Instrumento_Classe3EmPoligonalPP_AvisaIncompatibilidade()
        {
            var rel = RelatorioBase();
            rel.ToleranciasAplicadas = ParametrosTolerancia.PoligonalPrincipalPP;

            string texto = new FormatadorRelatorioPoligonal().Formatar(new DadosRelatorioPoligonal
            {
                Relatorio = rel,
                PerfilInstrumento = PerfilInstrumento.ClasseNbr(3)
            });

            texto.Should().Contain("NBR 13133:2021 Tabela 2, classe 3 — direção 10\"")
                .And.Contain("ATENÇÃO: O instrumento informado (10\" na direção) é menos preciso que o exigido para esta poligonal (p = 5\"");
        }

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
            bool usarCoordenadaRe, double azimutePartida = 0.0, ParametrosTolerancia? tolerancias = null,
            IEnumerable<DecisaoExclusaoMedicao>? decisoes = null)
        {
            var caderneta = new LeituraArquivoFactory().ProcessarArquivoComResultado(FormatoArquivoEntrada.Fbk, File.ReadAllLines(CadernetasReais.Caminho(arquivo)));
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
                SentinelasDescartadas = caderneta.SentinelasDescartadas,
                DecisoesExclusao = decisoes?.ToList() ?? new List<DecisaoExclusaoMedicao>()
            };
            var resultado = new LevantamentoProcessor(new ClassificadorGrafo(), new CompensacaoStrategyFactory(), organizador)
                .Processar(new List<SequenciaPoligonal> { new() { Nome = "Principal", EhPrincipal = true, Metadados = metadados } }, estacoes, conhecidos);
            var rel = new QaCheckService().GerarRelatorioQaChecks(estacoes, resultado, conhecidos, tol);
            return (resultado, rel);
        }

        // ===================== origem: RelatorioConferenciasEMdtTests.cs =====================

        private static string Relatorio(string fbk, bool usarRe, double az, Func<DadosRelatorioPoligonal, DadosRelatorioPoligonal>? ajustar = null)
        {
            var (resultado, rel) = FormatadorRelatorioPoligonalTests.Processar(fbk, "E1", "E4", usarRe, az);
            var dados = new DadosRelatorioPoligonal
            {
                Relatorio = rel,
                NomeArquivo = fbk,
                Cenario = resultado.TipoCenario,
                TotalPontos = resultado.TodosOsPontos.Count
            };
            return new FormatadorRelatorioPoligonal().Formatar(ajustar?.Invoke(dados) ?? dados);
        }

        private static string R121377(Func<DadosRelatorioPoligonal, DadosRelatorioPoligonal>? a = null) => Relatorio("121377.FBK", false, 340.0, a);
        private static string R113503(Func<DadosRelatorioPoligonal, DadosRelatorioPoligonal>? a = null) => Relatorio("113503.FBK", true, 0.0, a);

        private static string Capitulo(string texto, string inicio, string? fim)
        {
            int a = texto.IndexOf(inicio, StringComparison.Ordinal);
            a.Should().BeGreaterThanOrEqualTo(0, $"o relatório deve ter '{inicio}'");
            int b = fim == null ? texto.Length : texto.IndexOf(fim, a, StringComparison.Ordinal);
            return texto[a..(b < 0 ? texto.Length : b)];
        }

        [Fact]
        public void Caderneta121377_QuatroBlocosComColunasProprias()
        {
            string cap4 = Capitulo(R121377(), "4. CONFERÊNCIAS", "5. MODELO DO TERRENO");

            cap4.Should().Contain("4.1 Conferência com coordenada conhecida (ré e pontos de controle)")
                .And.Contain("| Ré (distância)     | E4         | E1       |     10.1 mm |   10 mm |     6.7 mm |   15 mm | ATENÇÃO: fora na posição   |");
            cap4.Should().Contain("| 86       | E1 / 95        | E1 / 96        |     49.0 mm |   10 mm |     1.1 mm |   15 mm | ATENÇÃO: fora na posição   |");
            cap4.Should().Contain("| 70       | P1 / 162       | P1 / 177       | 70 (2)       |             38.050 m |   431.9 mm |");
            cap4.Should().NotContain("41209.8", "distâncias acima de 1 m vão em metros");
            cap4.Should().Contain("| 73 (2) e 74 (2)      | 163 e 164    |     2.0 mm |     0.0 mm | mesmo ponto com dois nomes           |",
                "o aviso mostra os dois pontos do par, não só um");
            // T2b (D9): a recíproca de P1 sai do desnível E1 → P1 (provável altura de instrumento errada em P1), P1 e
            // suas irradiações sobem 18 mm, e a diferença de cota entre 68 e 67 passa de 28,6 para 46,7 mm.
            cap4.Should().Contain("| 68 e 67              | 75 e 175     |     7.2 mm |    46.7 mm | mesma vertical (cotas diferentes)    |",
                "cotas que diferem mais que a tolerância de cota são topo e pé de meio-fio, não o mesmo ponto");
        }

        [Fact]
        public void Caderneta121377_BlocosNaOrdemDaCaderneta()
        {
            string bloco43 = Capitulo(R121377(), "4.3 Mesmo nome", "4.4 Pontos");
            var nomes = new[] { "| 85 ", "| 111 ", "| 73 ", "| 74 ", "| 150 ", "| 67 ", "| 70 " }
                .Select(n => bloco43.IndexOf(n, StringComparison.Ordinal)).ToList();
            nomes.Should().OnlyContain(i => i > 0).And.BeInAscendingOrder("linhas 94, 122, 163, 164, 174, 176, 177");
        }

        [Fact]
        public void Caderneta113503_SoAparecemOsBlocosComLinhas()
        {
            string cap4 = Capitulo(R113503(), "4. CONFERÊNCIAS", "5. MODELO DO TERRENO");

            cap4.Should().Contain("4.1 Conferência com coordenada conhecida");
            cap4.Should().NotContain("4.2 Ponto").And.NotContain("4.3 Mesmo").And.NotContain("4.4 Pontos");
        }

        [Fact]
        public void Topo_DetalhaSoARe_EResumeOResto()
        {
            string topo = Capitulo(R121377(), "PARA CONFERIR", "TOLERÂNCIAS USADAS");

            topo.Should().Contain("conferência da ré E1 → E4");
            topo.Should().NotContain("o nome '74' foi usado", "os detalhes ficam no capítulo 4");
            topo.Should().Contain("Também no capítulo 4:")
                .And.Contain("- 2 ponto(s) medido(s) duas vezes com diferença fora da tolerância (4.2)")
                .And.Contain("- 7 nome(s) usado(s) em pontos diferentes, para renomear (4.3)")
                .And.Contain("- 6 par(es) de pontos de nomes diferentes a menos de 10 mm (4.4)");
        }

        [Fact]
        public void LinearDiagnostico_DizQueFoiCalculadoComOsAngulosCorrigidos_EMostraOFechamentoSemCorrecao()
        {
            string texto = R121377();

            texto.Should().NotContain("não houve correção angular");
            texto.Should().Contain("calculado como se os ângulos tivessem sido corrigidos");
            // 2.2: ΔE = 722020.7150 − 722020.7120 = 3.0 mm; ΔN = 7702635.7887 − 7702635.7870 = 1.7 mm → 3.4 mm
            texto.Should().Contain("sem nenhuma correção, o fechamento das coordenadas em 2.2 é 3.87 mm");
        }

        [Fact]
        public void Tolerancias_LegendaDosSimbolos_ECriterioDe1cmDeclarado()
        {
            string texto = R113503();

            texto.Should().Contain("p = precisão exigida para a classe da poligonal (5.6.6); Ca = termo de centragem; n = número de ângulos medidos");
            texto.Should().Contain("Pontos de nomes diferentes a menos de 10 mm (critério fixo do programa)");
        }

        [Fact]
        public void Fechamentos_ErroELimiteComAsMesmasCasas()
        {
            R113503().Should().Contain("Linear                    6.20 mm       8.12 mm");
        }

        [Fact]
        public void Capitulo1_NaoRepeteAClassificacao_EResumoNaoChamaDeRepetido()
        {
            string cap1 = Capitulo(R121377(), "1. ESTAÇÕES OCUPADAS", "2. CÁLCULO");

            cap1.Should().Contain("9 nome(s) usado(s) em mais de uma visada");
            cap1.Should().NotContain("Se é o mesmo ponto (só o 1º entra no MDT)", "a frase repetida 9 vezes foi removida");
        }

        // ------------------------------------------------------------ MDT

        [Fact]
        public void Mdt_PoligonalReprovadaNoAngular_DizOMotivo()
        {
            Capitulo(R121377(), "5. MODELO DO TERRENO", null)
                .Should().Contain("MDT não gerado: a poligonal não foi compensada (erro de fechamento angular fora da tolerância).")
                .And.Contain("Corrija a poligonal para gerar o MDT.");
        }

        [Fact]
        public void Mdt_ErroInterno_DizQueOCalculoDaPoligonalNaoFoiAfetado()
        {
            Capitulo(R113503(d => d with { FalhaMdt = new FalhaGeracaoMdt(true, "Index was outside the bounds of the array.") }), "5. MODELO", null)
                .Should().Contain("MDT não gerado: erro interno do programa ao triangular (Index was outside the bounds of the array.).")
                .And.Contain("Os cálculos da poligonal acima não foram afetados");
        }

        [Fact]
        public void Mdt_RegraDoTerreno_MostraAMensagemDoDominio()
        {
            Capitulo(R113503(d => d with { FalhaMdt = new FalhaGeracaoMdt(false, "Pontos 'A' e 'B' a 0.2 mm, abaixo da tolerância de coincidência.") }), "5. MODELO", null)
                .Should().Contain("MDT não gerado: Pontos 'A' e 'B' a 0.2 mm, abaixo da tolerância de coincidência.")
                .And.NotContain("erro interno");
        }

        [Fact]
        public void Mdt_EmGeracao_PedeParaExportarDeNovo()
        {
            Capitulo(R113503(d => d with { MdtEmGeracao = true }), "5. MODELO", null)
                .Should().Contain("o MDT ainda estava sendo gerado");
        }

        [Fact]
        public void Mdt_Gerado_DizQuantosPontosEntraramEQuaisFicaramFora()
        {
            string cap5 = Capitulo(R121377(d => d with
            {
                TotalTriangulosMdt = 300, TotalVerticesMdt = 164, MedidosDuasVezesForaDoMdt = 2, CoincidentesForaDoMdt = 1,
                CotaMinima = 651.275, CotaMaxima = 653.186
            }), "5. MODELO", null);

            cap5.Should().Contain("Pontos usados no MDT:                164")
                .And.Contain("Fora do MDT:                         2 medido(s) duas vezes (4.2); 1 coincidente(s) com outro ponto (ex.: reocupação da partida)")
                .And.Contain("Triângulos do MDT:                   300")
                .And.Contain("Menor cota (do MDT):")
                .And.NotContain("MDT não gerado");
        }
    }
}
