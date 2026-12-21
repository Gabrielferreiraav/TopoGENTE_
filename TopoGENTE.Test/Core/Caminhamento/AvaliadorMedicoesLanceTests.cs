using System.IO;
using System;
using System.Collections.Generic;
using System.Linq;
using TopoGente.Core.Entities;
using TopoGente.Core.Services;
using TopoGente.Core.Strategies;
using TopoGente.Infrastructure.Adapters.Leitores;
using TopoGente.PresentationCore.Relatorio;
using TopoGente.Test.Builders;
using Xunit;

namespace TopoGente.Test
{
    /// <summary>
    /// T2b (D9): medições redundantes de distância horizontal e desnível por lance. Caderneta real
    /// cadernetadecampo.FBK: a 1ª ocupação de M01 (AI 1,545 m) se afasta das demais nos lances M01→M02 e M00→M01.
    /// </summary>
    public class AvaliadorMedicoesLanceTests
    {
        private static readonly PerfilInstrumento Classe2 = PerfilInstrumento.NominalPara(ParametrosTolerancia.PoligonalPrincipalPP);

        private static List<Estacao> Caderneta() => new LeitorFbk().Ler(CadernetasReais.Linhas("cadernetadecampo.FBK"));

        [Theory]
        [InlineData("M01", "M02", 8)]   // vante da 1ª ocupação de M01
        [InlineData("M00", "M01", 7)]   // ré da 1ª ocupação de M01 (recíproca)
        public void Caderneta_OcupacaoUmDeM01_ExclusaoPropostaEmDistanciaEDesnivel(string de, string para, int linha)
        {
            var lance = AvaliadorMedicoesLance.Avaliar(Caderneta(), de, para, Classe2)!;

            foreach (var g in lance.Grandezas)
            {
                Assert.NotNull(g.ExclusaoProposta);
                Assert.Equal("M01", g.ExclusaoProposta!.Estacao);
                Assert.Equal(1, g.ExclusaoProposta.NumeroOcupacao);
                Assert.Equal(linha, g.ExclusaoProposta.LinhaArquivo);
                Assert.Equal(DecisaoExclusaoEnum.Pendente, g.Decisao);
                Assert.True(g.ExclusaoEmVigor);
                Assert.Null(g.Aviso);
            }
            Assert.True(lance.PossuiPendencia);
        }

        [Fact]
        public void Caderneta_M01M02_ValoresDaMedianaEAdotado()
        {
            var lance = AvaliadorMedicoesLance.Avaliar(Caderneta(), "M01", "M02", Classe2)!;

            Assert.Equal(4, lance.DistanciaHorizontal.Medicoes.Count);
            Assert.Equal(30.1, lance.DistanciaHorizontal.ExclusaoProposta!.DesvioDaMedianaMm, 1);
            Assert.Equal(127.8, lance.Desnivel.ExclusaoProposta!.DesvioDaMedianaMm, 1);
            // Média das 3 restantes: 210,2899; 210,2794; 210,2813.
            Assert.Equal((210.2899 + 210.2794 + 210.2813) / 3, lance.DistanciaHorizontal.ValorAdotado, 3);
        }

        [Fact]
        public void Caderneta_M02M03_TresDiscordantes_SemExclusaoMediaEAviso()
        {
            var lance = AvaliadorMedicoesLance.Avaliar(Caderneta(), "M02", "M03", Classe2)!;

            Assert.Null(lance.DistanciaHorizontal.ExclusaoProposta);
            Assert.Equal(lance.DistanciaHorizontal.Medicoes.Average(m => m.Valor), lance.DistanciaHorizontal.ValorAdotado, 9);
            Assert.NotNull(lance.DistanciaHorizontal.Aviso);
            Assert.Contains("amplitude 38.9 mm", lance.DistanciaHorizontal.Aviso);
            Assert.Null(lance.Desnivel.ExclusaoProposta);
            Assert.Null(lance.Desnivel.Aviso);
            Assert.False(lance.PossuiPendencia);
        }

