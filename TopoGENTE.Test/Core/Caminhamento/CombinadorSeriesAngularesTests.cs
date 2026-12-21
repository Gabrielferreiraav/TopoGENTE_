using System.Collections.Generic;
using System.Linq;
using TopoGente.Core.Entities;
using TopoGente.Core.Services;
using TopoGente.PresentationCore.Relatorio;
using Xunit;

namespace TopoGente.Test
{
    /// <summary>
    /// T2a (D7/D9): séries repetidas do mesmo ângulo (mesma estação, ré e vante) são combinadas pela média; a
    /// NBR 13133:2021 5.2.11 rejeita, uma por vez, a série que se afasta da média mais que 3 × a precisão do instrumento.
    /// </summary>
    public class CombinadorSeriesAngularesTests
    {
        private static readonly PerfilInstrumento Classe2 = PerfilInstrumento.ClasseNbr(2); // limite 3 × 5″ = 15″
        private static int _linha;

        private static Estacao Ocupacao(string nome, string re, double hzRe, string vante, double hzVante)
        {
            var e = new Estacao { Nome = nome, AlturaInstrumento = 1.5 };
            e.AdicionarVisada(new LeituraEstacaoTotal { EstacaoOcupada = nome, PontoVisado = re, AnguloHorizontal = hzRe, Tipo = TipoLeitura.Re, Purpose = "re", OrdemArquivo = ++_linha });
            e.AdicionarVisada(new LeituraEstacaoTotal { EstacaoOcupada = nome, PontoVisado = vante, AnguloHorizontal = hzVante, Tipo = TipoLeitura.Poligonal, Purpose = "vante", OrdemArquivo = ++_linha });
            return e;
        }

        private static double Seg(double s) => s / 3600.0;

        [Fact]
        public void UmaSerieSo_NaoHaNadaACombinar()
        {
            var estacoes = new List<Estacao> { Ocupacao("A", "R", 0, "B", 90) };

            Assert.Null(CombinadorSeriesAngulares.Combinar(estacoes, "A", "R", "B", Classe2));
        }

        [Fact]
        public void DuasSeriesDentroDoLimite_AdotaAMediaSemAviso()
        {
            // M02 desta caderneta: 22″ entre séries, 11″ de cada lado < 15″.
            var estacoes = new List<Estacao>
            {
                Ocupacao("M02", "M01", 359.9997, "M03", 40.2186),
                Ocupacao("X", "M02", 0, "Y", 10),
                Ocupacao("M02", "M01", 0.0, "M03", 40.2250)
            };

            var r = CombinadorSeriesAngulares.Combinar(estacoes, "M02", "M01", "M03", Classe2)!;

            Assert.Equal(40.22195, r.AnguloAdotadoGraus, 6);
            Assert.Equal(22.0, r.AmplitudeSegundos, 1);
            Assert.Equal(new[] { 1, 2 }, r.Series.Select(s => s.NumeroOcupacao));
            Assert.All(r.Series, s => Assert.False(s.Rejeitada));
            Assert.Equal(-11.0, r.Series[0].DesvioDaMediaSegundos, 1);
            Assert.Null(r.Aviso);
        }

        [Fact]
        public void DuasSeriesForaDoLimite_AdotaAMediaEAvisaParaReobservar()
        {
            var estacoes = new List<Estacao>
            {
                Ocupacao("A", "R", 0, "B", 90),
                Ocupacao("A", "R", 0, "B", 90 + Seg(40)) // 20″ de cada lado > 15″
            };

            var r = CombinadorSeriesAngulares.Combinar(estacoes, "A", "R", "B", Classe2)!;

            Assert.Equal(90 + Seg(20), r.AnguloAdotadoGraus, 9);
            Assert.All(r.Series, s => Assert.False(s.Rejeitada));
            Assert.NotNull(r.Aviso);
            Assert.Contains("Recomenda-se reobservar", r.Aviso);
            Assert.Contains("5.2.11", r.Aviso);
        }

