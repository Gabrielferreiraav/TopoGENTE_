using System.Linq;
using FluentAssertions;
using TopoGente.Core.Entities;
using TopoGente.Core.Strategies;
using TopoGente.Test.Builders;
using Xunit;

namespace TopoGente.Test
{
    /// <summary>
    /// Task 4: na poligonal enquadrada o erro de fechamento altimétrico é distribuído proporcionalmente à
    /// distância acumulada (NBR 13133:2021, 5.5.2.12), como na fechada; antes era dividido igualmente por lance.
    /// </summary>
    public class EnquadradaAltimetriaProporcionalTests
    {
        // Lances de 50, 300 e 50 m em linha reta; cota bruta de chegada 0.000, conhecida −0.030: erro = +30 mm.
        private static ResultadoCompensacaoDTO Compensar() =>
            new CompensacaoEnquadradaStrategy().Compensar(new PoligonalTestBuilder()
                .ComoEnquadrada("E0", (0, 0, 0), "E3", (400, 0, -0.030), azimutePartida: 270.0)
                .ComAzimuteChegada(270.0)
                .ComEstacao("E0", hi: 0).VisandoVante("E1", anguloHz: 180, distanciaInclinada: 50, anguloVt: 90, hp: 0)
                .ComEstacao("E1", hi: 0).VisandoVante("E2", anguloHz: 180, distanciaInclinada: 300, anguloVt: 90, hp: 0)
                .ComEstacao("E2", hi: 0).VisandoVante("E3", anguloHz: 180, distanciaInclinada: 50, anguloVt: 90, hp: 0)
                .BuildDto());

        [Fact]
        public void CorrecaoDeCota_ProporcionalADistanciaAcumulada()
        {
            var r = Compensar();

            r.AprovadoNorma.Should().BeTrue();
            r.ErroAltimetrico.Should().BeApproximately(0.030, 1e-9);
            // E1 a 50 m: −30 · 50/400 = −3.75 mm (igual por lance daria −10 mm)
            r.PoligonalCompensada[1].Z.Should().BeApproximately(-0.00375, 1e-9);
            // E2 a 350 m: −30 · 350/400 = −26.25 mm (igual por lance daria −20 mm)
            r.PoligonalCompensada[2].Z.Should().BeApproximately(-0.02625, 1e-9);
            r.PoligonalCompensada[3].Z.Should().BeApproximately(-0.030, 1e-9, "a chegada fecha na cota conhecida");
        }

        [Fact]
        public void Memorial_InformaORateioDeCotaAplicado()
        {
            var rateio = Compensar().Memorial!.Ajustamento.RateioVertices;

            rateio.Select(v => v.CorrecaoZMilimetros).Should().Equal(
                new[] { 0.0, -3.75, -26.25, -30.0 }, (a, b) => System.Math.Abs(a - b) < 1e-6);
        }
    }
}