        [Fact]
        public void Caderneta_M03M00_DuasMedicoesConcordantes_MediaSemAvisoNemExclusao()
        {
            var lance = AvaliadorMedicoesLance.Avaliar(Caderneta(), "M03", "M00", Classe2)!;

            Assert.Equal(2, lance.DistanciaHorizontal.Medicoes.Count);
            Assert.All(lance.Grandezas, g => { Assert.Null(g.ExclusaoProposta); Assert.Null(g.Aviso); });
        }

        [Fact]
        public void DesnivelDaReciproca_EInvertidoParaOSentidoDoLance()
        {
            var lance = AvaliadorMedicoesLance.Avaliar(Caderneta(), "M03", "M00", Classe2)!;

            Assert.All(lance.Desnivel.Medicoes, m => Assert.True(m.Valor < 0, $"{m.Rotulo}: {m.Valor}"));
        }

        [Fact]
        public void DecisaoConfirmada_MantemExclusao_Revertida_VoltaAMediaDeTodasComAviso()
        {
            var estacoes = Caderneta();
            var pendente = AvaliadorMedicoesLance.Avaliar(estacoes, "M01", "M02", Classe2)!;
            string chave = pendente.DistanciaHorizontal.ChaveExclusao!;
            Assert.Equal("M01->M02|DistanciaHorizontal|L8", chave);

            var confirmada = AvaliadorMedicoesLance.Avaliar(estacoes, "M01", "M02", Classe2,
                new[] { new DecisaoExclusaoMedicao(chave, DecisaoExclusaoEnum.Confirmada, "rt", new DateTime(2026, 12, 16)) })!;
            var revertida = AvaliadorMedicoesLance.Avaliar(estacoes, "M01", "M02", Classe2,
                new[] { new DecisaoExclusaoMedicao(chave, DecisaoExclusaoEnum.Revertida, "rt", new DateTime(2026, 12, 16)) })!;

            Assert.Equal(DecisaoExclusaoEnum.Confirmada, confirmada.DistanciaHorizontal.Decisao);
            Assert.Equal(pendente.DistanciaHorizontal.ValorAdotado, confirmada.DistanciaHorizontal.ValorAdotado, 12);
            Assert.False(revertida.DistanciaHorizontal.ExclusaoEmVigor);
            Assert.Equal(revertida.DistanciaHorizontal.Medicoes.Average(m => m.Valor), revertida.DistanciaHorizontal.ValorAdotado, 12);
            Assert.Contains("o usuário manteve a medição", revertida.DistanciaHorizontal.Aviso);
            // A decisão vale só para a grandeza decidida: o desnível continua pendente.
            Assert.True(confirmada.PossuiPendencia);
        }

        [Fact]
        public void UmaMedicaoSo_NaoAvalia()
        {
            var a = new Estacao { Nome = "A", AlturaInstrumento = 1.5 };
            a.AdicionarVisada(new LeituraEstacaoTotal { EstacaoOcupada = "A", PontoVisado = "B", DistanciaInclinada = 100, AnguloVertical = 90, AlturaInstrumento = 1.5, AlturaPrisma = 1.5, Tipo = TipoLeitura.Poligonal, OrdemArquivo = 1 });

            Assert.Null(AvaliadorMedicoesLance.Avaliar(new[] { a }, "A", "B", Classe2));
        }

        private static ResultadoLevantamento ProcessarPp(IEnumerable<DecisaoExclusaoMedicao>? decisoes = null, PerfilInstrumento? perfil = null)
        {
            var leitor = new LeitorFbk();
            var est = leitor.Ler(CadernetasReais.Linhas("cadernetadecampo.FBK"));
            var pc = new Dictionary<string, PontoCoordenada>(leitor.UltimosPontosConhecidos, StringComparer.OrdinalIgnoreCase);
            var m01 = pc["M01"];
            var seq = new List<string> { "M01", "M02", "M03", "M00", "M01" };
            var meta = new MetadadosCenario
            {
                TipoCenario = TipoCenarioPoligonal.Fechada,
                Tolerancias = ParametrosTolerancia.PoligonalPrincipalPP,
                PartidaX = m01.X, PartidaY = m01.Y, PartidaZ = m01.Z,
                AzimutePartida = 344.5701889, AzimutePartidaDaCaderneta = true, NomeRe = "M00",
                SequenciaEstacoesSelecionadas = seq,
                DecisoesExclusao = decisoes?.ToList() ?? new List<DecisaoExclusaoMedicao>(),
                PerfilInstrumento = perfil
            };
            var r = new LevantamentoProcessor(new ClassificadorGrafo(), new CompensacaoStrategyFactory())
                .Processar(new List<SequenciaPoligonal> { new() { EhPrincipal = true, Estacoes = seq, Metadados = meta } }, est, pc);
            _ultimoQa = new QaCheckService().GerarRelatorioQaChecks(est, r, pc, ParametrosTolerancia.PoligonalPrincipalPP);
            return r;
        }

