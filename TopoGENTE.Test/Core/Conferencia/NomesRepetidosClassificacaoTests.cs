using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using TopoGente.Core.Entities;
using TopoGente.Core.Services;
using TopoGente.PresentationCore.Relatorio;
using Xunit;

namespace TopoGente.Test
{
    /// <summary>
    /// Regra única de nomes repetidos: até o limite do projeto é o mesmo ponto medido de novo (só o 1º entra no MDT);
    /// acima, são pontos diferentes com o mesmo nome (os dois entram e o 2º aparece como "nome (2)").
    /// </summary>
    public class NomesRepetidosClassificacaoTests
    {
        private static PontoCoordenada P(string nome, double x, double y, double z = 100.0, string? purpose = null) => new()
        {
            Nome = nome,
            X = x,
            Y = y,
            Z = z,
            LeituraOrigem = new LeituraEstacaoTotal { EstacaoOcupada = "E1", PontoVisado = nome, Tipo = TipoLeitura.Irradiacao, Purpose = purpose }
        };

        [Fact]
        public void AteOLimite_MesmoPonto_AcimaPontoDiferente()
        {
            var pontos = new List<PontoCoordenada>
            {
                P("86", 0, 0), P("86", 0.049, 0),   // 4,9 cm
                P("85", 10, 0), P("85", 10.611, 0)  // 0,61 m
            };

            var c = ClassificadorNomesRepetidos.Classificar(pontos, 0.10);

            c.Ocorrencias.Single(o => o.Nome == "86").Tipo.Should().Be(TipoNomeRepetido.MesmoPontoMedidoDeNovo);
            c.Ocorrencias.Single(o => o.Nome == "85").Tipo.Should().Be(TipoNomeRepetido.PontoDiferente);
            c.FoiMedidoDeNovo(pontos[1]).Should().BeTrue();
            c.FoiMedidoDeNovo(pontos[3]).Should().BeFalse();
            c.QuantidadeMedidosDeNovo.Should().Be(1);
            c.QuantidadePontosDiferentes.Should().Be(1);
        }

        [Fact]
        public void LimiteDoProjetoMenor_MudaAClassificacao()
        {
            var pontos = new List<PontoCoordenada> { P("86", 0, 0), P("86", 0.049, 0) };

            ClassificadorNomesRepetidos.Classificar(pontos, 0.04).Ocorrencias.Single().Tipo
                .Should().Be(TipoNomeRepetido.PontoDiferente, "4,9 cm passa do limite de 4 cm");
        }

        [Fact]
        public void TresOcorrencias_RemedicaoDoSegundoPontoNaoViraTerceiroPonto()
        {
            var pontos = new List<PontoCoordenada>
            {
                P("74", 0, 0), P("74", 0.05, 0),      // remedição do 1º
                P("74", 20, 0), P("74", 20.03, 0)     // outro ponto e a remedição dele
            };

            var c = ClassificadorNomesRepetidos.ClassificarEAplicar(pontos, 0.10);

            c.Ocorrencias.Select(o => o.Tipo).Should().Equal(
                TipoNomeRepetido.MesmoPontoMedidoDeNovo, TipoNomeRepetido.PontoDiferente, TipoNomeRepetido.MesmoPontoMedidoDeNovo);
            c.Ocorrencias[2].Referencia.Should().BeSameAs(pontos[2]);
            pontos.Select(p => p.NomeExibicao).Should().Equal("74", "74", "74 (2)", "74");
        }

        [Fact]
        public void ReaplicarComOutroLimite_RefazANumeracao()
        {
            var pontos = new List<PontoCoordenada> { P("85", 0, 0), P("85", 0.611, 0) };

            ClassificadorNomesRepetidos.ClassificarEAplicar(pontos, 0.10);
            pontos[1].NomeExibicao.Should().Be("85 (2)");

            ClassificadorNomesRepetidos.ClassificarEAplicar(pontos, 1.00);
            pontos[1].NomeExibicao.Should().Be("85", "com limite de 1 m passa a ser o mesmo ponto");
            pontos[1].Nome.Should().Be("85", "o nome da caderneta nunca muda");
        }

        [Fact]
        public void NomesDiferentesAMenosDe1cm_SaoApontados()
        {
            var pontos = new List<PontoCoordenada> { P("73", 0, 0), P("74", 0.002, 0), P("148", 0.004, 0), P("149", 0.02, 0) };

            var c = ClassificadorNomesRepetidos.Classificar(pontos, 0.10);

            c.NoMesmoLugar.Select(par => (par.Primeiro.Nome, par.Segundo.Nome)).Should().BeEquivalentTo(new[]
            {
                ("73", "74"), ("73", "148"), ("74", "148")
            });
        }

        [Fact]
        public void LimiteForaDaFaixa_UsaOPadrao_EControleNaoEntra()
        {
            var pontos = new List<PontoCoordenada> { P("86", 0, 0), P("86", 0.049, 0), P("M1", 5, 5, purpose: "check"), P("M1", 9, 9, purpose: "check") };

            var c = ClassificadorNomesRepetidos.Classificar(pontos, 50.0);

            c.LimiteMetros.Should().Be(ParametrosTolerancia.LimiteNomeRepetidoPadraoMetros);
            c.Ocorrencias.Should().ContainSingle(o => o.Nome == "86");
        }

