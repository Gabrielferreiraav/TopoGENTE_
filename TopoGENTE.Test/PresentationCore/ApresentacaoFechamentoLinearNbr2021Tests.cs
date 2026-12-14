using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TopoGente.Core.Entities;
using TopoGente.Core.Entities.Pericia;
using TopoGente.Core.Interfaces;
using TopoGente.Core.Services;
using TopoGente.Core.Strategies;
using TopoGente.Infrastructure.Adapters.Leitores;
using TopoGente.PresentationCore.Tolerances;
using TopoGente.PresentationCore.Units;
using Xunit;

namespace TopoGente.Test
{
    /// <summary>
    /// Regressão da apresentação do fechamento linear na NBR 13133:2021 (aba e laudo TXT).
    /// O laudo de 121377 imprimia "CONFORME" (campo legado AprovadoAbsoluto, sempre true na 2021)
    /// ao lado de 13,47 mm &gt; 11,44 mm, contradizendo a decisão do motor.
    /// </summary>
    public class ApresentacaoFechamentoLinearNbr2021Tests
    {
        private const double Segundo = 1.0 / 3600.0;

        // Valores dos laudos de referência readme/121377_PP_2021.txt e readme/113503_PP_2021.txt (PP, 1:12 000).
        private static RelatorioQA Laudo121377() =>
            QaCheckService.Avaliar(69.84 * Segundo, 0.01347, -0.00762, 137.29, 4, ParametrosTolerancia.PoligonalPrincipalPP);

        private static RelatorioQA Laudo113503() =>
            QaCheckService.Avaliar(30.96 * Segundo, 0.0062, 0.00455, 97.44, 4, ParametrosTolerancia.PoligonalPrincipalPP);

        private static string Texto(ApresentacaoFechamentoLinear a) => string.Join("\n", a.GerarLinhasLaudo());

        [Fact]
        public void Laudo121377_MotorReprova_ExportacaoNaoExibeAprovacaoLinear()
        {
            var rel = Laudo121377();

            // Pré-condição: o motor reprova o critério relativo e o campo legado continua true (contrato preservado).
            Assert.False(rel.AprovadoRelativo);
            Assert.False(rel.AprovadoLinearGeral);
            Assert.True(rel.AprovadoAbsoluto);
            Assert.False(rel.AngularConforme);

            var apresentacao = ApresentacaoFechamentoLinear.Criar(rel, UnidadeLinearEnum.Milimetros);
            string laudo = Texto(apresentacao);

            Assert.Equal(SituacaoFechamentoLinear.DiagnosticoForaDoLimite, apresentacao.Situacao);
            Assert.DoesNotContain("CONFORME", laudo);
            Assert.DoesNotContain("Absoluto", laudo);
            Assert.Contains("Fechamento linear relativo", laudo);
            Assert.Contains("1:12 000", laudo);
            Assert.Contains("13.47 mm", laudo);
            Assert.Contains("11.44 mm", laudo);
            Assert.Contains("1:10 192", laudo);
            Assert.Contains("REPROVADO", laudo);
            Assert.Contains("sem compensação", laudo);
            Assert.Equal("[DIAGNÓSTICO: REPROVADO]", apresentacao.StatusTela);
        }

        [Fact]
        public void Laudo113503_MotorAprova_ExibeConformeComLimiteERazao()
        {
            var rel = Laudo113503();
            Assert.True(rel.AprovadoRelativo);

            var apresentacao = ApresentacaoFechamentoLinear.Criar(rel, UnidadeLinearEnum.Milimetros);
            string laudo = Texto(apresentacao);

            Assert.Equal(SituacaoFechamentoLinear.Aprovado, apresentacao.Situacao);
            Assert.Equal("[OK]", apresentacao.StatusTela);
            Assert.Contains("6.20 mm", laudo); // mesmas casas do limite (8.12 mm)
            Assert.Contains("8.12 mm", laudo);
            Assert.Contains("1:15 716", laudo);
            Assert.Contains("CONFORME", laudo);
            Assert.False(apresentacao.PossuiNota);
            Assert.Contains("limite = L / 12 000", apresentacao.Explicacao);
        }

