using System;
using System.Collections.Generic;
using FluentAssertions;
using TopoGente.Core.Entities;
using TopoGente.Core.Entities.Pericia;
using TopoGente.Core.Services;
using Xunit;

namespace TopoGente.Test
{
    public class FormatadorMemorialPericialServiceTests
    {
        private readonly FormatadorMemorialPericialService _formatador = new();

        [Fact]
        public void FormatarCapitulo1TrilhaTopologica_DeveGerarEstruturaAsciiEColunasAlinhadas()
        {
            // Arrange
            var trilha = new TrilhaTopologicaDto
            {
                ResumoClassificacaoGrafo = "Grafo de 3 estações físicas.",
                Estacoes = new List<RegistroCicloVidaEstacaoDto>
                {
                    new()
                    {
                        NomeEstacao = "E1",
                        NumeroSessao = 1,
                        AlturaInstrumento = 1.410,
                        Papel = PapelTopologicoEnum.EstacaoPartida,
                        PontoReReferencia = "E4",
                        TotalIrradiacoesVinculadas = 67,
                        LinhasArquivoOrigem = new List<int> { 5, 6, 7 },
                        Justificativa = "Marco inicial com visada de ré em E4"
                    },
                    new()
                    {
                        NomeEstacao = "E1",
                        NumeroSessao = 2,
                        AlturaInstrumento = 1.480,
                        Papel = PapelTopologicoEnum.FechamentoAnel,
                        PontoReReferencia = "E4",
                        TotalIrradiacoesVinculadas = 0,
                        LinhasArquivoOrigem = new List<int> { 140, 141 },
                        Justificativa = "Reocupação desmembrada por ΔHI (+0.0700 m)"
                    }
                },
                Homologos = new List<RegistroHomologoPericialDto>
                {
                    new()
                    {
                        NomePonto = "70",
                        EstacaoPrimeiraVisada = "E1",
                        OrdemPrimeiraVisada = 82,
                        EstacaoSegundaVisada = "E2",
                        OrdemSegundaVisada = 120,
                        AdotadoParaMdt = true,
                        Justificativa = "1ª Visada adotada para o MDT"
                    }
                },
                Sentinelas = new List<RegistroSentinelaDescartadaDto>
                {
                    new()
                    {
                        LinhaArquivo = 153,
                        ConteudoBruto = "TR 0",
                        MotivoDescarte = "Sentinela residual de encerramento de arquivo"
                    }
                }
            };

            // Act
            string texto = _formatador.FormatarCapitulo1TrilhaTopologica(trilha);

            // Assert: vocabulário de campo e colunas
            texto.Should().MatchRegex(@"1\.\s*ESTAÇÕES OCUPADAS", "o capítulo 1 deve ter título em linguagem de campo");
            texto.Should().Contain("Resumo: Grafo de 3 estações físicas.");
            texto.Should().MatchRegex(@"1\.1\s+Ocupações, na ordem da caderneta");
            texto.Should().MatchRegex(@"\|\s*Estação\s*\|\s*Ocupação\s*\|\s*AI \(m\)\s*\|\s*Função\s*\|\s*Ré\s*\|\s*Irradiações\s*\|\s*Linhas\s*\|\s*Observação",
                "a tabela deve usar AI (altura do instrumento) e Ocupação, termos do dia a dia");
            texto.Should().MatchRegex(@"\|\s*E1\s*\|\s*1ª\s*\|\s*1\.410\s*\|\s*Partida\s*\|\s*E4\s*\|\s*67\s*\|\s*5-7");
            texto.Should().MatchRegex(@"\|\s*E1\s*\|\s*2ª\s*\|\s*1\.480\s*\|\s*Reocupação \(fechamento\)\s*\|\s*E4\s*\|\s*0\s*\|\s*140-141");
            texto.Should().Contain("AI = altura do instrumento", "a abreviatura deve ter legenda");

            // A classificação depende do limite do projeto e fica nos blocos 4.2 e 4.3; aqui só a contagem.
            texto.Should().MatchRegex(@"1\.2\s+Nomes usados em mais de uma visada: 1\.");

            texto.Should().MatchRegex(@"1\.3\s+Linhas da caderneta ignoradas");
            texto.Should().MatchRegex(@"\|\s*153\s*\|\s*TR 0\s*\|\s*Sentinela residual de encerramento de arquivo");

            foreach (var jargao in new[] { "CAPÍTULO", "Homólogo", "HISTÓRICO OPERACIONAL", "Sessão" })
            {
                texto.Should().NotContain(jargao, "o capítulo 1 não deve usar jargão interno");
            }
        }