        private static RelatorioQA? _ultimoQa;

        private static string Relatorio(ResultadoLevantamento r) => new FormatadorRelatorioPoligonal().Formatar(new DadosRelatorioPoligonal
        {
            Relatorio = _ultimoQa!,
            LancesRedundantes = r.LancesRedundantes,
            AngulosCombinados = r.AngulosCombinados,
            CotasSobSuspeita = r.Irradiacoes.Count(p => p.CotaSobSuspeita)
        });

        [Fact]
        public void Relatorio_ExclusaoPendente_ResultadoPendenteESecaoComDecisao()
        {
            string texto = Relatorio(ProcessarPp());

            Assert.Contains("RESULTADO: PENDENTE DE CONFIRMAÇÃO — fechamentos dentro da tolerância, mas 4 exclusão(ões)", texto);
            Assert.Contains("MEDIÇÕES REDUNDANTES DOS LANCES", texto);
            Assert.Contains("M01 ocupação 1 (linha 8)", texto);
            Assert.Contains("EXCLUÍDA", texto);
            Assert.Contains("exclusão PENDENTE: aplicada no cálculo, aguardando a confirmação do usuário", texto);
            Assert.Contains("Cotas sob suspeita: 297 irradiação(ões)", texto);
        }

        [Fact]
        public void Relatorio_ExclusoesConfirmadas_AprovadoComQuemEQuando()
        {
            var pendente = ProcessarPp();
            var confirmacoes = pendente.LancesRedundantes.SelectMany(l => l.Grandezas).Where(g => g.ChaveExclusao != null)
                .Select(g => new DecisaoExclusaoMedicao(g.ChaveExclusao!, DecisaoExclusaoEnum.Confirmada, "rt.silva", new DateTime(2026, 12, 16, 18, 40, 0)))
                .ToList();

            var confirmado = ProcessarPp(confirmacoes);
            string texto = Relatorio(confirmado);

            Assert.True(confirmado.AprovadoNorma);
            Assert.False(confirmado.PossuiExclusaoPendente);
            Assert.Contains("RESULTADO: APROVADO — poligonal compensada", texto);
            Assert.Contains("exclusão confirmada por rt.silva em 16/12/2026 18:40", texto);
        }

        [Fact]
        public void ExclusoesRevertidas_AprovaComMediaDeTodasEAvisa()
        {
            var pendente = ProcessarPp();
            var reversoes = pendente.LancesRedundantes.SelectMany(l => l.Grandezas).Where(g => g.ChaveExclusao != null)
                .Select(g => new DecisaoExclusaoMedicao(g.ChaveExclusao!, DecisaoExclusaoEnum.Revertida, "rt", new DateTime(2026, 12, 16)))
                .ToList();

            var revertido = ProcessarPp(reversoes);

            Assert.False(revertido.PossuiExclusaoPendente);
            Assert.Equal(0, revertido.Irradiacoes.Count(p => p.CotaSobSuspeita));
            Assert.Contains(revertido.AvisosNaoBloqueantes, a => a.Contains("o usuário manteve a medição"));
            Assert.Contains("mantida pelo usuário", Relatorio(revertido));
        }

