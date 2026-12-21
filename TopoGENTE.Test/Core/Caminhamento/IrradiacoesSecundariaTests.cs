using System;
using System.Collections.Generic;
using System.Linq;
using TopoGente.Core.Entities;
using TopoGente.Core.Services;
using TopoGente.Core.Strategies;
using TopoGente.Core.Utilities;
using TopoGente.Infrastructure.Adapters.Leitores;
using TopoGente.Test.Builders;
using Xunit;

namespace TopoGente.Test
{
    /// <summary>
    /// T8: irradiações das estações da PS (A00…B01) só com a PS aprovada ou aceita pelo RT, a partir das coordenadas
    /// compensadas dela; cada ponto registra a poligonal de origem.
    /// </summary>
    public class IrradiacoesSecundariaTests
    {
        private static readonly AceiteResponsavelTecnico Aceite =
            new("Eng. Fulano de Tal", new DateTime(2026, 12, 17, 10, 30, 0), "Controles substitutos conferidos em campo.");

        private static readonly List<PontoCoordenada> Pp = ReferenciaCivil3D.CoordenadasAjustadas("PRINCIPAL");

        private sealed record Cenario(CalculoRedePoligonal Rede, List<Estacao> Estacoes, Dictionary<string, ResultadoPoligonal> Ps);

        private static Cenario Calcular(bool aceitar)
        {
            var estacoes = new LeitorFbk().Ler(CadernetasReais.Linhas("cadernetadecampo.FBK"));
            var deteccao = DetectorRedePoligonal.Detectar(estacoes);
            var rede = new CalculoRedePoligonal();
            rede.RegistrarCalculoPrincipal(Pp, aprovada: true);
            var ps = new Dictionary<string, ResultadoPoligonal>();
            foreach (var d in deteccao.Secundarias)
            {
                ps[d.Nome] = CalculoPoligonalSecundariaService.Calcular(rede, d, estacoes, Pp, PerfilInstrumento.ClasseNbr(2));
                if (aceitar && rede.Secundaria(d.Nome)!.PendenteAceiteRt) rede.RegistrarAceiteRt(d.Nome, Aceite);
            }
            return new Cenario(rede, estacoes, ps);
        }

        [Fact]
        public void PsPendenteDeAceite_Bloqueia()
        {
            var c = Calcular(aceitar: false);

            var ex = Assert.ThrowsAny<DadosInsuficientesException>(() =>
                IrradiacoesSecundariaService.Calcular(c.Rede, c.Ps["PS-1"], c.Estacoes, Pp));
            Assert.Contains("pendente de aceite", ex.Message);
        }

        [Fact]
        public void PsAceita_IrradiaDasEstacoesNovas_ComOrigem()
        {
            var c = Calcular(aceitar: true);

            var ps1 = IrradiacoesSecundariaService.Calcular(c.Rede, c.Ps["PS-1"], c.Estacoes, Pp);
            var ps2 = IrradiacoesSecundariaService.Calcular(c.Rede, c.Ps["PS-2"], c.Estacoes, Pp);

            Assert.Empty(ps1.Avisos);
            Assert.Empty(ps2.Avisos);
            Assert.Equal(3, ps1.OcupacoesUsadas); // A00, A01, A02
            Assert.Equal(2, ps2.OcupacoesUsadas); // B00, B01
            Assert.All(ps1.Pontos, p => Assert.Equal("PS-1", p.PoligonalOrigem));
            Assert.All(ps2.Pontos, p => Assert.Equal("PS-2", p.PoligonalOrigem));

            // Nenhuma visada a vértice da rede vira irradiação (lances, ré medida, chegada em M00/M02).
            var vertices = new HashSet<string>(Pp.Select(p => p.Nome).Concat(new[] { "A00", "A01", "A02", "B00", "B01" }));
            Assert.DoesNotContain(ps1.Pontos.Concat(ps2.Pontos), p => vertices.Contains(p.Nome));

            // Toda leitura das estações novas é ré, visada a vértice ou irradiação: nada se perde.
            int leituras = c.Estacoes.Where(e => new[] { "A00", "A01", "A02", "B00", "B01" }.Contains(e.Nome)).Sum(e => e.Leituras.Count);
            Assert.Equal(leituras, ps1.Pontos.Count + ps2.Pontos.Count + ps1.VisadasAVertices + ps2.VisadasAVertices + 5);
            Assert.Equal(PontosEsperados, ps1.Pontos.Count + ps2.Pontos.Count);
        }

        // Leituras das ocupações A00, A01, A02, B00 e B01 menos as 5 rés e as visadas a vértices (conta exata da caderneta).
        private const int PontosEsperados = 550;

        [Fact]
        public void Orientacao_VanteIrradiadaCaiNoVerticeCompensado()
        {
            // Conferência independente do sinal da orientação: a vante de cada estação nova, irradiada com a mesma
            // orientação da ré, tem de cair no vértice seguinte compensado (diferença do tamanho do fechamento, mm).
            var c = Calcular(aceitar: true);
            foreach (var (nome, ps) in c.Ps)
            {
                var v = ps.PontosCompensados.GroupBy(p => p.Nome).ToDictionary(g => g.Key, g => g.First()); // laço: M00 no início e no fim
                foreach (var p in Pp) v.TryAdd(p.Nome, p);
                for (int k = 1; k + 1 < ps.PontosCompensados.Count; k++)
                {
                    var est = ps.PontosCompensados[k];
                    var proximo = ps.PontosCompensados[k + 1];
                    var estacao = c.Estacoes.First(e => e.Nome == est.Nome);
                    var re = estacao.Leituras.First(l => l.Purpose == "re");
                    var vante = estacao.Leituras.First(l => l.PontoVisado == proximo.Nome && l.DistanciaInclinada > 0);
                    double az = GeometriaTopograficaHelper.CalcularAzimutePorCoordenadas(est.X, est.Y, v[re.PontoVisado].X, v[re.PontoVisado].Y);
                    var irr = GeometriaTopograficaHelper.CalcularPontoIrradiado(est, vante, az - re.AnguloHorizontal);
                    double d = Math.Sqrt(Math.Pow(irr.X - proximo.X, 2) + Math.Pow(irr.Y - proximo.Y, 2));
                    Assert.True(d < 0.02, $"{nome} {est.Nome} → {proximo.Nome}: {d * 1000:F1} mm");
                }
            }
        }

        [Fact]
        public void PpAlterada_DepoisDoCalculo_Bloqueia()
        {
            var c = Calcular(aceitar: true);
            var pp2 = Pp.Select(p => new PontoCoordenada { Nome = p.Nome, X = p.X + 0.01, Y = p.Y, Z = p.Z }).ToList();
            c.Rede.RegistrarCalculoPrincipal(pp2, aprovada: true);

            Assert.ThrowsAny<DadosInsuficientesException>(() =>
                IrradiacoesSecundariaService.Calcular(c.Rede, c.Ps["PS-2"], c.Estacoes, pp2));
        }
    }
}