        /// <summary>
        /// Varredura em torno do limite L/P (incluindo a margem computacional de 1e-6 m da estratégia):
        /// a apresentação deve sempre refletir a decisão do motor, nunca recalculá-la.
        /// </summary>
        [Theory]
        [InlineData(0.0, true)]
        [InlineData(-5e-7, true)]
        [InlineData(+9e-7, true)]
        [InlineData(+2e-6, false)]
        [InlineData(+1e-4, false)]
        public void ValoresLimite_ApresentacaoSegueDecisaoDoMotor(double deltaSobreLimite, bool esperadoAprovado)
        {
            const double perimetro = 137.29;
            var tol = ParametrosTolerancia.PoligonalPrincipalPP;
            double erro = perimetro / 12000.0 + deltaSobreLimite;

            var rel = QaCheckService.Avaliar(10 * Segundo, erro, 0.0, perimetro, 4, tol);
            Assert.Equal(esperadoAprovado, rel.AprovadoRelativo);

            var apresentacao = ApresentacaoFechamentoLinear.Criar(rel, UnidadeLinearEnum.Milimetros);
            string laudo = Texto(apresentacao);

            Assert.Equal(rel.AprovadoRelativo ? SituacaoFechamentoLinear.Aprovado : SituacaoFechamentoLinear.Reprovado, apresentacao.Situacao);
            if (!rel.AprovadoRelativo)
            {
                Assert.DoesNotContain("CONFORME", laudo);
                Assert.Equal("[REPROVADO]", apresentacao.StatusTela);
            }
        }

        [Fact]
        public void SemLaudoCalculado_ExibePendenteENaoOk()
        {
            var apresentacao = ApresentacaoFechamentoLinear.Criar(null, UnidadeLinearEnum.Milimetros);

            Assert.Equal(SituacaoFechamentoLinear.Pendente, apresentacao.Situacao);
            Assert.Equal("[PENDENTE]", apresentacao.StatusTela);
            Assert.DoesNotContain("CONFORME", Texto(apresentacao));
            Assert.DoesNotContain("0 mm", Texto(apresentacao));
        }

        [Fact]
        public void SemCaminhamento_EstrategiaRetornaTrue_ApresentacaoIndicaIndisponivel()
        {
            var rel = QaCheckService.Avaliar(0.0, 0.0, 0.0, 0.0, 1, ParametrosTolerancia.PoligonalPrincipalPP);
            Assert.True(rel.AprovadoRelativo); // comportamento atual da estratégia para L <= 0

            var apresentacao = ApresentacaoFechamentoLinear.Criar(rel, UnidadeLinearEnum.Milimetros);

            Assert.Equal(SituacaoFechamentoLinear.Indisponivel, apresentacao.Situacao);
            Assert.DoesNotContain("CONFORME", Texto(apresentacao));
        }

        [Fact]
        public void DenominadorConfigurado_ExibeValorEfetivamenteAplicado()
        {
            var tol = ParametrosTolerancia.PoligonalPrincipalPP with
            {
                EdicaoNorma = EdicaoNorma13133Enum.Personalizado,
                Preset = PresetToleranciaEnum.Personalizado,
                DenominadorPrecisaoLinear = 20000
            };
            // 13,47 mm em 250 m → limite 12,5 mm: reprovado com 1:20 000 (aprovaria com 1:12 000).
            var rel = QaCheckService.Avaliar(10 * Segundo, 0.01347, 0.0, 250.0, 4, tol);

            var apresentacao = ApresentacaoFechamentoLinear.Criar(rel, UnidadeLinearEnum.Milimetros);

            Assert.Equal(20000, apresentacao.DenominadorAplicado);
            Assert.Equal("1:20 000", apresentacao.RazaoReferencia);
            Assert.Equal(SituacaoFechamentoLinear.Reprovado, apresentacao.Situacao);
            Assert.Contains("12.50 mm", Texto(apresentacao));
        }

        [Fact]
        public void Edicao1994_MantemModoLegadoEDecisaoGeral()
        {
            var tol = ParametrosTolerancia.ClasseIIP with { ModoAvaliacaoLinear = ModoAvaliacaoLinearEnum.ApenasAbsoluto };
            // L = 1000 m, erro 0,25 m: relativo reprova (1:4000 < 1:5000), absoluto aprova (TP = 0,303 m).
            var rel = QaCheckService.Avaliar(10 * Segundo, 0.25, 0.0, 1000.0, 4, tol);

            var apresentacao = ApresentacaoFechamentoLinear.Criar(rel, UnidadeLinearEnum.Metros);

            Assert.False(apresentacao.CriterioRelativoUnico);
            Assert.False(apresentacao.PossuiExplicacao);
            Assert.Equal(rel.AprovadoLinearGeral, apresentacao.Situacao == SituacaoFechamentoLinear.Aprovado);
            Assert.Equal(SituacaoFechamentoLinear.Aprovado, apresentacao.Situacao);
        }