        [Fact]
        public void FormatarCapitulo2MemorialLances_DeveGerarObservacoesBrutasEReducoes()
        {
            // Arrange
            var memorialLances = new MemorialLancesDto
            {
                PerimetroTotal = 77.7960,
                Lances = new List<PassoLanceGeometricoDto>
                {
                    new()
                    {
                        OrdemLance = 1,
                        EstacaoOrigem = "E1",
                        EstacaoVante = "P1",
                        PontoRe = "E4",
                        AnguloHzGraus = 331.9444,
                        AnguloVGraus = 89.9444,
                        DistanciaInclinada = 35.6840,
                        AlturaInstrumento = 1.4100,
                        AlturaAlvo = 1.5800,
                        DistanciaHorizontal = 35.6840,
                        DeltaZ = -0.1354,
                        AzimuteVanteGraus = 310.9894,
                        DeltaEBruto = -26.9354,
                        DeltaNBruto = 23.4058,
                        CoordenadaEBruta = 721993.7766,
                        CoordenadaNBruta = 7702659.1928,
                        CoordenadaZBruta = 651.7986
                    }
                }
            };

            // Act
            string texto = _formatador.FormatarCapitulo2MemorialLances(memorialLances);

            // Assert: abreviaturas e fórmulas antes das tabelas
            texto.Should().MatchRegex(@"2\.\s*CÁLCULO LANCE A LANCE \(ANTES DA COMPENSAÇÃO\)");
            texto.IndexOf("Abreviaturas:", StringComparison.Ordinal).Should().BeLessThan(texto.IndexOf("2.1", StringComparison.Ordinal),
                "o leitor precisa da legenda antes de ler a tabela");
            texto.Should().Contain("DH = DI · sen Z");
            texto.Should().Contain("DN = DI · cos Z + AI − AP");

            texto.Should().MatchRegex(@"2\.1\s+Observações de campo e reduções");
            texto.Should().MatchRegex(@"\|\s*1\s*\|\s*E1 → P1\s*\|\s*E4\s*\|.*\|\s*35\.6840");

            texto.Should().MatchRegex(@"2\.2\s+Coordenadas calculadas, sem compensação");
            texto.Should().MatchRegex(@"\|\s*1\s*\|\s*P1\s*\|\s*-26\.9354\s*\|\s*\+23\.4058\s*\|\s*721993\.7766\s*\|\s*7702659\.1928\s*\|\s*651\.7986");

            texto.Should().MatchRegex(@"Perímetro \(soma das DH\):\s*77\.796\s*m");
        }

        [Fact]
        public void FormatarCapitulo3Ajustamento_Bowditch_DeveGerarBalancoERateioMilimetrico()
        {
            // Arrange
            var ajustamento = new MemoriaAjustamentoDto
            {
                Tipo = TipoEstrategiaAjustamento.Bowditch,
                ErroFechamentoAngularSegundos = 10.2,
                ToleranciaAngularSegundos = 17.3,
                AngularAprovado = true,
                ErroFechamentoLinearMetros = 0.0152,
                ToleranciaLinearMetros = 0.0384,
                PrecisaoRelativaObtida = 1.0 / 15234.0,
                LinearAprovado = true,
                ErroAltimetricoMetros = 0.0080,
                ToleranciaAltimetricaMetros = 0.0450,
                AltimetricoAprovado = true,
                RateioVertices = new List<MemoriaRateioVerticeDto>
                {
                    new()
                    {
                        NomeVertice = "E1",
                        DistanciaAcumulada = 0.0,
                        CorrecaoEMilimetros = 0.0,
                        CorrecaoNMilimetros = 0.0,
                        CorrecaoZMilimetros = 0.0,
                        CoordenadaECompensada = 722020.7120,
                        CoordenadaNCompensada = 7702635.7870,
                        CoordenadaZCompensada = 651.9340
                    },
                    new()
                    {
                        NomeVertice = "P1",
                        DistanciaAcumulada = 35.6840,
                        CorrecaoEMilimetros = -0.3,
                        CorrecaoNMilimetros = -0.8,
                        CorrecaoZMilimetros = -0.5,
                        DeslocamentoTotalEMilimetros = -1.2,
                        DeslocamentoTotalNMilimetros = -0.5,
                        CoordenadaECompensada = 721993.7763,
                        CoordenadaNCompensada = 7702659.1920,
                        CoordenadaZCompensada = 651.7981
                    }
                }
            };

            // Act
            string texto = _formatador.FormatarCapitulo3Ajustamento(ajustamento);

            // Assert
            texto.Should().MatchRegex(@"3\.\s*COMPENSAÇÃO DA POLIGONAL");
            texto.Should().MatchRegex(@"Método:\s*Bowditch");
            texto.Should().MatchRegex(@"Correção angular\s*\|\s*Correção linear\s*\|\s*Corr\.\s*\|\s*Correção total",
                "a tabela deve separar a parte angular, a linear (Bowditch) e o total");

            // P1: angular = total − linear = (-1.2 − -0.3; -0.5 − -0.8) = (-0.9; +0.3)
            texto.Should().MatchRegex(@"\|\s*P1\s*\|\s*35\.684\s*\|\s*-0\.9\s+\+0\.3\s*\|\s*-0\.3\s+-0\.8\s*\|\s*-0\.5\s*\|\s*-1\.2\s+-0\.5\s*\|\s*721993\.776\s+7702659\.192\s+651\.798",
                "cada linha deve fechar: correção angular + correção linear = correção total");
            texto.Should().Contain("Correção total = correção angular + correção linear");

            foreach (var jargao in new[] { "COMPENSAÇÃO LINEAR PARCIAL", "CORREÇÃO VETORIAL ACUMULADA", "Balanço", "Vetor Final", "Nota Técnica" })
            {
                texto.Should().NotContain(jargao);
            }
        }

