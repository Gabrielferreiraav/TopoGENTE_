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
    /// T7/T11: cálculo da PS a partir da PP. Oráculo: Civil 3D, arquivos em readme/POLIGONAIS lidos por
    /// <see cref="ReferenciaCivil3D"/>. Como em D1, a PP do Civil entra como dado fixo e as observações são as que o
    /// Civil usou (só a vante; conferidas com o .lsi), para comparar só o algoritmo.
    /// </summary>
    public class CalculoPoligonalSecundariaTests
    {
        // PRINCIPAL Adjusted Coordinates.trv: a PP do Civil entra como apoio fixo.
        private static readonly List<PontoCoordenada> PpCivil = ReferenciaCivil3D.CoordenadasAjustadas("PRINCIPAL");

        private static readonly Dictionary<string, string> ArquivoCivil = new() { ["PS-1"] = "SECUNDARIA01", ["PS-2"] = "SECUNDARIA02" };

        /// <summary>Compara os vértices compensados, a cota bruta/ajustada e o fechamento com os arquivos do Civil.</summary>
        private static void IgualAoCivil(ResultadoPoligonal r, string arquivo)
        {
            var civil = ReferenciaCivil3D.CoordenadasAjustadas(arquivo);
            foreach (var c in civil)
                Igual(c, r.PontosCompensados.First(p => p.Nome == c.Nome));

            // Vertical Adjustment.trv: cota bruta e ajustada de cada ponto, na ordem do caminhamento.
            var vertical = ReferenciaCivil3D.AjusteVertical(arquivo);
            Assert.Equal(r.PontosBrutos.Count, vertical.Count);
            for (int k = 0; k < vertical.Count; k++)
            {
                Assert.Equal(vertical[k].Ponto, r.PontosBrutos[k].Nome);
                Assert.Equal(vertical[k].Bruta, r.PontosBrutos[k].Z, 4);
                Assert.Equal(vertical[k].Ajustada, r.PontosCompensados[k].Z, 4);
            }

            // Raw Closure.trv: o Civil dá o erro com o sinal da correção (fixo − calculado); o nosso é calculado − fixo.
            var f = ReferenciaCivil3D.Fechamento(arquivo);
            Assert.Equal(-f.ErroLeste, r.ErroE, 4);
            Assert.Equal(-f.ErroNorte, r.ErroN, 4);
            Assert.Equal(-f.ErroCota, r.ErroCota, 4);
            Assert.Equal(f.ErroAbsoluto, r.ErroLinear, 4);
            Assert.Equal(f.Perimetro, r.Perimetro, 4);
            // Precisão = perímetro ÷ erro: 1 µm no erro já muda a unidade; compara com 0,1 %.
            Assert.InRange(r.PrecisaoDenominador, f.Precisao * 0.999, f.Precisao * 1.001);
        }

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

            IgualAoCivil(r, "SECUNDARIA01"); // erro 9,9 mm, cota 7,6 mm, perímetro 380,4302 m, 1:38 359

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
            // O Civil orientou a PS-2 pelo AZ M01 → M00 do .lsi (344,58337°), e não pelas coordenadas da PP.
            var az = ReferenciaCivil3D.Observacoes("SECUNDARIA02").Azimutes.Single(a => a.Em == "M01" && a.Para == "M00").Graus;
            var r = CalcularSoVante("PS-2", azimute: az);

            IgualAoCivil(r, "SECUNDARIA02"); // erro 18,3 mm, 1:17 671, perímetro 323,4226 m
        }

        [Theory]
        [InlineData("PS-1")]
        [InlineData("PS-2")]
        public void ObservacoesSoVante_IguaisAsDoLsiDoCivil(string ps)
        {
            // T11: o que tiramos da caderneta (ângulo ré → estação → vante e DH da vante) é o que o Civil usou.
            var r = CalcularSoVante(ps);
            var lsi = ReferenciaCivil3D.Observacoes(ArquivoCivil[ps]);
            var (rede, _) = Caderneta();
            var detectada = rede.Secundarias.Single(p => p.Nome == ps);

            for (int k = 0; k < r.Lances.Count; k++)
            {
                var l = r.Lances[k];
                string re = k == 0 ? detectada.Re! : r.Lances[k - 1].De;
                var angulo = lsi.Angulos.Single(a => a.De == re && a.Em == l.De && a.Para == l.Para);
                Assert.True(Math.Abs(angulo.Graus - l.AnguloHorizontalGraus) <= 0.000005,
                    $"{ps} ângulo {re} → {l.De} → {l.Para}: {l.AnguloHorizontalGraus:F5} × .lsi {angulo.Graus:F5}");
                var distancia = lsi.Distancias.Single(d => d.Em == l.De && d.Para == l.Para);
                Assert.Equal(distancia.Metros, l.DistanciaHorizontalM, 4);
            }
        }

        [Fact]
        public void LeitorDaReferencia_LeOsArquivosDoCivil()
        {
            Assert.Equal(new[] { "M01", "M02", "M03", "M00" }, PpCivil.Select(p => p.Nome));
            var f = ReferenciaCivil3D.Fechamento("SECUNDARIA01");
            Assert.Equal(38358.5719, f.Precisao, 4);
            Assert.Equal(-0.0076, f.ErroCota, 4);
            Assert.Equal(5, ReferenciaCivil3D.AjusteVertical("SECUNDARIA01").Count);
            Assert.Equal(4, ReferenciaCivil3D.Observacoes("SECUNDARIA01").Angulos.Count);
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
            Assert.Contains("média de 2 medições", ps1.Lances[0].Origem);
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
