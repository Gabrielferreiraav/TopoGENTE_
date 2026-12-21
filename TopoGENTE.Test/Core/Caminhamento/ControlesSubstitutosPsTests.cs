using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TopoGente.Core.Entities;
using TopoGente.Core.Services;
using TopoGente.Core.Strategies;
using TopoGente.Infrastructure.Adapters.Leitores;
using TopoGente.PresentationCore.Relatorio;
using TopoGente.Test.Builders;
using Xunit;

namespace TopoGente.Test
{
    /// <summary>
    /// T9: controles substitutos da partida da PS (D2 d) e relatório da PS. Valores da análise: em M00, o ângulo
    /// M03-M00-M01 difere 4,3″ e a distância M00-M03 8,8 mm; em M01 (partida da PS-2), a ré M00 difere 1,2 mm.
    /// </summary>
    public class ControlesSubstitutosPsTests
    {
        private static readonly List<PontoCoordenada> Pp = ReferenciaCivil3D.CoordenadasAjustadas("PRINCIPAL");
        private static readonly PerfilInstrumento Perfil = PerfilInstrumento.ClasseNbr(2);
        private static readonly AceiteResponsavelTecnico Aceite =
            new("Eng. Fulano de Tal", new DateTime(2026, 12, 17, 10, 30, 0), "Controles substitutos da partida dentro de 3σ.");

        private static (List<Estacao> Estacoes, RedePoligonal Rede) Caderneta()
        {
            var estacoes = new LeitorFbk().Ler(CadernetasReais.Linhas("cadernetadecampo.FBK"));
            return (estacoes, DetectorRedePoligonal.Detectar(estacoes));
        }

        [Fact]
        public void Ps1_PartidaEmM00_DistanciasEAnguloContraAPp()
        {
            var (estacoes, rede) = Caderneta();
            var c = ControlesSubstitutosPsService.Avaliar(rede.Secundarias.Single(p => p.Nome == "PS-1"), estacoes, Pp, Perfil);

            var m03 = c.Distancias.Single(d => d.Ponto == "M03");
            Assert.Equal(-8.8, m03.DiferencaMm, 1);
            Assert.Equal(743, m03.Linha);
            Assert.Equal(1.0, c.Distancias.Single(d => d.Ponto == "M01").DiferencaMm, 1);
            var angulo = Assert.Single(c.Angulos);
            Assert.Equal(("M03", "M00", "M01"), (angulo.Re, angulo.Estacao, angulo.Ponto));
            Assert.Equal(4.3, angulo.DiferencaSegundos, 1);
            Assert.InRange(angulo.RazaoSigma, 0.0, 1.0);
        }

        [Fact]
        public void Ps2_PartidaNa3aOcupacaoDeM01_SoARe()
        {
            var (estacoes, rede) = Caderneta();
            var c = ControlesSubstitutosPsService.Avaliar(rede.Secundarias.Single(p => p.Nome == "PS-2"), estacoes, Pp, Perfil);

            var re = Assert.Single(c.Distancias);
            Assert.Equal(("M01", "M00", 1309), (re.Estacao, re.Ponto, re.Linha)); // 3ª ocupação, não a 1ª (linha 7)
            Assert.Equal(-1.2, re.DiferencaMm, 1);
            Assert.Empty(c.Angulos);
        }

        private static string Unir(string texto) => System.Text.RegularExpressions.Regex.Replace(texto, @"\s+", " ");

        private static string Relatorio(string nome, bool aceitar, FinalidadeLevantamentoEnum finalidade)
        {
            var (estacoes, rede) = Caderneta();
            var calculo = new CalculoRedePoligonal();
            calculo.RegistrarCalculoPrincipal(Pp, aprovada: true);
            var ps = rede.Secundarias.Single(p => p.Nome == nome);
            var r = CalculoPoligonalSecundariaService.Calcular(calculo, ps, estacoes, Pp, Perfil);
            if (aceitar) calculo.RegistrarAceiteRt(nome, Aceite);
            var aceite = calculo.Secundaria(nome)!.Aceite;
            var conformidade = ConformidadePoligonalSecundaria.Avaliar(r, finalidade, aceite);
            var irradiacoes = calculo.SecundariaServeDeApoio(nome) ? IrradiacoesSecundariaService.Calcular(calculo, r, estacoes, Pp) : null;

            return FormatadorRelatorioSecundaria.Formatar(new DadosRelatorioSecundaria
            {
                Detectada = ps,
                Resultado = r,
                Conformidade = conformidade,
                Controles = ControlesSubstitutosPsService.Avaliar(ps, estacoes, Pp, Perfil),
                Tolerancias = ParametrosTolerancia.PoligonalSecundariaPS,
                Finalidade = finalidade,
                Irradiacoes = irradiacoes,
                NomeArquivo = "cadernetadecampo.FBK",
                EmitidoEm = new DateTime(2026, 12, 17, 12, 0, 0)
            });
        }

