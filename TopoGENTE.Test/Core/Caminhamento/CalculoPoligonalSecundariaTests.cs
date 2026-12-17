using System;
using System.Collections.Generic;
using System.Linq;
using TopoGente.Core.Entities;
using TopoGente.Core.Services;
using TopoGente.Infrastructure.Adapters.Leitores;
using TopoGente.Test.Builders;
using Xunit;

namespace TopoGente.Test
{
    /// <summary>
    /// T7: cálculo da PS a partir da PP. Oráculo: Civil 3D (C:\Users\gabri\Downloads\POLIGONAIS\POLIGONAIS, arquivos
    /// "SECUNDARIA0x Adjusted Coordinates.trv" e "Raw Closure.trv"). Como em D1, a PP do Civil entra como dado fixo e as
    /// observações são as que o Civil usou (só a vante), para comparar só o algoritmo.
    /// </summary>
    public class CalculoPoligonalSecundariaTests
    {
        // PRINCIPAL Adjusted Coordinates.trv (Civil 3D): E, N, Z.
        private static readonly List<PontoCoordenada> PpCivil = new()
        {
            P("M01", 725366.942000, 7704292.067000, 683.440000),
            P("M02", 725521.709139, 7704149.717722, 703.032816),
            P("M03", 725477.483239, 7704501.289178, 683.862022),
            P("M00", 725342.008239, 7704382.489110, 671.788123)
        };

        private static PontoCoordenada P(string n, double x, double y, double z) => new() { Nome = n, X = x, Y = y, Z = z };

        private static (RedePoligonal Rede, List<Estacao> Estacoes) Caderneta()
        {
            var ocupacoes = new LeitorFbk().Ler(CadernetasReais.Linhas("cadernetadecampo.FBK"));
            return (DetectorRedePoligonal.Detectar(ocupacoes), ocupacoes);
        }

        private static ResultadoPoligonal CalcularSoVante(string nome, double? azimute = null)
        {
            var (rede, estacoes) = Caderneta();
            var ps = rede.Secundarias.Single(p => p.Nome == nome);
            var entrada = CalculoPoligonalSecundariaService.Preparar(ps, estacoes, PpCivil, PerfilInstrumento.ClasseNbr(2),
                null, null, ModoObservacoesLanceEnum.SoVante, azimute);
            return CalculadoraPoligonalApoiada.Calcular(entrada);
        }

        private static void Igual(PontoCoordenada esperado, PontoCoordenada obtido, double tolM = 0.0001)
        {
            Assert.Equal(esperado.Nome, obtido.Nome);
            Assert.True(Math.Abs(esperado.X - obtido.X) <= tolM, $"{obtido.Nome} E: {obtido.X:F4} × Civil {esperado.X:F4}");
            Assert.True(Math.Abs(esperado.Y - obtido.Y) <= tolM, $"{obtido.Nome} N: {obtido.Y:F4} × Civil {esperado.Y:F4}");
            Assert.True(Math.Abs(esperado.Z - obtido.Z) <= tolM, $"{obtido.Nome} Z: {obtido.Z:F4} × Civil {esperado.Z:F4}");
        }

        [Fact]
        public void Ps1_IgualAoCivil()
        {
            var r = CalcularSoVante("PS-1");

            // SECUNDARIA01 Adjusted Coordinates.trv
            Igual(P("A00", 725420.242987, 7704381.814919, 667.576360), r.PontosCompensados[1]);
            Igual(P("A01", 725332.696237, 7704415.467820, 662.499023), r.PontosCompensados[2]);
            Igual(P("A02", 725279.974660, 7704485.798465, 658.715553), r.PontosCompensados[3]);
            Igual(PpCivil[3], r.PontosCompensados[4]);

            // SECUNDARIA01 Raw Closure.trv: Error North −0,0002, East −0,0099 (correção), cota −0,0076, perímetro 380,4302.
            Assert.Equal(0.0099, r.ErroLinear, 4);
            Assert.Equal(0.0099, r.ErroE, 4);
            Assert.Equal(0.0002, r.ErroN, 4);
            Assert.Equal(0.0076, r.ErroCota, 4);
            Assert.Equal(380.4302, r.Perimetro, 4);
            // Precisão = perímetro ÷ erro: 1 µm no erro de 9,9 mm já muda a unidade; compara com 0,1 %.
            Assert.InRange(r.PrecisaoDenominador, 38358.57 * 0.999, 38358.57 * 1.001);

            Assert.Equal(TipoPoligonalDetectadaEnum.FechadaNoMesmoPonto, r.Tipo);
            Assert.False(r.FechamentoAngularVerificavel);
            Assert.Null(r.ErroAngularSegundos);
            Assert.True(r.LinearDentro);
            Assert.True(r.CotaDentro);
            Assert.False(r.Aprovada, "sem fechamento angular a PS não se aprova sozinha (D2)");
            Assert.True(r.PendenteAceiteRt);
            Assert.Contains(r.Avisos, a => a.Contains("5.6.5 a) não atendido"));
        }

        [Fact]
        public void Ps2_OrientadaPelasCoordenadasDaPp_Erro16v6mm()
        {
            var r = CalcularSoVante("PS-2");

            // D3: azimute M01 → M00 pelas coordenadas compensadas da PP (344,58389°), não pelo AZ que o Civil usou.
            Assert.Equal(344.58389, r.AzimutePartidaReGraus, 5);
            Assert.Equal(0.0166, r.ErroLinear, 4);
            Assert.InRange(r.PrecisaoDenominador, 19480, 19500);
            Assert.Equal(323.4226, r.Perimetro, 4);
            Assert.True(r.LinearDentro);
            Assert.Equal(TipoPoligonalDetectadaEnum.ApoiadaEmDoisPontos, r.Tipo);
            Igual(PpCivil[1], r.PontosCompensados[^1]);
        }