        [Fact]
        public void FormatarCapitulo3Ajustamento_LinhaBase_DeveGerarConfrontoGeodesico()
        {
            // Arrange
            var ajustamento = new MemoriaAjustamentoDto
            {
                Tipo = TipoEstrategiaAjustamento.VerificacaoLinhaBase,
                ErroFechamentoAngularSegundos = 2.1,
                ToleranciaAngularSegundos = 17.3,
                AngularAprovado = true,
                ErroFechamentoLinearMetros = 0.0039,
                ToleranciaLinearMetros = 0.0195,
                PrecisaoRelativaObtida = 1.0 / 25641.0,
                LinearAprovado = true,
                ErroAltimetricoMetros = -0.0010,
                ToleranciaAltimetricaMetros = 0.0300,
                AltimetricoAprovado = true,
                LaudoLinhaBase = new LaudoDiscrepanciaLinhaBase
                {
                    NomePontoPartida = "C1",
                    NomePontoChegada = "C4",
                    DistanciaTeórica = 100.0,
                    AzimuteTeóricoGraus = 45.0,
                    AzimuteMedidoGraus = 45.0005,
                    DeltaEsteMetros = 0.0032,
                    DeltaNorteMetros = 0.0021,
                    DeltaZMetros = -0.0010,
                    ErroLinearMm = 3.9,
                    ErroAngularSegundos = 2.1,
                    ToleranciaLinearMm = 19.5,
                    ToleranciaAngularSegundos = 17.3,
                    Aprovado = true
                }
            };

            // Act
            string texto = _formatador.FormatarCapitulo3Ajustamento(ajustamento);

            // Assert
            texto.Should().Contain("Verificação de linha de base");
            texto.Should().MatchRegex(@"Partida:\s*C1");
            texto.Should().MatchRegex(@"Marco de chegada:\s*C4");
            texto.Should().MatchRegex(@"Diferença linear:\s*3\.9\s*mm\s*\(tolerância 19\.5\s*mm\)\s*->\s*dentro");
            texto.Should().Contain("As coordenadas não são compensadas.");
        }

        [Fact]
        public void FormatarMemorialCompleto_ComEntradaNulaOuVazia_NaoDeveLancarExcecao()
        {
            // Act & Assert
            string textoNulo = _formatador.FormatarMemorialCompleto(null!);
            textoNulo.Should().BeEmpty("memorial nulo deve retornar string vazia");

            var memorialVazio = new MemorialRastreabilidadePericial();
            string textoVazio = _formatador.FormatarMemorialCompleto(memorialVazio);

            textoVazio.Should().Contain("1. ESTAÇÕES OCUPADAS", "memorial vazio deve conter a estrutura básica do capítulo 1");
            textoVazio.Should().Contain("2. CÁLCULO LANCE A LANCE", "memorial vazio deve conter a estrutura básica do capítulo 2");
            textoVazio.Should().Contain("3. COMPENSAÇÃO DA POLIGONAL", "memorial vazio deve conter a estrutura básica do capítulo 3");
        }
    }
}