        [Fact]
        public void SelecaoDoMdt_DeixaDeForaOsMedidosDeNovo()
        {
            var pontos = new List<PontoCoordenada> { P("86", 0, 0), P("86", 0.049, 0), P("85", 10, 0), P("85", 10.611, 0) };
            var c = ClassificadorNomesRepetidos.Classificar(pontos, 0.10);

            var (vertices, descartados) = SelecaoVerticesMdt.Selecionar(pontos, 0.001, c.MedidosDeNovo);

            vertices.Select(v => v.Id).Should().Equal(0, 2, 3);
            descartados.Should().Equal(1);
        }

        // ------------------------------------------------------------ caderneta real

        [Fact]
        public void Caderneta121377_DoisMedidosDeNovoESetePontosDiferentes()
        {
            var (resultado, rel) = FormatadorRelatorioPoligonalTests.Processar("121377.FBK", "E1", "E4", false, 340.0);

            rel.LimiteNomeRepetidoMetros.Should().Be(0.10);
            rel.Checks.Where(c => c.Tipo == TipoConferenciaQa.DuplaVisada).Select(c => c.TargetPoint)
                .Should().BeEquivalentTo("86", "106");
            rel.Checks.Where(c => c.Tipo == TipoConferenciaQa.NomeRepetidoPontosDiferentes).Select(c => c.TargetPoint)
                .Should().BeEquivalentTo("73", "74", "85", "111", "70", "150", "67");
            rel.Checks.Should().Contain(c => c.Tipo == TipoConferenciaQa.PontosNoMesmoLugar && c.TargetPoint == "148");
            rel.Checks.Should().Contain(c => c.Tipo == TipoConferenciaQa.PontosNoMesmoLugar &&
                c.PontoRelacionado == "73 (2)" && c.TargetPoint == "74 (2)",
                "as visadas de P1 aparecem no aviso com o nome do desenho, não com o da visada de E1");

            var p74 = resultado.Irradiacoes.Where(p => p.Nome == "74").ToList();
            p74.Select(p => p.NomeExibicao).Should().Equal("74", "74 (2)");

            // Pontos diferentes não são falha de conferência
            rel.Checks.Where(c => c.Tipo == TipoConferenciaQa.NomeRepetidoPontosDiferentes)
                .Should().OnlyContain(c => !c.ExcedeuDeltaXY && !c.ExcedeuDeltaZ);
        }

        [Fact]
        public void Caderneta121377_RelatorioDizOQueEntraNoMdt_EOLimiteUsado()
        {
            var (resultado, rel) = FormatadorRelatorioPoligonalTests.Processar("121377.FBK", "E1", "E4", false, 340.0);
            string texto = new FormatadorRelatorioPoligonal().Formatar(new DadosRelatorioPoligonal
            {
                Relatorio = rel,
                NomeArquivo = "121377.FBK",
                Cenario = resultado.TipoCenario,
                TotalPontos = resultado.TodosOsPontos.Count
            });

            texto.Should().Contain("Nome repetido (definido no projeto): mesmo ponto até 0.10 m");
            texto.Should().Contain("4.3 Mesmo nome em pontos diferentes (a mais de 0.10 m um do outro)");
            texto.Should().Contain("| 74       | E1 / 80        | P1 / 164       | 74 (2)       |");
            texto.Should().Contain("4.2 Ponto medido duas vezes (mesmo nome a até 0.10 m: é o mesmo ponto)");
            texto.Should().Contain("Só a 1ª medida entra no MDT");
            texto.Should().NotContain("hoje só o 1º entra no MDT e no desenho", "afirmação falsa: os dois entravam");
        }

        [Fact]
        public void LimiteDoProjeto_ChegaAoMotorPelasTolerancias()
        {
            var (_, rel) = FormatadorRelatorioPoligonalTests.Processar("121377.FBK", "E1", "E4", false, 340.0);
            var irradiacoes = FormatadorRelatorioPoligonalTests.Processar("121377.FBK", "E1", "E4", false, 340.0).Item1;

            var relEstrito = new QaCheckService().GerarRelatorioQaChecks(
                new List<Estacao>(), irradiacoes, new Dictionary<string, PontoCoordenada>(),
                ParametrosTolerancia.PoligonalPrincipalPP with { LimiteNomeRepetidoMetros = 0.04 });

            relEstrito.LimiteNomeRepetidoMetros.Should().Be(0.04);
            relEstrito.Checks.Should().NotContain(c => c.Tipo == TipoConferenciaQa.DuplaVisada,
                "86 (4,9 cm) e 106 (4,5 cm) passam do limite de 4 cm");
            rel.Checks.Count(c => c.Tipo == TipoConferenciaQa.DuplaVisada).Should().Be(2);
        }
    }
}
