using System.Collections.Generic;
using System.Linq;
using TopoGente.Core.Entities;
using TopoGente.Core.Services;
using TopoGente.Infrastructure.Adapters.Leitores;
using TopoGente.Test.Builders;
using Xunit;

namespace TopoGente.Test
{
    /// <summary>T4: detecção topológica da rede (PP, PS, abertas, órfãs), sem depender do descritor da visada.</summary>
    public class DetectorRedePoligonalTests
    {
        private static RedePoligonal Real(string fbk) => DetectorRedePoligonal.Detectar(new LeitorFbk().Ler(CadernetasReais.Linhas(fbk)));

        [Fact]
        public void CadernetaDeCampo_PpFechadaComQuatroLancesEDuasSeriesRepetidas()
        {
            var pp = Real("cadernetadecampo.FBK").Principal!;

            Assert.Equal(TipoPoligonalDetectadaEnum.Fechada, pp.Tipo);
            Assert.Equal(new[] { "M01", "M02", "M03", "M00", "M01" }, pp.Estacoes);
            Assert.Equal("M00", pp.Re);
            Assert.True(pp.PossuiFechamentoAngular);
            Assert.Equal(4, pp.Lances.Count);
            Assert.Equal(new[] { 2, 2, 1, 1 }, pp.Lances.Select(l => l.Series.Count));
            Assert.Equal(new[] { 5, 314 }, pp.Lances[0].Series.Select(s => s.Linha));
        }

        [Fact]
        public void CadernetaDeCampo_Ps1LacoEmM00_SemOrientacaoDeChegada_VantesAux()
        {
            var rede = Real("cadernetadecampo.FBK");
            var ps1 = rede.Secundarias[0];

            Assert.Equal("PS-1", ps1.Nome);
            Assert.Equal(TipoPoligonalDetectadaEnum.FechadaNoMesmoPonto, ps1.Tipo);
            Assert.Equal(new[] { "M00", "A00", "A01", "A02", "M00" }, ps1.Estacoes);
            Assert.Equal("M03", ps1.Re);
            Assert.Equal("PP", ps1.ApoiadaEm);
            Assert.Null(ps1.OrientacaoChegada);
            Assert.False(ps1.PossuiFechamentoAngular);
            Assert.Equal(new[] { "AUX3", "AUX4", "AUX05" }, ps1.Lances.Where(l => l.DescritorNaoPadrao).Select(l => l.Descritor));
            Assert.Contains(rede.Avisos, a => a.StartsWith("PS-1: vantes reconhecidas pela sequência das ocupações") && a.Contains("\"AUX05\" (linha 1196)"));
        }

        [Fact]
        public void CadernetaDeCampo_Ps2DeM01AM02_PartidaNaTerceiraOcupacaoDeM01()
        {
            var rede = Real("cadernetadecampo.FBK");
            var ps2 = rede.Secundarias[1];

            Assert.Equal(2, rede.Secundarias.Count);
            Assert.Equal(TipoPoligonalDetectadaEnum.ApoiadaEmDoisPontos, ps2.Tipo);
            Assert.Equal(new[] { "M01", "B00", "B01", "M02" }, ps2.Estacoes);
            Assert.Equal("M00", ps2.Re);
            Assert.Equal(3, ps2.OcupacaoPartida.NumeroOcupacao);
            Assert.Equal(1307, ps2.OcupacaoPartida.Linha);
            Assert.Null(ps2.OrientacaoChegada);
            Assert.Empty(rede.Abertas);
            Assert.Empty(rede.EstacoesOrfas);
            Assert.Single(rede.Avisos); // só o das vantes "AUX"
        }

        [Theory]
        [InlineData("121377.FBK", "P1")]
        [InlineData("113503.FBK", "E4")]
        public void Regressao_E1P1P2E1_FechadaPelaReocupacaoDeE1(string fbk, string orientacao)
        {
            var rede = Real(fbk);

            Assert.Equal(TipoPoligonalDetectadaEnum.Fechada, rede.Principal!.Tipo);
            Assert.Equal(new[] { "E1", "P1", "P2", "E1" }, rede.Principal.Estacoes);
            Assert.Equal("E4", rede.Principal.Re);
            Assert.Equal(orientacao, rede.Principal.OrientacaoChegada);
            Assert.Empty(rede.Secundarias);
            Assert.Empty(rede.EstacoesOrfas);
        }

        // ------------------------------------------------------------------ sintéticos

        private static int _linha;

        private static Estacao Stn(string nome, string? re, params (string Alvo, string Desc)[] visadas)
        {
            var e = new Estacao { Nome = nome, AlturaInstrumento = 1.5 };
            if (re != null)
                e.AdicionarVisada(new LeituraEstacaoTotal { EstacaoOcupada = nome, PontoVisado = re, Purpose = "re", Tipo = TipoLeitura.Irradiacao, OrdemArquivo = ++_linha });
            foreach (var (alvo, desc) in visadas)
                e.AdicionarVisada(new LeituraEstacaoTotal
                {
                    EstacaoOcupada = nome, PontoVisado = alvo, DistanciaInclinada = 50, AnguloVertical = 90,
                    Observacao = desc, Tipo = TipoLeitura.Irradiacao, OrdemArquivo = ++_linha
                });
            return e;
        }

