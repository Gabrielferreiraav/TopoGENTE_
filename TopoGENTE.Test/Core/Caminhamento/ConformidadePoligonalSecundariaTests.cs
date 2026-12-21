using System;
using System.Collections.Generic;
using System.Linq;
using TopoGente.Core.Entities;
using TopoGente.Core.Services;
using TopoGente.Core.Strategies;
using TopoGente.Infrastructure.Adapters.Leitores;
using TopoGente.Test.Builders;
using Xunit;

namespace TopoGente.Test
{
    /// <summary>
    /// T19 (D2, D13): a PS sem fechamento angular nunca é aprovada sozinha. Com finalidade NBR 13133 ela fica pendente
    /// até o aceite do RT; com finalidade INCRA fica "Não conforme (MTGIR)" mesmo com aceite.
    /// </summary>
    public class ConformidadePoligonalSecundariaTests
    {
        private static readonly AceiteResponsavelTecnico Aceite =
            new("Eng. Fulano de Tal", new DateTime(2026, 12, 17, 10, 30, 0), "Laço curto, conferido por nivelamento e por medida a trena.");

        private static ResultadoPoligonal Ps(
            bool angularVerificavel = false, bool angularDentro = false, bool linearDentro = true, bool cotaDentro = true,
            TipoPoligonalDetectadaEnum tipo = TipoPoligonalDetectadaEnum.FechadaNoMesmoPonto) => new()
            {
                Nome = "PS-1",
                Tipo = tipo,
                Lances = Array.Empty<ObservacaoLance>(),
                PontosBrutos = new List<PontoCoordenada>(),
                PontosCompensados = new List<PontoCoordenada>(),
                FechamentoAngularVerificavel = angularVerificavel,
                AngularDentro = angularDentro,
                LinearDentro = linearDentro,
                CotaDentro = cotaDentro
            };

        [Fact]
        public void SemAnguloSemAceite_PendenteComTextoDoRequisito()
        {
            var a = ConformidadePoligonalSecundaria.Avaliar(Ps(), FinalidadeLevantamentoEnum.LevantamentoNbr13133, null);

            Assert.Equal(SituacaoConformidadePsEnum.PendenteAceiteRt, a.Situacao);
            Assert.Equal("Não conforme ao 5.6.5 a) — aguarda aceite do responsável técnico", a.Rotulo);
            Assert.Equal(ConformidadePoligonalSecundaria.TextoRequisito565a, a.RequisitoNaoAtendido);
            Assert.False(a.PodeServirDeApoio);
            Assert.False(a.PodeExportarComoConforme);
        }