        [Fact]
        public void Exportacao_MemoriaRegistraExclusoesEListaDePontosMarcaCotaSobSuspeita()
        {
            var r = ProcessarPp();
            var memoria = Path.GetTempFileName();
            var pontos = Path.GetTempFileName();
            try
            {
                var exp = new TopoGente.Infrastructure.Adapters.Exportadores.ExportarTxtService();
                exp.ExportarMemoriaCalculo(r, memoria);
                exp.ExportarCoordenadasGestor(r, pontos);
                string m = File.ReadAllText(memoria);
                var linhas = File.ReadAllLines(pontos);

                Assert.Contains("MEDICOES REPETIDAS - DECISOES DE EXCLUSAO DE MEDICAO DISCORDANTE (NBR 13133:2021)", m);
                Assert.Contains("M01 -> M02 (desnível) : M01 ocupação 1 (linha 8)", m);
                Assert.Contains("excluida, PENDENTE DE CONFIRMACAO", m);
                Assert.Contains("Cotas sob suspeita : 297 irradiacoes", m);
                Assert.Equal(297, linhas.Count(l => l.Contains(";Irradiação (cota sob suspeita);")));
            }
            finally
            {
                File.Delete(memoria);
                File.Delete(pontos);
            }
        }

        [Fact]
        public void T15_RazaoDoPiorPar_LancesAntesEDepoisDaExclusao()
        {
            var r = ProcessarPp();
            var m01m02 = r.LancesRedundantes.Single(l => l.De == "M01" && l.Para == "M02").DistanciaHorizontal;
            var m02m03 = r.LancesRedundantes.Single(l => l.De == "M02" && l.Para == "M03").DistanciaHorizontal;

            // M01→M02: com a 1ª ocupação de M01 o pior par está a 7,8σ; sem ela, 2,2σ (10,5 mm para σ 4,7 mm).
            Assert.Equal(7.75, m01m02.RazaoPiorPar, 2);
            Assert.Equal(2.25, m01m02.RazaoPiorParAdotadas, 2);
            // M02→M03: nada a excluir e 7,8σ — a única grandeza que o instrumento não explica.
            Assert.Equal(7.80, m02m03.RazaoPiorPar, 2);
            Assert.Equal(m02m03.RazaoPiorPar, m02m03.RazaoPiorParAdotadas);
        }

        [Fact]
        public void T15_RazaoDoPiorPar_SeriesAngularesComCentragem()
        {
            var r = ProcessarPp();
            var m01 = r.AngulosCombinados.Single(a => a.Estacao == "M01");
            var m02 = r.AngulosCombinados.Single(a => a.Estacao == "M02");

            // Classe 2 nominal, uma face (n = 1): σ da série ≈ 10–11″ com a centragem; diferença de 11,2″ e 22,0″.
            Assert.All(m01.Series.Concat(m02.Series), s => Assert.InRange(s.SigmaSegundos, 10.0, 11.5));
            Assert.Equal(0.71, m01.RazaoPiorPar, 2);
            Assert.Equal(1.52, m02.RazaoPiorPar, 2);
            Assert.Equal(m02.AmplitudeSegundos / m02.SigmaDiferencaPiorParSegundos, m02.RazaoPiorPar, 9);
        }

        [Fact]
        public void T15_Relatorio_DispersaoDeCampoApontaSoOLanceQueOInstrumentoNaoExplica()
        {
            string texto = Relatorio(ProcessarPp());

            Assert.Contains("pior par: 7.8σ da diferença esperada pelo instrumento; sem a excluída, 2.2σ", texto);
            Assert.Contains("pior par: 7.8σ da diferença esperada pelo instrumento — ACIMA do que o instrumento explica", texto);
            Assert.Contains("pior par: 1.5σ da diferença esperada pelo instrumento (σ 14.4\", centragem incluída)", texto);
            Assert.Contains("Dispersão de campo × instrumento informado: 1 de 10 grandezas repetidas têm o pior par acima de 3σ (sem as medições excluídas).", texto);
            Assert.Contains("Acima de 3σ: M02 → M03 (distância horizontal) 7.8σ.", texto);
            Assert.Contains("São casos isolados", texto);
        }

