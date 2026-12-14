using System;
using System.Linq;
using FluentAssertions;
using TopoGente.Core.Entities;
using TopoGente.PresentationCore.Relatorio;
using Xunit;

namespace TopoGente.Test
{
    /// <summary>
    /// Capítulo 4 em quatro blocos (com referência, medido duas vezes, nome em pontos diferentes, pontos no mesmo lugar),
    /// topo enxuto, texto do erro linear diagnóstico e motivo do MDT não gerado.
    /// </summary>
    public class RelatorioConferenciasEMdtTests
    {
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
            cap4.Should().Contain("| 68 e 67              | 75 e 175     |     5.7 mm |    28.6 mm | mesma vertical (cotas diferentes)    |",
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
            texto.Should().Contain("sem nenhuma correção, o fechamento das coordenadas em 2.2 é 3.4");
        }

        [Fact]
        public void Tolerancias_LegendaDosSimbolos_ECriterioDe1cmDeclarado()
        {
            string texto = R113503();

            texto.Should().Contain("p = precisão nominal do instrumento; Ca = termo de centragem; n = número de ângulos medidos");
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