        [Fact]
        public void TresSeries_UmaDiscrepante_RejeitaAQueMaisSeAfastaEMediaDasOutras()
        {
            var estacoes = new List<Estacao>
            {
                Ocupacao("A", "R", 0, "B", 90),
                Ocupacao("A", "R", 0, "B", 90 + Seg(4)),
                Ocupacao("A", "R", 0, "B", 90 + Seg(60))
            };

            var r = CombinadorSeriesAngulares.Combinar(estacoes, "A", "R", "B", Classe2)!;

            Assert.Equal(new[] { false, false, true }, r.Series.Select(s => s.Rejeitada));
            Assert.Equal(90 + Seg(2), r.AnguloAdotadoGraus, 9);
            Assert.Equal(2, r.SeriesAceitas);
            Assert.Null(r.Aviso);
        }

        [Fact]
        public void LimiteVemDoInstrumento_Classe1RejeitaOQueAClasse2Aceita()
        {
            var estacoes = new List<Estacao>
            {
                Ocupacao("A", "R", 0, "B", 90),
                Ocupacao("A", "R", 0, "B", 90 + Seg(1)),
                Ocupacao("A", "R", 0, "B", 90 + Seg(12))
            };

            var c2 = CombinadorSeriesAngulares.Combinar(estacoes, "A", "R", "B", Classe2)!;
            var c1 = CombinadorSeriesAngulares.Combinar(estacoes, "A", "R", "B", PerfilInstrumento.ClasseNbr(1))!; // limite 6″

            Assert.Equal(0, c2.Series.Count(s => s.Rejeitada));
            Assert.Equal(1, c1.Series.Count(s => s.Rejeitada));
            Assert.Equal(6.0, c1.LimiteSegundos);
        }

        [Fact]
        public void AnguloPertoDeZero_MediaNaoQuebraNaVolta360()
        {
            var estacoes = new List<Estacao>
            {
                Ocupacao("A", "R", 0, "B", 360 - Seg(5)),
                Ocupacao("A", "R", 0, "B", Seg(5))
            };

            var r = CombinadorSeriesAngulares.Combinar(estacoes, "A", "R", "B", Classe2)!;

            Assert.True(r.AnguloAdotadoGraus < 1e-9 || r.AnguloAdotadoGraus > 360 - 1e-9, $"adotado = {r.AnguloAdotadoGraus}");
            Assert.Equal(10.0, r.AmplitudeSegundos, 6);
        }

        [Fact]
        public void OcupacaoComOutraReOuOutraVante_NaoEntraComoSerie()
        {
            var estacoes = new List<Estacao>
            {
                Ocupacao("M01", "M00", 0, "M02", 148.0211),
                Ocupacao("M01", "M00", 0, "B00", 220.68),  // partida da PS-2
                Ocupacao("M01", "M03", 0, "M02", 30.0)     // outra ré
            };

            Assert.Null(CombinadorSeriesAngulares.Combinar(estacoes, "M01", "M00", "M02", Classe2));
        }

        [Fact]
        public void Relatorio_MostraCadaSerieEAdotado()
        {
            var estacoes = new List<Estacao>
            {
                Ocupacao("M02", "M01", 359.9997, "M03", 40.2186),
                Ocupacao("M02", "M01", 0.0, "M03", 40.2250)
            };
            var combinado = CombinadorSeriesAngulares.Combinar(estacoes, "M02", "M01", "M03", Classe2)!;

            string texto = new FormatadorRelatorioPoligonal().Formatar(new DadosRelatorioPoligonal
            {
                Relatorio = new RelatorioQA(),
                AngulosCombinados = new[] { combinado }
            });

            Assert.Contains("SÉRIES REPETIDAS — ângulo adotado = média das séries aceitas (NBR 13133:2021, 3.42 e 5.2.11)", texto);
            Assert.Contains("M01 → M02 → M03   (limite de cada série: 3 × precisão do instrumento = 15\")", texto);
            Assert.Contains("1ª série (ocupação 1", texto);
            Assert.Contains("2ª série (ocupação 2", texto);
            Assert.Contains("(diferença entre séries: 22.0\")", texto);
        }
    }
}
