using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using TopoGente.Core.Entities;
using TopoGente.Core.Services;
using TopoGENTE.Infrastructure.Adapters;
using Xunit;

namespace TopoGente.Test.MDT
{
    /// <summary>
    /// Integração motor → <see cref="EntradaMdt"/> → adaptador de triangulação real, com cadernetas reais e sem WPF.
    /// Fixa o contrato do que chega ao MDT: só poligonal compensada, cotas compensadas, reocupação e pontos
    /// medidos duas vezes uma única vez (Task 5: a reocupação da partida nunca entra duas vezes).
    /// </summary>
    public class MotorParaMdtIntegracaoTests
    {
        /// <summary>
        /// Perfil frouxo só para compensar a 121377 (69.84" e 1:10 192) e exercitar os nomes repetidos no MDT.
        /// Ta = 3 · 30" · √4 + 10" = 190"; linear L/5000.
        /// </summary>
        private static readonly ParametrosTolerancia Frouxo = ParametrosTolerancia.PoligonalPrincipalPP with
        {
            PrecisaoInstrumentoP = 30.0,
            DenominadorPrecisaoLinear = 5000
        };

        private static (ResultadoLevantamento Resultado, EntradaMdt Entrada) Montar(string fbk, bool usarRe, double az, ParametrosTolerancia? tol = null,
            IEnumerable<DecisaoExclusaoMedicao>? decisoes = null)
        {
            var (resultado, _) = FormatadorRelatorioPoligonalTests.Processar(fbk, "E1", "E4", usarRe, az, tol, decisoes);
            return (resultado, EntradaMdt.Montar(resultado, ParametrosTolerancia.LimiteNomeRepetidoPadraoMetros));
        }

        private static (int Vertices, int Triangulos) Triangular(EntradaMdt entrada)
        {
            using var adaptador = new RichFeatureTinfourAdapter();
            var (v, t) = adaptador.GenerateBaseDelaunayMesh(entrada.Vertices, [], EntradaMdt.ToleranciaCoincidenciaMetros);
            return (v.Length, t.Length);
        }

        [Fact]
        public void Caderneta113503_Compensada_ReocupacaoUmaVez_ETriangulaSemErro()
        {
            var (resultado, entrada) = Montar("113503.FBK", true, 0.0);

            entrada.Permitida.Should().BeTrue();
            entrada.CoincidentesForaDoMdt.Should().Be(1, "a reocupação de E1 no fechamento");
            entrada.MedidosDuasVezesForaDoMdt.Should().Be(0);
            entrada.Vertices.Should().HaveCount(resultado.TodosOsPontos.Count - 1);
            entrada.Vertices.Count(v => resultado.TodosOsPontos[v.Id].Nome == "E1").Should().Be(1);

            var (nv, nt) = Triangular(entrada);
            nv.Should().Be(entrada.Vertices.Length, "nenhum vértice coincidente deve chegar ao adaptador");
            nt.Should().BeGreaterThan(0);
        }

        [Fact]
        public void Caderneta113503_VerticesTemAsCotasCompensadas_NaoAsBrutas()
        {
            var (resultado, entrada) = Montar("113503.FBK", true, 0.0);

            var p1Compensado = resultado.Poligonal.Single(p => p.Nome == "P1");
            var p1Bruto = resultado.PoligonalBruta.Single(p => p.Nome == "P1");
            var v = entrada.Vertices.Single(x => resultado.TodosOsPontos[x.Id].Nome == "P1");

            Math.Abs(p1Compensado.Z - p1Bruto.Z).Should().BeGreaterThan(0.001, "a compensação de cota muda P1 em −1.7 mm (cap. 3)");
            v.Z.Should().BeApproximately(p1Compensado.Z, 1e-9);
            v.X.Should().BeApproximately(p1Compensado.X, 1e-9);
            v.Y.Should().BeApproximately(p1Compensado.Y, 1e-9);
        }

