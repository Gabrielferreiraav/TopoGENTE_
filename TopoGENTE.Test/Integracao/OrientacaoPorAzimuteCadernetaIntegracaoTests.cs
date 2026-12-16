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

            // Oráculo: Az(M01→M02) = Az(M01→M00) + (leitura vante − leitura ré) = 344,5701889° + (148,0214° − 0,0003°).
            const double AzimutePrimeiroLanceEsperado = 132.5912889;
            var m01Bruto = resultado.PoligonalBruta.First(p => p.Nome == "M01");
            var m02Bruto = resultado.PoligonalBruta.First(p => p.Nome == "M02");
            double azimuteCalculado = GeometriaTopograficaHelper.CalcularAzimutePorCoordenadas(
                m01Bruto.X, m01Bruto.Y, m02Bruto.X, m02Bruto.Y);

            Assert.Equal(AzimutePrimeiroLanceEsperado, azimuteCalculado, 6);

            // T3: ré de partida (M00) dentro do anel → nenhuma "Reocupação (fechamento)" na trilha do relatório,
            // e o fechamento continua o mesmo de antes da regra (a 3ª ocupação de M01 nunca entrou na conta).
            var trilha = resultado.Memorial?.TrilhaTopologica;
            Assert.NotNull(trilha);
            Assert.False(trilha!.PossuiReocupacaoFechamento);
            Assert.DoesNotContain(trilha.Estacoes, r => r.Papel == TopoGente.Core.Entities.Pericia.PapelTopologicoEnum.FechamentoAnel);
            Assert.Equal(-19.8, resultado.ErroAngular * 3600.0, 1);
            Assert.Equal(4.16, resultado.ErroLinear * 1000.0, 2);
        }
    }
}
