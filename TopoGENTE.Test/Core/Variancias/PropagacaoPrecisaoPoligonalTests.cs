using System;
using System.Collections.Generic;
using System.Linq;
using TopoGente.Core.Entities;
using TopoGente.Core.Services;
using Xunit;

namespace TopoGente.Test
{
    /// <summary>
    /// Propagação simplificada das precisões dos vértices (NBR 13133:2021, 5.6.7, Anexos E, F e L).
    /// Oráculos: exemplo E.2 (ponto visado) e F.4 (cota) da própria norma.
    /// </summary>
    public class PropagacaoPrecisaoPoligonalTests
    {
        private static PontoCoordenada P(string n, double x, double y) => new() { Nome = n, X = x, Y = y };

        [Fact]
        public void ExemploE2_AzimuteDaRe_60_1Segundos()
        {
            var estacao = P("E", 0, 0);
            var re = P("R", 67.455, 80.042);

            double s = PropagacaoPrecisaoPoligonal.SigmaAzimuteSegundos(estacao, re, new SigmaPonto(21, 24, 0), new SigmaPonto(22, 19, 0));

            Assert.Equal(60.1, s, 1);
        }

        /// <summary>
        /// E.2 da norma: o resultado impresso (σX 21,2 mm, σY 24,2 mm) só sai com DH em metros no termo do azimute
        /// (50,317 em vez de 50 317 mm) — erro de unidade do exemplo. Com unidades coerentes, 63" a 50 m deslocam o ponto
        /// 50,317 × 63 / 206 265 ≈ 15,4 mm na transversal, e o resultado é 24,2 e 26,2 mm. O programa usa a fórmula com
        /// unidades coerentes; o σ do azimute da ré do mesmo exemplo (60,1") confere com a norma.
        /// </summary>
        [Fact]
        public void ExemploE2_PontoVisado_ComUnidadesCoerentes()
        {
            // Az = 139°04'52", DH = 50,317 m, σDH = 4,3 mm, σAz = √(60,1² + 18,9²) = 63".
            double az = (139 + 4 / 60.0 + 52 / 3600.0) * Math.PI / 180.0;
            var estacao = P("E", 0, 0);
            var vante = P("V", 50.317 * Math.Sin(az), 50.317 * Math.Cos(az));
            double sAz = Math.Sqrt(60.1 * 60.1 + 18.9 * 18.9);

            var s = PropagacaoPrecisaoPoligonal.Passo(estacao, vante, 50.317, new SigmaPonto(21, 24, 0), sAz, 4.3, 0);

            Assert.Equal(63.0, sAz, 0);
            Assert.Equal(24.2, s.SigmaEMm, 1);
            Assert.Equal(26.2, s.SigmaNMm, 1);

            // Reproduz o número impresso na norma só com a DH em metros no termo do azimute (o erro do exemplo).
            var comoNaNorma = PropagacaoPrecisaoPoligonal.Passo(estacao, vante, 50.317 / 1000.0, new SigmaPonto(21, 24, 0), sAz, 4.3, 0);
            Assert.Equal(21.2, comoNaNorma.SigmaEMm, 1);
            Assert.Equal(24.2, comoNaNorma.SigmaNMm, 1);
        }

        [Fact]
        public void ExemploF4_Cota_23_2mm()
        {
            // σHI = 23 mm; σDN² = 8 mm² (alturas de 2 mm) + (cos Z·σDI)² + (DI·sen Z·σZ/ρ)², DI 26,479 m, Z 90°03'11", σDI 2 mm, σZ 5".
            double z = (90 + 3 / 60.0 + 11 / 3600.0) * Math.PI / 180.0;
            double sDn = Math.Sqrt(8 + Math.Pow(Math.Cos(z) * 2, 2) + Math.Pow(26479 * Math.Sin(z) * 5 / ModeloErroAPriori.Rho, 2));

            var s = PropagacaoPrecisaoPoligonal.Passo(P("E", 0, 0), P("V", 26, 0), 26.479, new SigmaPonto(0, 0, 23), 0, 0, sDn);

            Assert.Equal(23.2, s.SigmaZMm, 1);
        }