        [Fact]
        public void T15_Relatorio_UsuarioMantevePrimeiraOcupacaoDeM01_DispersaoAtribuidaAEla()
        {
            // Rodada do usuário em 17/12: as 4 exclusões revertidas. 5 de 10 passam de 3σ, mas 4 são da 1ª
            // ocupação de M01; antes o resumo dizia "casos isolados" sem explicar, e com metade exata não avisava.
            var pendente = ProcessarPp();
            var reversoes = pendente.LancesRedundantes.SelectMany(l => l.Grandezas).Where(g => g.ChaveExclusao != null)
                .Select(g => new DecisaoExclusaoMedicao(g.ChaveExclusao!, DecisaoExclusaoEnum.Revertida, "rt", new DateTime(2026, 12, 17)))
                .ToList();
            string texto = Relatorio(ProcessarPp(reversoes));

            Assert.Contains("5 de 10 grandezas repetidas têm o pior par acima de 3σ", texto);
            Assert.Contains("4 delas vêm de medição discordante que o programa excluiria e o usuário manteve (M01 ocupação 1)", texto);
            // Conferência da ré feita com a medição mantida: o relatório atribui a diferença a ela, não à coordenada de M00.
            Assert.Contains("Essa é a medição da linha 7, apontada como discordante e mantida pelo usuário: a diferença", texto);
            Assert.DoesNotContain("Verifique a coordenada de 'M00'", texto);
            Assert.Contains("discordam entre si mais do que o instrumento explica", texto);
            Assert.DoesNotContain("3σ da diferença", texto);
            Assert.Contains("Fora isso, são casos isolados", texto);
        }

        [Fact]
        public void Relatorio_ExclusoesConfirmadas_ConferenciaDaReExplicadaPelaMedicaoExcluida()
        {
            // Rodada do usuário em 21/12: todas as exclusões confirmadas. A conferência da ré M01 → M00 (linha 7) passa
            // de 10 mm porque usa justamente a medição excluída do lance M00 → M01; o relatório não pode mandar
            // conferir a coordenada de M00 por isso.
            var pendente = ProcessarPp();
            var confirmacoes = pendente.LancesRedundantes.SelectMany(l => l.Grandezas).Where(g => g.ChaveExclusao != null)
                .Select(g => new DecisaoExclusaoMedicao(g.ChaveExclusao!, DecisaoExclusaoEnum.Confirmada, "rt", new DateTime(2026, 12, 21)))
                .ToList();
            string texto = Relatorio(ProcessarPp(confirmacoes));

            Assert.Contains("conferência da ré M01 → M00", texto);
            Assert.Contains("Essa é a medição da linha 7, excluída do cálculo por discordar das demais medições do lance", texto);
            Assert.Contains("a diferença confirma a exclusão e não indica erro na coordenada da ré.", texto);
            Assert.DoesNotContain("Verifique a coordenada de 'M00'", texto);
        }

        [Fact]
        public void Relatorio_SemCodigosInternos()
        {
            string texto = Relatorio(ProcessarPp());

            Assert.DoesNotMatch(@"\(D\d+\)|\bD\d+\b|\bT\d+\b", texto);
            Assert.DoesNotContain("candidata", texto);
        }

        [Fact]
        public void T15_Relatorio_InstrumentoOtimistaQuandoAMaioriaPassaDe3Sigma()
        {
            // Instrumento declarado muito melhor que o real (0,5″; 0,5 mm + 0,5 ppm; centragens de 0,1 mm).
            var otimista = PerfilInstrumento.ClasseNbr(1) with
            {
                Origem = OrigemPerfilInstrumentoEnum.Personalizado,
                DesvioDirecaoSegundos = 0.5, LinearConstanteMm = 0.5, LinearPpm = 0.5,
                CompensadorSegundos = 0.5, CentragemInstrumentoMm = 0.1, CentragemRefletorMm = 0.1,
                AlturaInstrumentoMm = 0.1, AlturaSinalMm = 0.1
            };
            string texto = Relatorio(ProcessarPp(perfil: otimista));

            Assert.Contains("Metade ou mais passa de 3σ: o instrumento informado é otimista", texto);
        }

        [Fact]
        public void SigmaDesnivel_IncluiAlturasDoInstrumentoEDoSinal()
        {
            // Visada horizontal: σDN ≈ √(σZ·DI/ρ)² + 2² + 2²) — sem as alturas ficaria só o termo angular.
            double s = ModeloErroAPriori.SigmaDesnivelMm(Classe2, 100.0, 90.0, 1);
            double termoZ = 100.0 * 1000.0 * ModeloErroAPriori.SigmaZenitalSegundos(Classe2, 1) / ModeloErroAPriori.Rho;

            Assert.Equal(Math.Sqrt(termoZ * termoZ + 8.0), s, 6);
        }
    }
}