        [Fact]
        public void Sintetico_RamoSemChegada_EAberta_EOcupacaoSoltaEOrfa()
        {
            var rede = DetectorRedePoligonal.Detectar(new List<Estacao>
            {
                Stn("A", "R", ("B", "V")),
                Stn("B", "A", ("C", "V")),
                Stn("C", "B", ("A", "V")),          // fecha em A sem o ângulo em A: laço
                Stn("B", "A", ("X1", "AUX")),       // ramo de B que não chega a nada
                Stn("X1", "B", ("10", "COTA")),
                Stn("Z", "Q", ("11", "COTA"))       // ré e estação sem ligação com a rede
            });

            Assert.Equal(TipoPoligonalDetectadaEnum.FechadaNoMesmoPonto, rede.Principal!.Tipo);
            var aberta = Assert.Single(rede.Abertas);
            Assert.Equal(new[] { "B", "X1" }, aberta.Estacoes);
            Assert.Null(aberta.Chegada);
            Assert.Equal("Z", Assert.Single(rede.EstacoesOrfas).Estacao);
        }

        [Fact]
        public void Sintetico_PsApoiadaEmOutraPs_RegistraABase()
        {
            var rede = DetectorRedePoligonal.Detectar(new List<Estacao>
            {
                Stn("A", "C", ("B", "V")),
                Stn("B", "A", ("C", "V")),
                Stn("C", "B", ("A", "V")),
                Stn("A", "C", ("S1", "V")),
                Stn("S1", "A", ("B", "V")),         // PS-1: A → S1 → B
                Stn("S1", "A", ("T1", "V")),
                Stn("T1", "S1", ("C", "V"))         // PS-2: S1 → T1 → C, apoiada na PS-1
            });

            Assert.Equal(TipoPoligonalDetectadaEnum.Fechada, rede.Principal!.Tipo);
            Assert.Equal(new[] { "A", "S1", "B" }, rede.Secundarias[0].Estacoes);
            Assert.Equal("PP", rede.Secundarias[0].ApoiadaEm);
            Assert.Equal(new[] { "S1", "T1", "C" }, rede.Secundarias[1].Estacoes);
            Assert.Equal("PS-1", rede.Secundarias[1].ApoiadaEm);
        }

        [Fact]
        public void Sintetico_ChegadaComReocupacaoOrientada_TemFechamentoAngular()
        {
            var rede = DetectorRedePoligonal.Detectar(new List<Estacao>
            {
                Stn("A", "C", ("B", "V")),
                Stn("B", "A", ("C", "V")),
                Stn("C", "B", ("A", "V")),
                Stn("A", "C", ("S1", "V")),
                Stn("S1", "A", ("B", "V")),
                Stn("B", "S1", ("C", "V"))          // reocupa a chegada B com ré S1 e visa C
            });

            var ps = Assert.Single(rede.Secundarias);
            Assert.Equal(TipoPoligonalDetectadaEnum.ApoiadaEmDoisPontos, ps.Tipo);
            Assert.Equal("C", ps.OrientacaoChegada);
            Assert.True(ps.PossuiFechamentoAngular);
            Assert.Empty(rede.EstacoesOrfas);
        }

        [Fact]
        public void Sintetico_VisadaAVerticeForaDosLances_GeraAviso()
        {
            var rede = DetectorRedePoligonal.Detectar(new List<Estacao>
            {
                Stn("A", "C", ("B", "V")),
                Stn("B", "A", ("C", "V")),
                Stn("C", "B", ("A", "V")),
                Stn("D", "A", ("B", "CHECK"))       // D não é ocupado depois; visa o vértice B
            });

            Assert.Contains(rede.Avisos, a => a.Contains("visa o vértice 'B' fora dos lances detectados"));
            Assert.Equal("D", Assert.Single(rede.EstacoesOrfas).Estacao);
        }

        [Fact]
        public void PartidaInformada_ComecaPelaEstacaoPedida()
        {
            var rede = Real("cadernetadecampo.FBK");
            var porM01 = DetectorRedePoligonal.Detectar(new LeitorFbk().Ler(CadernetasReais.Linhas("cadernetadecampo.FBK")), partida: "M01");

            Assert.Equal(rede.Principal!.Estacoes, porM01.Principal!.Estacoes);
            Assert.Contains("Nenhuma ocupação de 'XX' com ré.", DetectorRedePoligonal.Detectar(new List<Estacao> { Stn("A", "B", ("C", "V")) }, "XX").Avisos);
        }
    }
}