        /// <summary>Quadrado fechado de 100 m, base A orientada pela ré D (último vértice), observações iguais.</summary>
        private static EntradaPropagacaoPrecisao Quadrado(bool comChegada = true)
        {
            var c = new Dictionary<string, PontoCoordenada>(StringComparer.OrdinalIgnoreCase)
            {
                ["A"] = P("A", 0, 0), ["B"] = P("B", 0, 100), ["C"] = P("C", 100, 100), ["D"] = P("D", 100, 0)
            };
            var pr = new PrecisaoObservacao(10, 3, 5);
            var seq = new[] { "A", "B", "C", "D", "A" };
            var lances = seq.Zip(seq.Skip(1), (de, para) => new ObservacaoLance(de, para, 90, 100, 0, "t", pr)).ToList();
            return new EntradaPropagacaoPrecisao
            {
                Sequencia = seq,
                Lances = lances,
                RePartida = comChegada ? "D" : "X",
                Coordenadas = comChegada ? c : new Dictionary<string, PontoCoordenada>(c, StringComparer.OrdinalIgnoreCase) { ["X"] = P("X", 100, -50) },
                Apoios = new Dictionary<string, SigmaPonto>(StringComparer.OrdinalIgnoreCase)
                {
                    ["A"] = SigmaPonto.Zero, ["D"] = SigmaPonto.Zero, ["X"] = SigmaPonto.Zero
                }
            };
        }

        [Fact]
        public void Fechada_PropagaNosDoisSentidos_EAdotaOMaisPreciso()
        {
            var r = PropagacaoPrecisaoPoligonal.Propagar(Quadrado()).ToDictionary(v => v.Nome);

            Assert.Equal(new[] { "B", "C", "D" }, r.Keys);
            // B sai mais preciso da partida (1 passo); D sai mais preciso da chegada (1 passo, azimute = orientação).
            Assert.Equal(SentidoPropagacaoEnum.DaPartida, r["B"].SentidoPlanimetria);
            Assert.Equal(SentidoPropagacaoEnum.DaChegada, r["D"].SentidoPlanimetria);
            // D a um passo da base pela orientação: só a distância (σ 3 mm na direção do lance) entra.
            Assert.Equal(3.0, r["D"].Sigma2DMm, 6);
            Assert.True(r["B"].Sigma2DMm > 3.0); // o ângulo na partida entra
            Assert.True(r["C"].Sigma2DMm > r["B"].Sigma2DMm);
            // Cota: B e D a um desnível da base (5 mm); C a dois (√50).
            Assert.Equal(5.0, r["B"].SigmaZMm, 6);
            Assert.Equal(5.0, r["D"].SigmaZMm, 6);
            Assert.Equal(Math.Sqrt(50), r["C"].SigmaZMm, 6);
        }

        [Fact]
        public void SemOrientacaoNaChegada_PlanimetriaSoDaPartida_CotaNosDoisSentidos()
        {
            // Laço sem ângulo de fechamento (como a PS-1): a ré da partida não é o último vértice.
            var r = PropagacaoPrecisaoPoligonal.Propagar(Quadrado(comChegada: false)).ToDictionary(v => v.Nome);

            Assert.All(r.Values, v => Assert.Equal(SentidoPropagacaoEnum.DaPartida, v.SentidoPlanimetria));
            Assert.True(r["D"].Sigma2DMm > r["C"].Sigma2DMm); // cresce até o fim
            Assert.Equal(SentidoPropagacaoEnum.DaChegada, r["D"].SentidoAltimetria);
            Assert.Equal(5.0, r["D"].SigmaZMm, 6);
        }

        [Fact]
        public void ApoioComSigma_SecundariaNuncaMaisPrecisaQueAPrincipal()
        {
            // Mesma geometria, partida com σ 10 mm (vértice da principal): todos os vértices ficam acima de 10 mm.
            var e = Quadrado(comChegada: false) with
            {
                Apoios = new Dictionary<string, SigmaPonto>(StringComparer.OrdinalIgnoreCase)
                {
                    ["A"] = new SigmaPonto(10, 10, 10), ["X"] = new SigmaPonto(10, 10, 10)
                }
            };
            var r = PropagacaoPrecisaoPoligonal.Propagar(e);

            Assert.All(r, v => Assert.True(v.SigmaEMm > 10 && v.SigmaNMm > 10 && v.SigmaZMm > 10, v.ToString()));
        }
    }
}