        [Fact]
        public void Ps2_ComAOrientacaoDoCivil_IgualAoCivil()
        {
            var r = CalcularSoVante("PS-2", azimute: 344.58337);

            // SECUNDARIA02 Adjusted Coordinates.trv e Raw Closure.trv (erro 18,3 mm, 1:17 671, perímetro 323,4226).
            Igual(P("B00", 725341.956971, 7704239.123589, 678.213324), r.PontosCompensados[1]);
            Igual(P("B01", 725363.800988, 7704135.091409, 666.123333), r.PontosCompensados[2]);
            Assert.Equal(0.0183, r.ErroLinear, 4);
            Assert.InRange(r.PrecisaoDenominador, 17671.45 * 0.999, 17671.45 * 1.001); // Civil 1:17 671 (µm no erro)
            Assert.Equal(0.0063, Math.Abs(r.ErroCota), 4);
        }

        [Fact]
        public void Producao_ComMediasD9_DiferencaParaOCivilDeMilimetros()
        {
            // Produção: média das medições de ida e volta (D9). O Civil usa só a vante; a diferença é de milímetros,
            // muito abaixo da tolerância da PS (1:12 000 → 32 mm na PS-1).
            var (rede, estacoes) = Caderneta();
            var calculo = new CalculoRedePoligonal();
            calculo.RegistrarCalculoPrincipal(PpCivil, aprovada: true);

            var ps1 = CalculoPoligonalSecundariaService.Calcular(calculo, rede.Secundarias[0], estacoes, PpCivil, PerfilInstrumento.ClasseNbr(2));
            var civil = CalcularSoVante("PS-1");

            for (int k = 1; k <= 3; k++)
            {
                double d = Math.Sqrt(Math.Pow(ps1.PontosCompensados[k].X - civil.PontosCompensados[k].X, 2) + Math.Pow(ps1.PontosCompensados[k].Y - civil.PontosCompensados[k].Y, 2));
                Assert.InRange(d, 0.0, 0.005);
            }
            Assert.Contains("2 medições (D9)", ps1.Lances[0].Origem);
            Assert.Equal(calculo.VersaoPrincipal, ps1.VersaoPrincipalUsada);
            Assert.Equal(EstadoPoligonalEnum.NaoAprovada, calculo.EstadoSecundaria("PS-1")); // pendente de aceite do RT (D2)
        }

        [Fact]
        public void Servico_ComPrincipalNaoAprovada_LancaExcecao()
        {
            var (rede, estacoes) = Caderneta();
            var calculo = new CalculoRedePoligonal();
            calculo.RegistrarCalculoPrincipal(PpCivil, aprovada: false);

            Assert.Throws<PoligonalPrincipalNaoAprovadaException>(() =>
                CalculoPoligonalSecundariaService.Calcular(calculo, rede.Secundarias[1], estacoes, PpCivil, PerfilInstrumento.ClasseNbr(2)));
        }

        [Fact]
        public void PpRecalculadaDepoisDaPs_InvalidaAPs()
        {
            var (rede, estacoes) = Caderneta();
            var calculo = new CalculoRedePoligonal();
            calculo.RegistrarCalculoPrincipal(PpCivil, aprovada: true);
            CalculoPoligonalSecundariaService.Calcular(calculo, rede.Secundarias[1], estacoes, PpCivil, PerfilInstrumento.ClasseNbr(2));

            var outraPp = PpCivil.Select(p => P(p.Nome, p.X + (p.Nome == "M02" ? 0.003 : 0), p.Y, p.Z)).ToList();
            var invalidadas = calculo.RegistrarCalculoPrincipal(outraPp, aprovada: true);

            Assert.Equal("PS-2", Assert.Single(invalidadas));
            Assert.Equal(EstadoPoligonalEnum.Invalidada, calculo.EstadoSecundaria("PS-2"));
        }

        [Fact]
        public void Sintetica_ComOrientacaoNaChegada_DistribuiOErroAngularEAprova()
        {
            // Quadrado 100 m: A(0,0) → B(0,100) → C(100,100), ré R a sul de A, chegada C orientada por D(100,0).
            // Ângulos medidos com +6″ no total (2″ em cada um dos 3): erro angular +6″, distribuído −2″ por ângulo.
            double s = 2.0 / 3600.0;
            var entrada = new EntradaPoligonalApoiada
            {
                Nome = "PS-X",
                Tipo = TipoPoligonalDetectadaEnum.ApoiadaEmDoisPontos,
                Partida = P("A", 0, 0, 10),
                NomeRe = "R",
                AzimutePartidaReGraus = 180.0,
                Lances = new[]
                {
                    new ObservacaoLance("A", "B", 180.0 + s, 100.0, 1.0, "t"),
                    new ObservacaoLance("B", "C", 270.0 + s, 100.0, 1.0, "t")
                },
                Chegada = P("C", 100, 100, 12),
                OrientacaoChegada = new OrientacaoNaChegada(270.0 + s, P("D", 100, 0, 0)),
                Tolerancias = ParametrosTolerancia.PoligonalSecundariaPS
            };

            var r = CalculadoraPoligonalApoiada.Calcular(entrada);

            Assert.True(r.FechamentoAngularVerificavel);
            Assert.Equal(6.0, r.ErroAngularSegundos!.Value, 6);
            Assert.True(r.AngularDentro);
            Assert.True(r.Aprovada);
            Assert.Equal(0.0, r.ErroLinear, 6);
            Assert.Equal(0.0, r.PontosCompensados[1].X, 6);
            Assert.Equal(100.0, r.PontosCompensados[1].Y, 6);
        }
    }
}