        [Fact]
        public void MemorialCapitulo3_PoligonalRejeitadaPelaAngular_IdentificaDiagnosticoSemCompensacao()
        {
            var memorial = new MemorialRastreabilidadePericial
            {
                Ajustamento = new MemoriaAjustamentoDto
                {
                    Tipo = TipoEstrategiaAjustamento.SemAjustamento,
                    ErroFechamentoAngularSegundos = 69.84,
                    ToleranciaAngularSegundos = 40.0,
                    AngularAprovado = false,
                    ErroFechamentoLinearMetros = 0.01347,
                    ToleranciaLinearMetros = 0.01144,
                    LinearAprovado = false
                }
            };

            string cap3 = new FormatadorMemorialPericialService().FormatarMemorialCompleto(memorial);

            Assert.DoesNotContain("aberta", cap3);
            Assert.Contains("Não compensada: o erro de fechamento angular ficou fora da tolerância", cap3);
            Assert.Contains("sem nenhuma correção", cap3);
        }

        // ---- Reprodução ponta a ponta com a caderneta real (motor) ----

        private static string ResolverCaderneta(string nome)
        {
            var dir = AppDomain.CurrentDomain.BaseDirectory;
            foreach (var c in new[] { Path.Combine(dir, "readme", nome), Path.Combine(dir, "..", "..", "..", "..", "readme", nome), Path.Combine(dir, "..", "..", "..", "readme", nome) })
            {
                var full = Path.GetFullPath(c);
                if (File.Exists(full)) return full;
            }
            throw new FileNotFoundException(nome);
        }

        [Fact]
        public void Caderneta121377_Motor_ReprovaAngularELinear_EExportacaoNaoExibeConforme()
        {
            var caderneta = new LeituraArquivoFactory().ProcessarArquivoComResultado(FormatoArquivoEntrada.Fbk, File.ReadAllLines(ResolverCaderneta("121377.FBK")));
            var organizador = new OrganizarCaminhamento();
            var estacoes = organizador.UnificarEstacoes(caderneta.Estacoes);
            var e1 = caderneta.PontosConhecidosGlobais["E1"];
            var tol = ParametrosTolerancia.PoligonalPrincipalPP;
            var metadados = new MetadadosCenario
            {
                TipoCenario = TipoCenarioPoligonal.Fechada,
                PartidaX = e1.X, PartidaY = e1.Y, PartidaZ = e1.Z,
                AzimutePartida = 340.0,
                NomeRe = "E4",
                SequenciaEstacoesSelecionadas = new List<string> { "E1", "P1", "P2", "E1" },
                Tolerancias = tol,
                SentinelasDescartadas = caderneta.SentinelasDescartadas
            };
            var conhecidos = new Dictionary<string, PontoCoordenada>(caderneta.PontosConhecidosGlobais, StringComparer.OrdinalIgnoreCase);
            var resultado = new LevantamentoProcessor(new ClassificadorGrafo(), new CompensacaoStrategyFactory())
                .Processar(new List<SequenciaPoligonal> { new() { Nome = "Principal", EhPrincipal = true, Metadados = metadados } }, estacoes, conhecidos);

            var rel = new QaCheckService().GerarRelatorioQaChecks(estacoes, resultado, conhecidos, tol);

            Assert.False(resultado.AprovadoNorma);
            Assert.False(rel.AngularConforme);
            Assert.False(rel.AprovadoRelativo);
            Assert.Equal(69.84, Math.Abs(rel.ErroAngular) * 3600.0, 1);
            Assert.Equal(13.47, rel.ErroLinear * 1000.0, 1);
            Assert.Equal(11.44, rel.ToleranciaLinearAdmissivel * 1000.0, 1);

            var apresentacao = ApresentacaoFechamentoLinear.Criar(rel, UnidadeLinearEnum.Milimetros);
            Assert.Equal(SituacaoFechamentoLinear.DiagnosticoForaDoLimite, apresentacao.Situacao);
            Assert.DoesNotContain("CONFORME", Texto(apresentacao));
        }
    }
}
