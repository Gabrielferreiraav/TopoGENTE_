using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using TopoGente.Core.Entities.Pericia;
using TopoGente.Core.Entities;
using TopoGente.Core.Services;
using TopoGente.Core.Strategies;
using TopoGente.Infrastructure.Adapters.Leitores;
using TopoGente.Test.Builders;
using Xunit;

namespace TopoGente.Test
{
    /// <summary>
    /// FormatadorMemorialPericialService: capítulos 1 (trilha topológica e linhas da caderneta), 2 (lances),
    /// 3 (ajustamento Bowditch e linha de base, correção linear x total) e quebra de linha nas tabelas.
    /// </summary>
    public class FormatadorMemorialPericialServiceTests
    {
        // ===================== origem: FormatadorMemorialPericialServiceTests.cs =====================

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
            texto.Should().NotContain("* Lance com medições repetidas", "DH e DN desta linha saem de DI e Z");
        }

        [Fact]
        public void FormatarCapitulo2_DhAdotadoDiferenteDaLinha_MarcaOLanceEExplica()
        {
            // Lance com medições repetidas (D9): DH/DN são a média, mas AH/Z/DI mostram a 1ª medição.
            var memorialLances = new MemorialLancesDto
            {
                PerimetroTotal = 210.2916,
                Lances = new List<PassoLanceGeometricoDto>
                {
                    new()
                    {
                        OrdemLance = 1, EstacaoOrigem = "M01", EstacaoVante = "M02", PontoRe = "M00",
                        AnguloHzGraus = 148.02139, AnguloVGraus = 84.62939, DistanciaInclinada = 211.2430,
                        AlturaInstrumento = 1.545, AlturaAlvo = 1.580,
                        DistanciaHorizontal = 210.2916, DeltaZ = 19.6376
                    }
                }
            };

            string texto = _formatador.FormatarCapitulo2MemorialLances(memorialLances);

            texto.Should().MatchRegex(@"\|\s*1\*\s*\|\s*M01 → M02");
            texto.Should().Contain("* Lance com medições repetidas: DH e DN são os valores adotados");
            texto.Should().Contain("O Az (vante) usa o ângulo adotado");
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

        // ===================== origem: QaCheckServiceTests.cs =====================


        [Fact]
        public void FormatadorMemorialPericial_PoligonalFechadaReprovada_PreservaCenarioFechadaEExibeFormulas()
        {
            var ajustamento = new TopoGente.Core.Entities.Pericia.MemoriaAjustamentoDto
            {
                Tipo = TopoGente.Core.Entities.Pericia.TipoEstrategiaAjustamento.SemAjustamento,
                CenarioTopologico = TipoCenarioPoligonal.Fechada,
                DescricaoNormativa = "NBR 13133:2021 (Vigente)",
                FormulaAngularDescricao = "Ta = (3 * 5\" * √4) + 10\"",
                FormulaLinearDescricao = "TP = L / 12000 (Item 5.6.6)",
                AngularAprovado = false
            };

            string texto = new FormatadorMemorialPericialService().FormatarCapitulo3Ajustamento(ajustamento);

            // Fechada reprovada nunca pode ser descrita como aberta, mesmo sem a tolerância registrada.
            texto.Should().NotContain("aberta");
            texto.Should().Contain("Não compensada: o erro de fechamento angular ficou fora da tolerância.");
        }

        // ===================== origem: SaneamentoDivergenciasQaTests.cs =====================

        private const double ToleranciaComparacao = 1e-4;

        private static (ResultadoLevantamento Resultado, List<Estacao> Estacoes, Dictionary<string, PontoCoordenada> PontosConhecidos)
            ExecutarProcessamentoCadernetaFbk113503()
        {
            var leitor = new LeitorFbk();
            var estacoes = leitor.Ler(CadernetasReais.Linhas("113503.FBK"), ConfiguracaoImportacao.PadraoFbk);
            var organizador = new OrganizarCaminhamento();
            var estacoesUnif = organizador.UnificarEstacoes(estacoes);
            var ptosConhecidos = new Dictionary<string, PontoCoordenada>(leitor.UltimosPontosConhecidos, StringComparer.OrdinalIgnoreCase);

            var ptE1 = ptosConhecidos["E1"];
            var ptE4 = ptosConhecidos["E4"];

            var tol = new ParametrosTolerancia
            {
                CoeficienteAngularB = 15.0,
                TermoCentragemCa = 5.0,
                DenominadorPrecisaoLinear = 5000,
                ErroLinearConstanteC = 0.0030,
                CoeficienteLinearD = 0.30,
                ModoAvaliacaoLinear = ModoAvaliacaoLinearEnum.AmbosRigorosoNBR
            };

            var metadados = new MetadadosCenario
            {
                TipoCenario = TipoCenarioPoligonal.Fechada,
                PartidaX = ptE1.X,
                PartidaY = ptE1.Y,
                PartidaZ = ptE1.Z,
                NomeRe = "E4",
                UsarCoordenadaRe = true,
                ReX = ptE4.X,
                ReY = ptE4.Y,
                ReZ = ptE4.Z,
                SequenciaEstacoesSelecionadas = new List<string> { "E1", "P1", "P2", "E1" },
                Tolerancias = tol,
                SentinelasDescartadas = leitor.UltimasSentinelasDescartadas
            };

            var processor = new LevantamentoProcessor(new ClassificadorGrafo(), new CompensacaoStrategyFactory(), organizador);
            var seqs = new List<SequenciaPoligonal>
            {
                new() { Nome = "Poligonal Principal", EhPrincipal = true, Metadados = metadados }
            };

            var resultado = processor.Processar(seqs, estacoesUnif, ptosConhecidos);
            return (resultado, estacoesUnif, ptosConhecidos);
        }

        [Fact]
        public void CompensacaoBowditch_Tabela32_DeveSepararCorrecaoPuraDeDeslocamentoTotal()
        {
            // Arrange
            var (resultado, _, _) = ExecutarProcessamentoCadernetaFbk113503();

            // Assert: Invariante matemático do rateio de Bowditch e segregação estrita de correções
            resultado.Memorial.Should().NotBeNull("o processamento da caderneta FBK deve produzir memorial pericial completo");
            resultado.Memorial!.Ajustamento.Should().NotBeNull("o ajustamento pericial deve estar presente no memorial");
            var rateios = resultado.Memorial.Ajustamento!.RateioVertices;
            rateios.Should().NotBeNull().And.HaveCount(4, "o caminhamento fechado E1->P1->P2->E1 possui 4 registros de rateio");

            // Vértice de partida E1: todas as correções nulas
            var r0 = rateios[0];
            r0.NomeVertice.Should().Be("E1");
            r0.CorrecaoEMilimetros.Should().BeApproximately(0.0, ToleranciaComparacao, "o marco de partida possui correção parcial nula em E");
            r0.CorrecaoNMilimetros.Should().BeApproximately(0.0, ToleranciaComparacao, "o marco de partida possui correção parcial nula em N");
            r0.DeslocamentoTotalEMilimetros.Should().BeApproximately(0.0, ToleranciaComparacao, "o marco de partida possui deslocamento total nulo em E");
            r0.DeslocamentoTotalNMilimetros.Should().BeApproximately(0.0, ToleranciaComparacao, "o marco de partida possui deslocamento total nulo em N");

            // Vértice de chegada E1: a Correção Pura de Bowditch deve totalizar exatamente o erro linear fL
            var rFinal = rateios[^1];
            rFinal.NomeVertice.Should().Be("E1");

            double normaBowditchPuro = Math.Sqrt(Math.Pow(rFinal.CorrecaoEMilimetros, 2) + Math.Pow(rFinal.CorrecaoNMilimetros, 2));
            double fLEsperadoMm = resultado.ErroLinear * 1000.0;
            normaBowditchPuro.Should().BeApproximately(fLEsperadoMm, ToleranciaComparacao,
                "a norma euclidiana das correções parciais no vértice de fechamento deve equivaler exatamente ao erro linear fL");

            // Deslocamento total acumulado em E1 deve coincidir analiticamente com a discrepância cartesiana bruta original
            var pPartida = resultado.Poligonal[0];
            var pBrutoFinal = resultado.PoligonalBruta[^1];
            double discrepanciaBrutaE_mm = (pPartida.X - pBrutoFinal.X) * 1000.0;
            double discrepanciaBrutaN_mm = (pPartida.Y - pBrutoFinal.Y) * 1000.0;

            rFinal.DeslocamentoTotalEMilimetros.Should().BeApproximately(discrepanciaBrutaE_mm, ToleranciaComparacao,
                "o deslocamento total acumulado em E deve corresponder à discrepância cartesiana bruta de fechamento");
            rFinal.DeslocamentoTotalNMilimetros.Should().BeApproximately(discrepanciaBrutaN_mm, ToleranciaComparacao,
                "o deslocamento total acumulado em N deve corresponder à discrepância cartesiana bruta de fechamento");
        }

        [Fact]
        public void FormatadorMemorialPericial_Capitulo3Ajustamento_DeveConterCabecalhosETabelasBowditch()
        {
            // Arrange
            var (resultado, _, _) = ExecutarProcessamentoCadernetaFbk113503();
            var formatador = new FormatadorMemorialPericialService();

            // Act
            string cap3 = formatador.FormatarCapitulo3Ajustamento(resultado.Memorial!.Ajustamento!);

            // Assert: Segregação de responsabilidade de formatação ASCII do Capítulo 3
            cap3.Should().Contain("Correção linear", "a parte Bowditch deve ter nome de uso corrente");
            cap3.Should().Contain("Correção total", "o deslocamento total deve ter nome de uso corrente");
            cap3.Should().Contain("Correção total = correção angular + correção linear", "a relação entre as colunas deve estar explícita");
            cap3.Should().NotContain("VETORIAL").And.NotContain("PARCIAL");
        }

        [Fact]
        public void LeitorFbk_DeveRegistrarLinhasArquivoNasVisadas()
        {
            // Arrange
            var leitor = new LeitorFbk();

            // Act: Utiliza fixture in-memory autossuficiente eliminando dependência de I/O em disco
            var estacoes = leitor.Ler(CadernetasReais.Linhas("113503.FBK"), ConfiguracaoImportacao.PadraoFbk);

            // Assert: Todas as visadas devem ter OrdemArquivo > 0 preenchido com o número da linha original
            estacoes.Should().NotBeEmpty("o leitor FBK deve identificar as estações contidas na caderneta");
            var todasVisadas = estacoes.SelectMany(e => e.Leituras).ToList();
            todasVisadas.Should().NotBeEmpty();
            todasVisadas.Should().OnlyContain(vis => vis.OrdemArquivo > 0, "todas as visadas devem mapear sua linha física no arquivo original");

            // Testar geração do intervalo na TrilhaTopologica
            var organizador = new OrganizarCaminhamento();
            var estacoesUnif = organizador.UnificarEstacoes(estacoes);
            var trilha = organizador.ConstruirTrilhaTopologica(
                estacoes,
                estacoesUnif,
                new MetadadosCenario { SequenciaEstacoesSelecionadas = new List<string> { "E1", "P1", "P2", "E1" } },
                new Dictionary<string, PontoCoordenada>(leitor.UltimosPontosConhecidos),
                leitor.UltimasSentinelasDescartadas);

            var formatador = new FormatadorMemorialPericialService();
            string cap1 = formatador.FormatarCapitulo1TrilhaTopologica(trilha);

            // Deve conter intervalos contínuos como '6-79' e não '---'
            cap1.Should().Contain("6-79", "deve identificar o intervalo físico contínuo da estação E1");
            cap1.Should().NotContain("---              |", "não deve exibir marcadores vazios para estações com linhas válidas");
        }

        [Fact]
        public void FormatadorMemorialPericial_DeveAplicarWordWrapSemTruncarJustificativas()
        {
            // Arrange: Trilha com justificativa longa
            string textoLongo = "Reocupação de 'E1' desmembrada em Sessão 2 devido a variação de HI (ΔHI = +0.0730 m). Realizou visada de fechamento angular para controle pericial da NBR 13.133.";

            var trilha = new TrilhaTopologicaDto
            {
                Estacoes = new List<RegistroCicloVidaEstacaoDto>
                {
                    new()
                    {
                        NomeEstacao = "E1",
                        NumeroSessao = 2,
                        AlturaInstrumento = 1.4830,
                        Papel = PapelTopologicoEnum.FechamentoAnel,
                        PontoReReferencia = "P2",
                        LinhasArquivoOrigem = new List<int> { 147, 148 },
                        Justificativa = textoLongo
                    }
                }
            };

            var formatador = new FormatadorMemorialPericialService();

            // Act
            string cap1 = formatador.FormatarCapitulo1TrilhaTopologica(trilha);

            // Assert: A justificativa inteira deve estar presente, sem reticências '...' de truncamento
            cap1.Should().Contain("Reocupação de 'E1' desmembrada em Sessão 2", "o relatório não deve truncar o início do texto longo");
            cap1.Should().Contain("controle pericial da NBR 13.133.", "o relatório deve preservar o final do texto sem quebras destrutivas");
            cap1.Should().NotContain("vari...", "o algoritmo de word-wrap não deve inserir elipses arbitrárias");
        }
    }
}