        [Fact]
        public void RelatorioPs1_Pendente_TextoD2_TipoLaco_Controles_SemIrradiacoes()
        {
            var texto = Relatorio("PS-1", aceitar: false, FinalidadeLevantamentoEnum.LevantamentoNbr13133);

            Assert.Contains("RESULTADO: Não conforme ao 5.6.5 a) — aguarda aceite do responsável técnico", texto);
            Assert.Contains("Requisito NBR 13133:2021, 5.6.5 a) não atendido: não há visada de orientação na chegada;", texto);
            Assert.Contains("Tipo: laço que volta a M00, sem o ângulo de fechamento", texto);
            Assert.Contains("indetectável", texto);
            Assert.Contains("não verificável (sem orientação na chegada)", texto);
            Assert.Contains("Distância M00 → M03 (linha 743)", texto);
            Assert.Contains("= -8.8 mm", texto);
            Assert.Contains("Ângulo M03 → M00 → M01", texto);
            Assert.Contains("= +4.3\"", texto);
            Assert.Contains("Linear:      L / 12000", texto);
            Assert.Contains("Não calculadas: a secundária só serve de apoio aprovada ou aceita", texto);
            Assert.Contains("| A00     |", texto);
        }

        [Fact]
        public void RelatorioPs1_Aceita_MostraAceiteEIrradiacoes()
        {
            var texto = Relatorio("PS-1", aceitar: true, FinalidadeLevantamentoEnum.LevantamentoNbr13133);

            Assert.Contains("RESULTADO: Aceita pelo responsável técnico (Eng. Fulano de Tal, 17/12/2026 10:30)", texto);
            Assert.Contains("Justificativa: Controles substitutos da partida dentro de 3σ.", texto);
            Assert.Contains("Requisito NBR 13133:2021, 5.6.5 a) não atendido", texto); // o aceite não apaga o fato
            Assert.Matches(@"Pontos calculados: \d+, de 3 ocupação", texto);
            Assert.Contains("    A00: 249 ponto(s)", texto);
            Assert.Contains("    A01: 0 ponto(s)", texto);
            Assert.Contains("    A02: 103 ponto(s)", texto);
        }

        [Fact]
        public void RelatorioPs2_Incra_NaoConformeMtgir_EnquadradaSoComARe()
        {
            var texto = Relatorio("PS-2", aceitar: true, FinalidadeLevantamentoEnum.GeorreferenciamentoIncra);

            Assert.Contains("RESULTADO: Não conforme (MTGIR 2ª ed., cap. 3, p. 41–43) — aceite do responsável técnico registrado", texto);
            Assert.Contains("Tipo: enquadrada de M01 a M02, sem orientação na chegada", texto);
            Assert.Contains("não pode ser separado do erro de distância", Unir(texto));
            Assert.Contains("Exportação como conforme bloqueada (finalidade INCRA).", texto);
            Assert.Contains("Distância M01 → M00 (linha 1309)", texto);
            Assert.Contains("Sem ângulo de controle: a partida visou só um vértice", texto);
            Assert.Contains("    B00: ", texto); // aceite registrado: serve de apoio às irradiações
        }

        [Fact]
        public void RelatorioPs1_LinhasNaoPassamDaRegua()
        {
            var texto = Relatorio("PS-1", aceitar: true, FinalidadeLevantamentoEnum.LevantamentoNbr13133);
            Assert.All(texto.Split('\n'), l => Assert.True(l.TrimEnd('\r').Length <= 120, $"{l.Length}: {l}"));
        }
    }
}
