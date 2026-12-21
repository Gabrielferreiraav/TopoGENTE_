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
    /// Integração leitor FBK → motor: a PP da caderneta cadernetadecampo.FBK é orientada pelo
    /// comando <c>AZ "M01" "M00" 344.5701889</c>. A ré M00 não tem NEZ, então o AZ é o único dado de
    /// orientação; sem ele o levantamento saía girado ~15°25' (a leitura do limbo na ré era tomada como azimute).
    /// </summary>
    public class OrientacaoPorAzimuteCadernetaIntegracaoTests
    {
        [Fact]
        public void ProcessarPp_OrientadaPeloAzDaCaderneta_PrimeiroLanceTemAzimuteAzMaisAnguloMedido()
        {
            var leitor = new LeitorFbk();
            var estacoes = leitor.Ler(CadernetasReais.Linhas("cadernetadecampo.FBK"));
            var pontosConhecidos = new Dictionary<string, PontoCoordenada>(leitor.UltimosPontosConhecidos, StringComparer.OrdinalIgnoreCase);
            var m01 = pontosConhecidos["M01"];

            var azPartida = AzimuteConhecido.Resolver(leitor.UltimosAzimutesConhecidos, "M01", "M00");
            Assert.NotNull(azPartida);

            var sequencia = new List<string> { "M01", "M02", "M03", "M00", "M01" };
            var seqs = new List<SequenciaPoligonal>
            {
                new()
                {
                    Nome = "Poligonal Principal",
                    EhPrincipal = true,
                    Estacoes = sequencia,
                    Metadados = new MetadadosCenario
                    {
                        TipoCenario = TipoCenarioPoligonal.Fechada,
                        Tolerancias = ParametrosTolerancia.PoligonalPrincipalPP,
                        PartidaX = m01.X,
                        PartidaY = m01.Y,
                        PartidaZ = m01.Z,
                        UsarCoordenadaRe = false,
                        AzimutePartida = azPartida!.AzimuteGraus,
                        NomeRe = "M00",
                        SequenciaEstacoesSelecionadas = sequencia
                    }
                }
            };

            var resultado = new LevantamentoProcessor(new ClassificadorGrafo(), new CompensacaoStrategyFactory())
                .Processar(seqs, estacoes, pontosConhecidos);

            // Oráculo: Az(M01→M02) = Az(M01→M00) + ângulo M00-M01-M02 adotado. T2a: o ângulo é a média das duas séries
            // de M01, (148,0214° − 0,0003°) e (148,0239° − 359,9997°) → 148,02265°; antes valia só a 1ª (132,5912889°).
            const double AzimutePrimeiroLanceEsperado = 132.5928389;
            var m01Bruto = resultado.PoligonalBruta.First(p => p.Nome == "M01");
            var m02Bruto = resultado.PoligonalBruta.First(p => p.Nome == "M02");
            double azimuteCalculado = GeometriaTopograficaHelper.CalcularAzimutePorCoordenadas(
                m01Bruto.X, m01Bruto.Y, m02Bruto.X, m02Bruto.Y);

            Assert.Equal(AzimutePrimeiroLanceEsperado, azimuteCalculado, 6);

            // T3: ré de partida (M00) dentro do anel → nenhuma "Reocupação (fechamento)" na trilha do relatório.
            var trilha = resultado.Memorial?.TrilhaTopologica;
            Assert.NotNull(trilha);
            Assert.False(trilha!.PossuiReocupacaoFechamento);
            Assert.DoesNotContain(trilha.Estacoes, r => r.Papel == TopoGente.Core.Entities.Pericia.PapelTopologicoEnum.FechamentoAnel);
            // T2a: a 2ª ocupação de M01 e a de M02 aparecem na trilha como 2ª série do ângulo.
            Assert.StartsWith("2ª série do ângulo M00 → M01 → M02; entra na média.",
                trilha.Estacoes.Single(r => r.NomeEstacao == "M01" && r.NumeroSessao == 2).Justificativa);
            Assert.StartsWith("2ª série do ângulo M01 → M02 → M03; entra na média.",
                trilha.Estacoes.Single(r => r.NomeEstacao == "M02" && r.NumeroSessao == 2).Justificativa);

            // T2b (D9): a 1ª ocupação de M01 (AI provavelmente errada) sai das medições de M01→M02 e M00→M01. A exclusão
            // entra pré-aplicada: linear 6,92 mm e altimétrico 1,68 mm (eram 14,26 e 64,67 mm), mas sem aprovação até
            // o usuário confirmar, e as 297 irradiações dessa ocupação ficam com a cota sob suspeita.
            Assert.True(resultado.PossuiExclusaoPendente);
            Assert.False(resultado.AprovadoNorma);
            Assert.Contains(resultado.Alertas, a => a.StartsWith("PENDENTE DE CONFIRMAÇÃO: 4 medição(ões)"));
            Assert.Equal(6.92, resultado.ErroLinear * 1000.0, 2);
            Assert.Equal(1.68, resultado.ErroFechamentoZ * 1000.0, 2);
            Assert.Equal(297, resultado.Irradiacoes.Count(p => p.CotaSobSuspeita));

            // T2a: com a média das séries de M01 e M02 o erro angular é −3,2″ (só a 1ª série dava −19,8″).
            Assert.Equal(-3.2, resultado.ErroAngular * 3600.0, 1);
            Assert.Collection(resultado.AngulosCombinados.OrderBy(a => a.Estacao),
                m01 =>
                {
                    Assert.Equal("M01", m01.Estacao);
                    Assert.Equal(("M00", "M02"), (m01.Re, m01.Vante));
                    Assert.Equal(2, m01.SeriesAceitas);
                    Assert.Equal(11.2, m01.AmplitudeSegundos, 1);
                    Assert.Equal(148.02265, m01.AnguloAdotadoGraus, 6);
                    Assert.Null(m01.Aviso);
                },
                m02 =>
                {
                    Assert.Equal("M02", m02.Estacao);
                    Assert.Equal(22.0, m02.AmplitudeSegundos, 1); // 11″ de cada lado < 3 × 5″: passa na 5.2.11
                    Assert.Equal(40.22195, m02.AnguloAdotadoGraus, 6);
                    Assert.Null(m02.Aviso);
                });
        }
    }
}
