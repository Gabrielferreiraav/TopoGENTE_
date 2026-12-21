using System.Collections.Generic;
using TopoGente.Core.Entities;
using TopoGente.Core.Services;
using Xunit;

namespace TopoGente.Test
{
    /// <summary>T5: o classificador só trata como lance de poligonal as vantes da sequência em cálculo.</summary>
    public class ClassificadorLancesForaDoCalculoTests
    {
        private static Estacao Estacao(string nome, string re, string vante)
        {
            var e = new Estacao { Nome = nome };
            e.AdicionarVisada(new LeituraEstacaoTotal { EstacaoOcupada = nome, PontoVisado = re, Purpose = "re" });
            e.AdicionarVisada(new LeituraEstacaoTotal { EstacaoOcupada = nome, PontoVisado = vante, Purpose = "vante" });
            return e;
        }

        private static MetadadosCenario Metadados(params string[] lancesFora) => new()
        {
            NomeRe = "R",
            SequenciaEstacoesSelecionadas = new List<string> { "A", "B", "C", "A" },
            LancesForaDoCalculo = new List<string>(lancesFora)
        };

        [Fact]
        public void VanteDeOutraPoligonalDetectada_ViraIrradiacaoSemRuptura()
        {
            // A visa B (PP) e, na mesma estação, X1 marcada "V" (1º lance de uma PS detectada).
            var a = Estacao("A", "R", "B");
            a.AdicionarVisada(new LeituraEstacaoTotal { EstacaoOcupada = "A", PontoVisado = "X1", Purpose = "vante" });
            var estacoes = new List<Estacao> { a, Estacao("B", "A", "C"), Estacao("C", "B", "A") };

            new ClassificadorGrafo().ClassificarArestasGrafo(estacoes, Metadados(ClassificadorGrafo.ChaveLance("A", "X1")));

            var leituras = new List<LeituraEstacaoTotal>(a.Leituras);
            Assert.Equal(TipoLeitura.Poligonal, leituras[1].Tipo);
            Assert.Equal(TipoLeitura.Irradiacao, leituras[2].Tipo);
        }

        [Fact]
        public void VanteForaDaSequenciaENaoDetectada_ContinuaRupturaTopologica()
        {
            var a = Estacao("A", "R", "B");
            a.AdicionarVisada(new LeituraEstacaoTotal { EstacaoOcupada = "A", PontoVisado = "X1", Purpose = "vante" });
            var estacoes = new List<Estacao> { a, Estacao("B", "A", "C"), Estacao("C", "B", "A") };

            var ex = Assert.Throws<DadosInsuficientesException>(() => new ClassificadorGrafo().ClassificarArestasGrafo(estacoes, Metadados()));
            Assert.StartsWith("Caderneta inconsistente", ex.Message);
        }

        [Fact]
        public void LanceDaSequencia_NaListaDeFora_ContinuaPoligonal()
        {
            // Lista inconsistente (lance da própria sequência marcado como de fora): a sequência prevalece.
            var a = Estacao("A", "R", "B");
            var estacoes = new List<Estacao> { a, Estacao("B", "A", "C"), Estacao("C", "B", "A") };

            new ClassificadorGrafo().ClassificarArestasGrafo(estacoes, Metadados(ClassificadorGrafo.ChaveLance("A", "B")));

            Assert.Equal(TipoLeitura.Poligonal, new List<LeituraEstacaoTotal>(a.Leituras)[1].Tipo);
        }
    }
}