        [Fact]
        public void SemAnguloComAceite_AceitaPeloRtComNomeEData_ETextoDoRequisitoContinua()
        {
            var a = ConformidadePoligonalSecundaria.Avaliar(Ps(), FinalidadeLevantamentoEnum.LevantamentoNbr13133, Aceite);

            Assert.Equal(SituacaoConformidadePsEnum.AceitaPeloRt, a.Situacao);
            Assert.Contains("Eng. Fulano de Tal", a.Rotulo);
            Assert.Contains("17/12/2026 10:30", a.Rotulo);
            Assert.Equal(ConformidadePoligonalSecundaria.TextoRequisito565a, a.RequisitoNaoAtendido); // o aceite não apaga o fato
            Assert.True(a.PodeServirDeApoio);
            Assert.True(a.PodeExportarComoConforme);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Incra_SemAngulo_NaoConformeMtgir_ComOuSemAceite(bool comAceite)
        {
            var a = ConformidadePoligonalSecundaria.Avaliar(
                Ps(), FinalidadeLevantamentoEnum.GeorreferenciamentoIncra, comAceite ? Aceite : null);

            Assert.Equal(SituacaoConformidadePsEnum.NaoConformeMtgir, a.Situacao);
            Assert.StartsWith("Não conforme (MTGIR 2ª ed., cap. 3, p. 41–43)", a.Rotulo);
            Assert.Contains("dois de partida e dois de chegada", a.Observacao);
            Assert.False(a.PodeExportarComoConforme);
            Assert.Equal(comAceite, a.PodeServirDeApoio);
        }

        [Theory]
        [InlineData(false, true, "linear")]
        [InlineData(true, false, "de cota")]
        public void LinearOuCotaFora_Reprovada_AceiteNaoResolve(bool linearDentro, bool cotaDentro, string qual)
        {
            var a = ConformidadePoligonalSecundaria.Avaliar(
                Ps(linearDentro: linearDentro, cotaDentro: cotaDentro), FinalidadeLevantamentoEnum.LevantamentoNbr13133, Aceite);

            Assert.Equal(SituacaoConformidadePsEnum.Reprovada, a.Situacao);
            Assert.Contains(qual, a.Rotulo);
            Assert.False(a.PodeServirDeApoio);
        }

        [Fact]
        public void ComAnguloDentro_Aprovada_SemTextoDoRequisito_MesmoComIncra()
        {
            var a = ConformidadePoligonalSecundaria.Avaliar(
                Ps(angularVerificavel: true, angularDentro: true, tipo: TipoPoligonalDetectadaEnum.ApoiadaEmDoisPontos),
                FinalidadeLevantamentoEnum.GeorreferenciamentoIncra, null);

            Assert.Equal(SituacaoConformidadePsEnum.Aprovada, a.Situacao);
            Assert.Null(a.RequisitoNaoAtendido);
            Assert.Null(a.Observacao);
            Assert.True(a.PodeExportarComoConforme);
        }

        [Fact]
        public void ComAnguloFora_Reprovada()
        {
            var a = ConformidadePoligonalSecundaria.Avaliar(
                Ps(angularVerificavel: true, angularDentro: false), FinalidadeLevantamentoEnum.LevantamentoNbr13133, Aceite);

            Assert.Equal(SituacaoConformidadePsEnum.Reprovada, a.Situacao);
            Assert.Contains("angular", a.Rotulo);
        }

        [Fact]
        public void Observacao_LacoXEnquadrada()
        {
            var laco = ConformidadePoligonalSecundaria.Avaliar(Ps(), FinalidadeLevantamentoEnum.LevantamentoNbr13133, null);
            var enquadrada = ConformidadePoligonalSecundaria.Avaliar(
                Ps(tipo: TipoPoligonalDetectadaEnum.ApoiadaEmDoisPontos), FinalidadeLevantamentoEnum.LevantamentoNbr13133, null);

            Assert.Contains("indetectável", laco.Observacao);
            Assert.Contains("não pode ser separado", enquadrada.Observacao);
        }

        [Theory]
        [InlineData("", "Justificativa suficientemente longa aqui.")]
        [InlineData("Eng. Fulano", "ok")]
        public void Aceite_ExigeNomeEJustificativa(string nome, string justificativa)
        {
            Assert.Throws<ArgumentException>(() => new AceiteResponsavelTecnico(nome, DateTime.Now, justificativa));
        }

        // --- estado da rede (T6 + T19) ---

        private static List<PontoCoordenada> Pp(double dx = 0) => new()
        {
            new PontoCoordenada { Nome = "M01", X = 725366.942, Y = 7704292.067, Z = 683.440 },
            new PontoCoordenada { Nome = "M00", X = 725341.987 + dx, Y = 7704382.485, Z = 671.791 }
        };

        [Fact]
        public void Rede_AceiteLiberaPsPendente_ComoAprovada()
        {
            var rede = new CalculoRedePoligonal();
            rede.RegistrarCalculoPrincipal(Pp(), aprovada: true);
            rede.RegistrarCalculoSecundaria("PS-1", aprovada: false, pendenteAceiteRt: true);
            Assert.Equal(EstadoPoligonalEnum.NaoAprovada, rede.EstadoSecundaria("PS-1"));

            rede.RegistrarAceiteRt("PS-1", Aceite);

            Assert.Equal(EstadoPoligonalEnum.Aprovada, rede.EstadoSecundaria("PS-1"));
            Assert.Equal(Aceite, rede.Secundaria("PS-1")!.Aceite);
        }

        [Fact]
        public void Rede_AceiteRecusado_QuandoNaoPendente()
        {
            var rede = new CalculoRedePoligonal();
            rede.RegistrarCalculoPrincipal(Pp(), aprovada: true);
            rede.RegistrarCalculoSecundaria("PS-1", aprovada: false); // reprovada por linear/cota: aceite não cobre

            Assert.Throws<InvalidOperationException>(() => rede.RegistrarAceiteRt("PS-1", Aceite));
            Assert.Throws<InvalidOperationException>(() => rede.RegistrarAceiteRt("PS-9", Aceite)); // não calculada
        }

        [Fact]
        public void Rede_PpAlterada_DescartaOAceite_ERecalcularTambem()
        {
            var rede = new CalculoRedePoligonal();
            rede.RegistrarCalculoPrincipal(Pp(), aprovada: true);
            rede.RegistrarCalculoSecundaria("PS-1", aprovada: false, pendenteAceiteRt: true);
            rede.RegistrarAceiteRt("PS-1", Aceite);

            rede.RegistrarCalculoPrincipal(Pp(dx: 0.010), aprovada: true);

            Assert.Equal(EstadoPoligonalEnum.Invalidada, rede.EstadoSecundaria("PS-1"));
            Assert.Null(rede.Secundaria("PS-1")!.Aceite);
            Assert.Throws<InvalidOperationException>(() => rede.RegistrarAceiteRt("PS-1", Aceite)); // tem de recalcular antes

            rede.RegistrarCalculoSecundaria("PS-1", aprovada: false, pendenteAceiteRt: true);
            Assert.Null(rede.Secundaria("PS-1")!.Aceite);
            Assert.True(rede.Secundaria("PS-1")!.PendenteAceiteRt);
        }

        [Fact]
        public void Ps1Real_PendenteDeAceite_EAposAceiteServeDeApoio()
        {
            // PS-1 da caderneta real: laço sem ângulo de chegada, linear e cota dentro → pendente de aceite do RT.
            var ocupacoes = new LeitorFbk().Ler(CadernetasReais.Linhas("cadernetadecampo.FBK"));
            var deteccao = DetectorRedePoligonal.Detectar(ocupacoes);
            var pp = ReferenciaCivil3D.CoordenadasAjustadas("PRINCIPAL");
            var calculo = new CalculoRedePoligonal();
            calculo.RegistrarCalculoPrincipal(pp, aprovada: true);

            var r = CalculoPoligonalSecundariaService.Calcular(
                calculo, deteccao.Secundarias.Single(p => p.Nome == "PS-1"), ocupacoes, pp, PerfilInstrumento.ClasseNbr(2));

            Assert.True(calculo.Secundaria("PS-1")!.PendenteAceiteRt);
            var antes = ConformidadePoligonalSecundaria.Avaliar(r, FinalidadeLevantamentoEnum.LevantamentoNbr13133, null);
            Assert.Equal(SituacaoConformidadePsEnum.PendenteAceiteRt, antes.Situacao);
            Assert.Contains("indetectável", antes.Observacao);

            calculo.RegistrarAceiteRt("PS-1", Aceite);
            var depois = ConformidadePoligonalSecundaria.Avaliar(
                r, FinalidadeLevantamentoEnum.LevantamentoNbr13133, calculo.Secundaria("PS-1")!.Aceite);
            Assert.Equal(SituacaoConformidadePsEnum.AceitaPeloRt, depois.Situacao);
            Assert.True(depois.PodeServirDeApoio);
        }
    }
}
