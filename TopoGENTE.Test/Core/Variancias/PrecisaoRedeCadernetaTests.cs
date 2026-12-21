using System;
using System.Collections.Generic;
using System.Linq;
using TopoGente.Core.Entities;
using TopoGente.Core.Services;
using TopoGente.Infrastructure.Adapters.Leitores;
using TopoGente.Test.Builders;
using Xunit;
using Xunit.Abstractions;

namespace TopoGente.Test
{
    /// <summary>Precisão dos vértices da rede real (PP + PS-1 + PS-2), perfil nominal da classe 2.</summary>
    public class PrecisaoRedeCadernetaTests
    {
        private readonly ITestOutputHelper _saida;
        public PrecisaoRedeCadernetaTests(ITestOutputHelper saida) => _saida = saida;

        internal static ResultadoPrecisaoRede Calcular()
        {
            var estacoes = new LeitorFbk().Ler(CadernetasReais.Linhas("cadernetadecampo.FBK"));
            var rede = DetectorRedePoligonal.Detectar(estacoes);
            var pp = ReferenciaCivil3D.CoordenadasAjustadas("PRINCIPAL");
            var calc = new CalculoRedePoligonal();
            calc.RegistrarCalculoPrincipal(pp, aprovada: true);
            var perfil = PerfilInstrumento.ClasseNbr(2);
            var ps = ProcessadorSecundarias.Processar(calc, rede, new[] { "PS-1", "PS-2" }, estacoes, pp, perfil,
                FinalidadeLevantamentoEnum.LevantamentoNbr13133, Array.Empty<AceiteRegistrado>());
            return PrecisaoRedePoligonal.Calcular(rede, rede.Principal!.Estacoes, estacoes, pp,
                ps.Calculadas.Select(c => (c.Detectada, c.Resultado)), perfil, null);
        }

        [Fact]
        public void RedeReal_ImprimeEConfere()
        {
            var r = Calcular();
            foreach (var v in r.Principal.Concat(r.Secundarias.SelectMany(kv => kv.Value)))
                _saida.WriteLine($"{v.Nome}: σE {v.SigmaEMm:0.0} σN {v.SigmaNMm:0.0} σ2D {v.Sigma2DMm:0.0} σZ {v.SigmaZMm:0.0} ({v.SentidoPlanimetria}/{v.SentidoAltimetria})");
            foreach (var a in r.Avisos) _saida.WriteLine("AVISO " + a);

            Assert.Empty(r.Avisos);
            Assert.Equal(new[] { "M02", "M03", "M00" }, r.Principal.Select(v => v.Nome));
            Assert.Equal(new[] { "A00", "A01", "A02" }, r.Secundarias["PS-1"].Select(v => v.Nome));
            Assert.Equal(new[] { "B00", "B01" }, r.Secundarias["PS-2"].Select(v => v.Nome));

            var pp = r.Principal.ToDictionary(v => v.Nome);
            // Fechada orientada pelo AZ para M00 (último vértice): M02 sai melhor da partida; M03 e M00, da chegada.
            Assert.Equal(SentidoPropagacaoEnum.DaPartida, pp["M02"].SentidoPlanimetria);
            Assert.Equal(SentidoPropagacaoEnum.DaChegada, pp["M03"].SentidoPlanimetria);
            Assert.Equal(SentidoPropagacaoEnum.DaChegada, pp["M00"].SentidoPlanimetria);
            Assert.True(pp["M03"].Sigma2DMm > pp["M02"].Sigma2DMm && pp["M03"].Sigma2DMm > pp["M00"].Sigma2DMm); // o mais longe das duas pontas

            // PS-1 sem ângulo de fechamento: planimetria só da partida, crescendo; nunca mais precisa que M00.
            var ps1 = r.Secundarias["PS-1"];
            Assert.All(ps1, v => Assert.Equal(SentidoPropagacaoEnum.DaPartida, v.SentidoPlanimetria));
            Assert.True(ps1[0].Sigma2DMm < ps1[1].Sigma2DMm && ps1[1].Sigma2DMm < ps1[2].Sigma2DMm);
            Assert.All(ps1, v => Assert.True(v.Sigma2DMm > pp["M00"].Sigma2DMm));

            // Ordem de grandeza: classe 2 (5", 2 mm + 2 ppm) em lances de 90–350 m → milímetros a poucos centímetros.
            Assert.All(r.Principal.Concat(r.Secundarias.SelectMany(kv => kv.Value)), v => Assert.InRange(v.Sigma2DMm, 0.5, 50));
        }
    }
}
