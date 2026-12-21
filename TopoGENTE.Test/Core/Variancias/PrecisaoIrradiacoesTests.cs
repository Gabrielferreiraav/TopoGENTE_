using System;
using System.Collections.Generic;
using TopoGente.Core.Entities;
using TopoGente.Core.Services;
using TopoGente.Core.Utilities;
using Xunit;

namespace TopoGente.Test
{
    /// <summary>σ de cada ponto irradiado (NBR 13133:2021, 5.6.7; Anexo E.1 e F.3), somado o σ da estação.</summary>
    public class PrecisaoIrradiacoesTests
    {
        private static readonly PerfilInstrumento Classe2 = PerfilInstrumento.ClasseNbr(2);

        private static LeituraEstacaoTotal Leitura(string est, string vis, double hz, double z, double di) =>
            new() { EstacaoOcupada = est, PontoVisado = vis, AnguloHorizontal = hz, AnguloVertical = z, DistanciaInclinada = di };

        /// <summary>Estação E (0,0), ré R a 100 m ao norte, ponto P irradiado a 80 m, 90° à direita da ré (leste).</summary>
        private static (PontoCoordenada P, Dictionary<string, PontoCoordenada> V) Cenario(bool reMedida = true)
        {
            var e = new PontoCoordenada { Nome = "E", X = 0, Y = 0, EhPontoPoligonal = true };
            var r = new PontoCoordenada { Nome = "R", X = 0, Y = 100, EhPontoPoligonal = true };
            var p = new PontoCoordenada
            {
                Nome = "P", X = 80, Y = 0,
                LeituraOrigem = Leitura("E", "P", 90, 90, 80),
                LeituraReOrigem = reMedida ? Leitura("E", "R", 0, 90, 100) : Leitura("E", "R", 0, 0, 0)
            };
            var v = new Dictionary<string, PontoCoordenada>(StringComparer.OrdinalIgnoreCase) { ["E"] = e, ["R"] = r };
            return (p, v);
        }

        private static ResultadoPrecisaoRede Rede => new() { Partida = "M", RePartida = "N" };

        [Fact]
        public void UmaMedicao_SomaEstacaoOrientacaoAnguloEDistancia()
        {
            var (p, v) = Cenario();
            var sEst = new SigmaPonto(3, 4, 5);
            var sRe = new SigmaPonto(6, 2, 7);
            var sigmas = new Dictionary<string, SigmaPonto>(StringComparer.OrdinalIgnoreCase) { ["E"] = sEst, ["R"] = sRe };

            var s = PrecisaoIrradiacoes.Ponto(p, v, sigmas, Rede, Classe2)!;

            // Mesmo cálculo, peça por peça (n = 1).
            double sAzRe = PropagacaoPrecisaoPoligonal.SigmaAzimuteSegundos(v["E"], v["R"], sEst, sRe);
            double sI = ModeloErroAPriori.SigmaAnguloHorizontalSegundos(Classe2, 1, 100, 80, 90, 90, 90);
            double sDh = ModeloErroAPriori.SigmaDistanciaHorizontalMm(80, 90,
                ModeloErroAPriori.SigmaDistanciaInclinadaMm(Classe2, 80, 1), ModeloErroAPriori.SigmaZenitalSegundos(Classe2, 1));
            double sDn = ModeloErroAPriori.SigmaDesnivelMm(Classe2, 80, 90, 1);
            var esperado = PropagacaoPrecisaoPoligonal.Passo(v["E"], p, 80, sEst, Math.Sqrt(sAzRe * sAzRe + sI * sI), sDh, sDn);

            Assert.Equal(esperado.SigmaEMm, s.SigmaEMm, 9);
            Assert.Equal(esperado.SigmaNMm, s.SigmaNMm, 9);
            Assert.Equal(esperado.SigmaZMm, s.SigmaZMm, 9);
            // Ponto a leste: σE vem da distância (≥ σE da estação), σN do azimute; a cota soma o σ da estação.
            Assert.True(s.SigmaEMm > sEst.SigmaEMm && s.SigmaNMm > sEst.SigmaNMm && s.SigmaZMm > sEst.SigmaZMm);
        }

        [Fact]
        public void OrientacaoPelaPartida_NaoSomaErroDeAzimuteDaRe()
        {
            var (p, v) = Cenario();
            var sigmas = new Dictionary<string, SigmaPonto>(StringComparer.OrdinalIgnoreCase)
            {
                ["E"] = SigmaPonto.Zero, ["R"] = new SigmaPonto(20, 20, 0)
            };
            var pelaRe = PrecisaoIrradiacoes.Ponto(p, v, sigmas, Rede, Classe2)!;
            p.OrientadaPelaPartida = true;
            var pelaPartida = PrecisaoIrradiacoes.Ponto(p, v, sigmas, Rede, Classe2)!;

            Assert.True(pelaPartida.SigmaNMm < pelaRe.SigmaNMm);           // σ da ré (20 mm a 100 m) pesa no transversal
            Assert.Equal(pelaPartida.SigmaEMm, pelaRe.SigmaEMm, 1);       // o longitudinal é a distância, igual
        }

        [Fact]
        public void SemReOuSemSigmaDaEstacao_NaoInventaPrecisao()
        {
            var (p, v) = Cenario();
            var sigmas = new Dictionary<string, SigmaPonto>(StringComparer.OrdinalIgnoreCase) { ["R"] = SigmaPonto.Zero };
            Assert.Null(PrecisaoIrradiacoes.Ponto(p, v, sigmas, Rede, Classe2));   // estação sem σ

            sigmas["E"] = SigmaPonto.Zero;
            p.LeituraReOrigem = null;
            Assert.Null(PrecisaoIrradiacoes.Ponto(p, v, sigmas, Rede, Classe2));   // sem ré que oriente
        }

        [Fact]
        public void ReSoComDirecao_UsaADistanciaDaVanteNaCentragem()
        {
            var (p, v) = Cenario(reMedida: false);
            var sigmas = new Dictionary<string, SigmaPonto>(StringComparer.OrdinalIgnoreCase) { ["E"] = SigmaPonto.Zero, ["R"] = SigmaPonto.Zero };

            var s = PrecisaoIrradiacoes.Ponto(p, v, sigmas, Rede, Classe2);

            Assert.NotNull(s);
            Assert.InRange(s!.Sigma2DMm, 1, 20);
        }
    }
}