        [Fact]
        public void Caderneta121377_NaoCompensada_NaoGeraMdt()
        {
            // Task 5: na poligonal não compensada a reocupação de E1 entraria duas vezes. Não há MDT nenhum.
            var (resultado, entrada) = Montar("121377.FBK", false, 340.0);

            resultado.AprovadoNorma.Should().BeFalse();
            entrada.Permitida.Should().BeFalse();
            entrada.MotivoRecusa.Should().Contain("não compensada");
            entrada.Vertices.Should().BeEmpty();
            entrada.NomesRepetidos.Ocorrencias.Should().NotBeEmpty("a numeração do desenho é feita mesmo sem MDT");
        }

        [Fact]
        public void Caderneta121377_Compensada_MedidosDuasVezesForaEPontosDiferentesDentro()
        {
            // T2b (D9): a recíproca de P1 em E1 → P1 é excluída e a aprovação espera a confirmação do usuário.
            var (pendente, _) = Montar("121377.FBK", false, 340.0, Frouxo);
            pendente.AprovadoNorma.Should().BeFalse("há exclusão de medição à espera de confirmação");
            pendente.PossuiExclusaoPendente.Should().BeTrue();
            var confirmacoes = pendente.LancesRedundantes.SelectMany(l => l.Grandezas)
                .Where(g => g.ChaveExclusao != null)
                .Select(g => new DecisaoExclusaoMedicao(g.ChaveExclusao!, DecisaoExclusaoEnum.Confirmada, "teste", new DateTime(2026, 12, 16)))
                .ToList();

            var (resultado, entrada) = Montar("121377.FBK", false, 340.0, Frouxo, confirmacoes);

            resultado.AprovadoNorma.Should().BeTrue("o perfil frouxo aceita os fechamentos da 121377 e a exclusão foi confirmada");
            entrada.Permitida.Should().BeTrue();
            entrada.MedidosDuasVezesForaDoMdt.Should().Be(2, "86 e 106");
            entrada.CoincidentesForaDoMdt.Should().Be(1, "a reocupação de E1");

            var nomes = entrada.Vertices.Select(v => resultado.TodosOsPontos[v.Id].NomeExibicao).ToList();
            nomes.Count(n => n == "86").Should().Be(1);
            nomes.Count(n => n == "106").Should().Be(1);
            nomes.Should().Contain(new[] { "74", "74 (2)", "73", "73 (2)" }, "pontos diferentes com o mesmo nome entram os dois");
            nomes.Count(n => n == "E1").Should().Be(1);

            var (nv, nt) = Triangular(entrada);
            nv.Should().Be(entrada.Vertices.Length);
            nt.Should().BeGreaterThan(0);
        }

        [Fact]
        public void NenhumParDeVerticesCoincide_NasDuasCadernetasCompensadas()
        {
            foreach (var entrada in new[] { Montar("113503.FBK", true, 0.0).Entrada, Montar("121377.FBK", false, 340.0, Frouxo).Entrada })
            {
                var porCelula = new Dictionary<(long, long), List<int>>();
                double tol = EntradaMdt.ToleranciaCoincidenciaMetros;
                foreach (var (v, i) in entrada.Vertices.Select((v, i) => (v, i)))
                {
                    var k = ((long)Math.Floor(v.X / tol), (long)Math.Floor(v.Y / tol));
                    for (long dx = -1; dx <= 1; dx++)
                        for (long dy = -1; dy <= 1; dy++)
                            if (porCelula.TryGetValue((k.Item1 + dx, k.Item2 + dy), out var vizinhos))
                                foreach (int j in vizinhos)
                                {
                                    var w = entrada.Vertices[j];
                                    Math.Sqrt((v.X - w.X) * (v.X - w.X) + (v.Y - w.Y) * (v.Y - w.Y))
                                        .Should().BeGreaterThan(tol, $"vértices {w.Id} e {v.Id} coincidem");
                                }
                    if (!porCelula.TryGetValue(k, out var lista)) porCelula[k] = lista = new List<int>();
                    lista.Add(i);
                }
            }
        }
    }
}
