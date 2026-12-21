using System;
using System.Linq;
using TopoGente.Core.Entities;
using TopoGente.Infrastructure.Adapters.Leitores;
using TopoGente.Test.Builders;
using Xunit;

namespace TopoGente.Test
{
    /// <summary>
    /// Comando AZ do FBK: azimute conhecido que orienta a partida quando a ré não tem coordenada.
    /// Antes ele era ignorado, e a UI usava a leitura do limbo na ré (0,0003°) como azimute, o que girava
    /// todo o levantamento da caderneta cadernetadecampo.FBK em cerca de 15°25'.
    /// </summary>
    public class LeitorFbkAzimuteTests
    {
        private const string CadernetaPpPs = "cadernetadecampo.FBK";

        [Fact]
        public void Ler_CadernetaRealPpPs_LeTodasAsLinhasEOAzimuteDaPartida()
        {
            var leitor = new LeitorFbk();

            var estacoes = leitor.Ler(CadernetasReais.Linhas(CadernetaPpPs));

            // 12 STN, 12 BS e 1473 AD VA: nenhuma linha perdida, nenhum aviso.
            Assert.Equal(12, estacoes.Count);
            Assert.Equal(12 + 1473, estacoes.Sum(e => e.Leituras.Count));
            Assert.Empty(leitor.UltimosAvisos);
            Assert.True(leitor.UltimosPontosConhecidos.ContainsKey("M01"));

            var az = Assert.Single(leitor.UltimosAzimutesConhecidos);
            Assert.Equal("M01", az.De);
            Assert.Equal("M00", az.Para);
            Assert.Equal(344.5701889, az.AzimuteGraus, 7);
            Assert.Equal(3, az.LinhaArquivo);
        }

        [Fact]
        public void Factory_RepassaOsAzimutesDaCadernetaNoResultado()
        {
            var resultado = new LeituraArquivoFactory().ProcessarArquivoComResultado(
                FormatoArquivoEntrada.Fbk, CadernetasReais.Linhas(CadernetaPpPs));

            var az = AzimuteConhecido.Resolver(resultado.AzimutesConhecidos, "M01", "M00");
            Assert.NotNull(az);
            Assert.Equal(344.5701889, az!.AzimuteGraus, 7);
        }

        [Fact]
        public void Resolver_DirecaoDeclaradaNoSentidoInverso_SomaCentoEOitentaGraus()
        {
            var azimutes = new[] { new AzimuteConhecido("M00", "M01", 164.5701889, 3) };

            var az = AzimuteConhecido.Resolver(azimutes, "m01", "m00");

            Assert.NotNull(az);
            Assert.Equal("m01", az!.De);
            Assert.Equal("m00", az.Para);
            Assert.Equal(344.5701889, az.AzimuteGraus, 7);
            Assert.Equal(3, az.LinhaArquivo);
        }

        [Fact]
        public void Resolver_DirecaoNaoDeclarada_RetornaNulo()
        {
            var azimutes = new[] { new AzimuteConhecido("M01", "M00", 344.57, 3) };

            Assert.Null(AzimuteConhecido.Resolver(azimutes, "M01", "M02"));
            Assert.Null(AzimuteConhecido.Resolver(azimutes, "M01", null));
            Assert.Null(AzimuteConhecido.Resolver(null, "M01", "M00"));
        }

        [Fact]
        public void Ler_AzimuteSexagesimalSemDecDeg_ConverteParaGrausDecimais()
        {
            // Sem "UNIT ... DECDEG" vale o formato da configuração (padrão FBK: GGG.MMSS).
            var leitor = new LeitorFbk();

            leitor.Ler(new[]
            {
                "AZ \"M01\" \"M00\" 344.341268",
                "STN \"M01\" 1.545",
                "BS \"M00\" 0.0000"
            }, ConfiguracaoImportacao.PadraoFbk);

            var az = Assert.Single(leitor.UltimosAzimutesConhecidos);
            Assert.Equal(344.0 + 34.0 / 60.0 + 12.68 / 3600.0, az.AzimuteGraus, 6);
        }

        [Fact]
        public void Ler_MesmaDirecaoRepetidaComValorEquivalente_MantemUmaDeclaracaoEAvisaDuplicado()
        {
            var leitor = new LeitorFbk();

            leitor.Ler(new[]
            {
                "UNIT METER DECDEG",
                "AZ \"M01\" \"M00\" 344.5701889",
                "AZ \"M00\" \"M01\" 164.5701889",
                "STN \"M01\" 1.545"
            });

            Assert.Single(leitor.UltimosAzimutesConhecidos);
            Assert.Contains(leitor.UltimosAvisos, a => a.StartsWith("AZ DUPLICADO (linha 3)"));
        }

        [Fact]
        public void Ler_MesmaDirecaoComAzimuteDivergente_MantemOPrimeiroEAvisaConflito()
        {
            var leitor = new LeitorFbk();

            leitor.Ler(new[]
            {
                "UNIT METER DECDEG",
                "AZ \"M01\" \"M00\" 344.5701889",
                "AZ \"M01\" \"M00\" 344.5833700",
                "STN \"M01\" 1.545"
            });

            var az = Assert.Single(leitor.UltimosAzimutesConhecidos);
            Assert.Equal(344.5701889, az.AzimuteGraus, 7);
            var aviso = Assert.Single(leitor.UltimosAvisos, a => a.StartsWith("CONFLITO AZ (linha 3)"));
            Assert.Contains("47.5\"", aviso);
        }

        [Theory]
        [InlineData("AZ \"M01\" \"M00\" 360.5")]
        [InlineData("AZ \"M01\" \"M00\" -1")]
        [InlineData("AZ \"M01\" 344.57")]
        public void Ler_AzimuteInvalido_FalhaComNumeroDaLinha(string linhaAz)
        {
            var leitor = new LeitorFbk();

            var ex = Assert.Throws<FormatException>(() => leitor.Ler(new[] { "UNIT METER DECDEG", linhaAz }));

            Assert.Contains("Linha 2", ex.Message);
        }

        [Fact]
        public void Ler_NovaLeitura_DescartaAzimutesDaLeituraAnterior()
        {
            var leitor = new LeitorFbk();
            leitor.Ler(new[] { "UNIT METER DECDEG", "AZ \"M01\" \"M00\" 344.57", "STN \"M01\" 1.5" });

            leitor.Ler(new[] { "UNIT METER DECDEG", "STN \"M01\" 1.5" });

            Assert.Empty(leitor.UltimosAzimutesConhecidos);
        }
    }
}
