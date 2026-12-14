using System;
using System.Collections.Generic;
using FluentAssertions;
using TopoGente.Core.Entities.Pericia;
using TopoGente.Core.Entities;
using TopoGente.Core.Strategies;
using TopoGente.Core.Utilities;
using Xunit;

namespace TopoGente.Test
{
    /// <summary>
    /// VerificacaoLinhaBaseStrategy: transporte analítico, discrepâncias, separação entre erro planimétrico (2D)
    /// e espacial (3D), laudo e guardas de entrada.
    /// </summary>
    public class VerificacaoLinhaBaseTests
    {
        // ===================== origem: VerificacaoLinhaBaseTests.cs =====================

        // ──────────────────────────────────────────────────────────────────────────────
        // Helpers de fixture
        // ──────────────────────────────────────────────────────────────────────────────

        /// <summary>
        /// Monta uma linha de base sintética em linha reta (azimute 90°).
        /// Partida em (0, 0, 100). Duas estações intermediárias, cada DH = distanciaSeg / 2.
        /// Chegada teórica em (distanciaTotal, 0, 100).
        /// </summary>
        private static CompensacaoPoligonalInputDTO CriarInputLinhaReta(
            double distanciaTotal,
            double erroXChegada = 0.0,
            double erroYChegada = 0.0,
            double erroZChegada = 0.0,
            ParametrosTolerancia? tolerancias = null)
        {
            double dh = distanciaTotal / 2.0;
            var partida = new PontoCoordenada { Nome = "E1", X = 0, Y = 0, Z = 100.0, AzimuteChegada = 90.0 };
            var chegada = new PontoCoordenada
            {
                Nome = "E4",
                X = distanciaTotal + erroXChegada,
                Y = 0 + erroYChegada,
                Z = 100.0 + erroZChegada
            };

            var leituras = new List<LeituraEstacaoTotal>
            {
                new()
                {
                    EstacaoOcupada = "E1", PontoVisado = "E2",
                    DistanciaInclinada = dh, AnguloVertical = 90.0,
                    AnguloHorizontal = 0.0,
                    AlturaInstrumento = 1.5, AlturaPrisma = 1.5,
                    Tipo = TipoLeitura.Poligonal
                },
                new()
                {
                    EstacaoOcupada = "E2", PontoVisado = "E4",
                    DistanciaInclinada = dh, AnguloVertical = 90.0,
                    AnguloHorizontal = 180.0,
                    AlturaInstrumento = 1.5, AlturaPrisma = 1.5,
                    Tipo = TipoLeitura.Poligonal
                }
            };

            return new CompensacaoPoligonalInputDTO
            {
                PontoPartida   = partida,
                PontoChegada   = chegada,
                AzimuteInicial = 90.0,
                Leituras       = leituras,
                PoligonalBruta = new List<PontoCoordenada> { partida },
                Tolerancias    = tolerancias ?? ParametrosTolerancia.Padrao,
                Metadados      = new MetadadosCenario
                {
                    TipoCenario   = TipoCenarioPoligonal.VerificacaoLinhaBase,
                    PartidaX = 0, PartidaY = 0, PartidaZ = 100.0,
                    ChegadaX = distanciaTotal + erroXChegada,
                    ChegadaY = erroYChegada,
                    ChegadaZ = 100.0 + erroZChegada,
                    NomeChegada = "E4"
                }
            };
        }

        // ──────────────────────────────────────────────────────────────────────────────
        // 1. Cálculo de discrepâncias em cenário sem erro
        // ──────────────────────────────────────────────────────────────────────────────

        [Fact]
        public void TransporteAnalitico_SemErro_ProduzeDiscrepanciasZero()
        {
            var strategy = new VerificacaoLinhaBaseStrategy();
            var input = CriarInputLinhaReta(distanciaTotal: 100.0);

            var resultado = strategy.Compensar(input);

            Assert.NotNull(resultado.LaudoLinhaBase);
            var laudo = resultado.LaudoLinhaBase;

            Assert.Equal(0.0, laudo.DeltaEsteMetros,  precision: 6);
            Assert.Equal(0.0, laudo.DeltaNorteMetros, precision: 6);
            Assert.Equal(0.0, laudo.DeltaZMetros,     precision: 6);
            Assert.Equal(0.0, laudo.ErroLinearMm,     precision: 3);
            Assert.True(laudo.Aprovado);
        }

        // ──────────────────────────────────────────────────────────────────────────────
        // 2. Aprovação com discrepância dentro da tolerância
        // ──────────────────────────────────────────────────────────────────────────────

        [Fact]
        public void Verificacao_DiscrepanciaDentroTolerancia_Aprovado()
        {
            var strategy = new VerificacaoLinhaBaseStrategy();
            // Tolerância Padrão (1:12000) para 100 m: Tl = 100/12000 ≈ 8.33 mm
            // Erro de 3 mm deve aprovar
            var input = CriarInputLinhaReta(distanciaTotal: 100.0, erroXChegada: 0.003);

            var resultado = strategy.Compensar(input);

            Assert.True(resultado.AprovadoNorma);
            Assert.NotNull(resultado.LaudoLinhaBase);
            Assert.True(resultado.LaudoLinhaBase.Aprovado);
            Assert.Empty(resultado.LaudoLinhaBase.MotivoReprovacao);
        }

        // ──────────────────────────────────────────────────────────────────────────────
        // 3. Reprovação por erro linear excessivo
        // ──────────────────────────────────────────────────────────────────────────────

        [Fact]
        public void Verificacao_ErroLinearExcessivo_Reprovado()
        {
            var strategy = new VerificacaoLinhaBaseStrategy();
            // Tolerância ClasseIP (1:10000) para 100 m: Tl = 100/10000 = 10 mm
            // Erro de 50 mm deve reprovar
            var input = CriarInputLinhaReta(
                distanciaTotal: 100.0,
                erroXChegada: 0.050,
                tolerancias: ParametrosTolerancia.ClasseIP);

            var resultado = strategy.Compensar(input);

            Assert.False(resultado.AprovadoNorma);
            Assert.NotNull(resultado.LaudoLinhaBase);
            Assert.False(resultado.LaudoLinhaBase.Aprovado);
            Assert.Contains("Erro linear", resultado.LaudoLinhaBase.MotivoReprovacao);
        }

        // ──────────────────────────────────────────────────────────────────────────────
        // 4. DTO: campos ErroX / ErroY / ErroLinearTotal populados corretamente
        // ──────────────────────────────────────────────────────────────────────────────

        [Fact]
        public void Verificacao_ResultadoDTO_CamposPopuladosCorretamente()
        {
            var strategy = new VerificacaoLinhaBaseStrategy();
            double erroX = 0.012; // 12 mm
            var input = CriarInputLinhaReta(distanciaTotal: 56.56, erroXChegada: erroX);

            var resultado = strategy.Compensar(input);

            // ErroX = ΔE = coord_calculada.X - chegada.X
            Assert.Equal(-erroX, resultado.ErroX, precision: 5);
            Assert.NotNull(resultado.LaudoLinhaBase);
            Assert.Equal(-erroX, resultado.LaudoLinhaBase.DeltaEsteMetros, precision: 5);
            Assert.Equal(Math.Abs(erroX) * 1000.0, resultado.LaudoLinhaBase.ErroLinearMm, precision: 2);
        }

        // ──────────────────────────────────────────────────────────────────────────────
        // 5. Benchmark 121377.FBK — linha de base E1→E4 ≈ 56.560 m, Δ ≈ 3 mm
        // ──────────────────────────────────────────────────────────────────────────────

        [Fact]
        public void Benchmark_LinhaBase56560m_DiscrepanciaMaxima3mm()
        {
            var strategy = new VerificacaoLinhaBaseStrategy();
            var input = CriarInputLinhaReta(
                distanciaTotal: 56.560,
                erroXChegada: 0.003,  // 3 mm de discrepância em E
                tolerancias: ParametrosTolerancia.Padrao);

            var resultado = strategy.Compensar(input);
            var laudo = resultado.LaudoLinhaBase;

            Assert.NotNull(laudo);
            Assert.True(laudo.Aprovado,
                $"A discrepância de 3 mm deveria aprovar. Motivo: {laudo.MotivoReprovacao}");
            Assert.Equal(3.0, laudo.ErroLinearMm, precision: 1);

            double denominadorEsperado = 56.560 / 0.003;
            Assert.Equal(denominadorEsperado, 1.0 / laudo.PrecisaoRelativa, precision: 0);
        }

        // ──────────────────────────────────────────────────────────────────────────────
        // 6. Formatação dos campos textuais do laudo
        // ──────────────────────────────────────────────────────────────────────────────

        [Fact]
        public void LaudoFormatacao_CamposTextuais_FormatoCorreto()
        {
            var strategy = new VerificacaoLinhaBaseStrategy();
            var input = CriarInputLinhaReta(distanciaTotal: 100.0, erroXChegada: 0.0124);
            var laudo = strategy.Compensar(input).LaudoLinhaBase!;

            Assert.Equal("-12.4 mm", laudo.DeltaEsteMmFormatado);
            Assert.StartsWith("+12.4", laudo.ErroLinearFormatado);
            Assert.Contains(":", laudo.PrecisaoRelativaFormatada);
        }

        // ──────────────────────────────────────────────────────────────────────────────
        // 7. Guard: leituras vazias → reprovação com mensagem clara
        // ──────────────────────────────────────────────────────────────────────────────

        [Fact]
        public void Guard_LeiturasVazias_RetornaReprovado()
        {
            var strategy = new VerificacaoLinhaBaseStrategy();
            var input = new CompensacaoPoligonalInputDTO
            {
                PontoPartida   = new PontoCoordenada { Nome = "E1", X = 0, Y = 0, Z = 100 },
                PontoChegada   = new PontoCoordenada { Nome = "E4", X = 100, Y = 0, Z = 100 },
                Leituras       = new List<LeituraEstacaoTotal>(),
                PoligonalBruta = new List<PontoCoordenada>(),
                Tolerancias    = ParametrosTolerancia.Padrao,
                Metadados      = new MetadadosCenario()
            };

            var resultado = strategy.Compensar(input);

            Assert.False(resultado.AprovadoNorma);
            Assert.Contains("Nenhuma leitura", resultado.AlertaReprovacao);
            Assert.Null(resultado.LaudoLinhaBase);
        }

        // ──────────────────────────────────────────────────────────────────────────────
        // 8. Guard: ponto de chegada não informado → reprovação com mensagem clara
        // ──────────────────────────────────────────────────────────────────────────────

        [Fact]
        public void Guard_SemCoordenadaChegada_RetornaReprovado()
        {
            var strategy = new VerificacaoLinhaBaseStrategy();
            var input = new CompensacaoPoligonalInputDTO
            {
                PontoPartida   = new PontoCoordenada { Nome = "E1", X = 0, Y = 0, Z = 100 },
                PontoChegada   = new PontoCoordenada { Nome = "E4", X = 0, Y = 0, Z = 0 },
                Leituras = new List<LeituraEstacaoTotal>
                {
                    new() { DistanciaInclinada = 50, AnguloVertical = 90, AnguloHorizontal = 0, Tipo = TipoLeitura.Poligonal }
                },
                PoligonalBruta = new List<PontoCoordenada>(),
                Tolerancias    = ParametrosTolerancia.Padrao,
                Metadados      = new MetadadosCenario()
            };

            var resultado = strategy.Compensar(input);

            Assert.False(resultado.AprovadoNorma);
            Assert.Contains("coordenadas conhecidas", resultado.AlertaReprovacao);
            Assert.Null(resultado.LaudoLinhaBase);
        }

        // ──────────────────────────────────────────────────────────────────────────────
        // 9. CompensacaoStrategyFactory inclui VerificacaoLinhaBase
        // ──────────────────────────────────────────────────────────────────────────────

        [Fact]
        public void Factory_VerificacaoLinhaBase_InstanciaCorreta()
        {
            var factory = new CompensacaoStrategyFactory();
            var strategy = factory.Criar(TipoCenarioPoligonal.VerificacaoLinhaBase);

            Assert.IsType<VerificacaoLinhaBaseStrategy>(strategy);
        }

        // ──────────────────────────────────────────────────────────────────────────────
        // 10. LaudoDiscrepanciaLinhaBase: PrecisaoRelativaFormatada com precisão zero
        // ──────────────────────────────────────────────────────────────────────────────

        [Fact]
        public void Laudo_PrecisaoZero_FormatadoComo1Infinito()
        {
            var laudo = new LaudoDiscrepanciaLinhaBase
            {
                PrecisaoRelativa = 0.0
            };

            Assert.Equal("1 : ∞", laudo.PrecisaoRelativaFormatada);
        }

        // ──────────────────────────────────────────────────────────────────────────────
        // 11. Condição de contorno: Poligonal Fechada sobre si mesma (Distância Teórica = 0)
        // ──────────────────────────────────────────────────────────────────────────────

        [Fact]
        public void VerificacaoLinhaBase_PoligonalFechadaSobreMesmoMarco_AdotaFechamentoAngularDaReERejeitaFalsoPositivo()
        {
            // Arrange: Poligonal triangular fechada A -> B -> C -> A (sem mystery guests, puro em memória)
            var marcoA = new PontoCoordenada { Nome = "A", X = 721803.217, Y = 7702490.066, Z = 650.354 };

            var leituras = new List<LeituraEstacaoTotal>
            {
                new() { EstacaoOcupada = "A", PontoVisado = "B", DistanciaInclinada = 50.662, AnguloVertical = ConversorAngulos.DeFormatoCompacto(90.5033), AnguloHorizontal = ConversorAngulos.DeFormatoCompacto(34.2821), AlturaInstrumento = 1.58, AlturaPrisma = 1.58, Tipo = TipoLeitura.Poligonal },
                new() { EstacaoOcupada = "B", PontoVisado = "C", DistanciaInclinada = 61.282, AnguloVertical = ConversorAngulos.DeFormatoCompacto(88.1118), AnguloHorizontal = ConversorAngulos.DeFormatoCompacto(117.3823), AlturaInstrumento = 1.63, AlturaPrisma = 1.58, Tipo = TipoLeitura.Poligonal },
                new() { EstacaoOcupada = "C", PontoVisado = "A", DistanciaInclinada = 95.897, AnguloVertical = ConversorAngulos.DeFormatoCompacto(90.4622), AnguloHorizontal = ConversorAngulos.DeFormatoCompacto(27.5417), AlturaInstrumento = 1.54, AlturaPrisma = 1.58, Tipo = TipoLeitura.Poligonal }
            };

            var input = new CompensacaoPoligonalInputDTO
            {
                PontoPartida   = marcoA,
                PontoChegada   = marcoA, // Distância Teórica == 0.000 m (fechamento sobre o mesmo vértice)
                AzimuteInicial = ConversorAngulos.DeFormatoCompacto(189.21008), // Azimute A -> B (189° 21' 00.8")
                AnguloFechamento = 0.0,
                Leituras       = leituras,
                PoligonalBruta = new List<PontoCoordenada> { marcoA },
                Tolerancias    = ParametrosTolerancia.PoligonalTrigonometrica,
                Metadados      = new MetadadosCenario
                {
                    TipoCenario = TipoCenarioPoligonal.VerificacaoLinhaBase,
                    PartidaX = marcoA.X, PartidaY = marcoA.Y, PartidaZ = marcoA.Z,
                    ChegadaX = marcoA.X, ChegadaY = marcoA.Y, ChegadaZ = marcoA.Z,
                    NomeChegada = "A"
                }
            };

            var strategy = new VerificacaoLinhaBaseStrategy();

            // Act
            var resultado = strategy.Compensar(input);

            // Assert com FluentAssertions e tolerâncias explícitas (NBR 13.133)
            resultado.LaudoLinhaBase.Should().NotBeNull();
            var laudo = resultado.LaudoLinhaBase!;

            laudo.DistanciaTeórica.Should().BeLessThan(1e-4, "partida e chegada coincidem espacialmente");
            laudo.ErroLinearMm.Should().BeLessThan(laudo.ToleranciaLinearMm, "erro linear de 12 mm deve ser conforme");
            laudo.ErroAngularSegundos.Should().BeLessThan(laudo.ToleranciaAngularSegundos, "o erro angular deve refletir o fechamento da poligonal e não o vetor singular de 25 graus");
            laudo.Aprovado.Should().BeTrue("a poligonal fechada atende perfeitamente às tolerâncias da NBR 13.133");
        }

        // ===================== origem: VerificacaoLinhaBaseDimensionalTests.cs =====================

        private static CompensacaoPoligonalInputDTO CriarCenarioLinhaBase(
            double distanciaTotal,
            double erroXChegada,
            double erroYChegada,
            double erroZChegada,
            ParametrosTolerancia? tolerancias = null)
        {
            double dh = distanciaTotal / 2.0;
            var partida = new PontoCoordenada
            {
                Nome = "E1",
                X = 0,
                Y = 0,
                Z = 100.0,
                AzimuteChegada = 90.0
            };

            var chegada = new PontoCoordenada
            {
                Nome = "E4",
                X = distanciaTotal + erroXChegada,
                Y = 0 + erroYChegada,
                Z = 100.0 + erroZChegada
            };

            var leituras = new List<LeituraEstacaoTotal>
            {
                new()
                {
                    EstacaoOcupada = "E1",
                    PontoVisado = "E2",
                    DistanciaInclinada = dh,
                    AnguloVertical = 90.0,
                    AnguloHorizontal = 0.0,
                    AlturaInstrumento = 1.5,
                    AlturaPrisma = 1.5,
                    Tipo = TipoLeitura.Poligonal
                },
                new()
                {
                    EstacaoOcupada = "E2",
                    PontoVisado = "E4",
                    DistanciaInclinada = dh,
                    AnguloVertical = 90.0,
                    AnguloHorizontal = 180.0,
                    AlturaInstrumento = 1.5,
                    AlturaPrisma = 1.5,
                    Tipo = TipoLeitura.Poligonal
                }
            };

            return new CompensacaoPoligonalInputDTO
            {
                PontoPartida = partida,
                PontoChegada = chegada,
                AzimuteInicial = 90.0,
                Leituras = leituras,
                PoligonalBruta = new List<PontoCoordenada> { partida },
                Tolerancias = tolerancias ?? ParametrosTolerancia.Padrao,
                Metadados = new MetadadosCenario
                {
                    TipoCenario = TipoCenarioPoligonal.VerificacaoLinhaBase,
                    PartidaX = 0,
                    PartidaY = 0,
                    PartidaZ = 100.0,
                    ChegadaX = distanciaTotal + erroXChegada,
                    ChegadaY = erroYChegada,
                    ChegadaZ = 100.0 + erroZChegada,
                    NomeChegada = "E4"
                }
            };
        }

        [Fact]
        public void FechamentoLinear_ComDiscrepancia3D_SegregaErroPlanar2DEErroEspacial3D()
        {
            // Arrange: deltaE = -0.003 m (3 mm), deltaN = -0.004 m (4 mm), deltaZ = -0.020 m (20 mm)
            // Erro planar esperado: sqrt(0.003^2 + 0.004^2) = 0.005 m (5.0 mm)
            // Erro espacial 3D esperado: sqrt(0.003^2 + 0.004^2 + 0.020^2) = sqrt(0.000425) ~= 0.0206155 m (20.6155 mm)
            var strategy = new VerificacaoLinhaBaseStrategy();
            var input = CriarCenarioLinhaBase(
                distanciaTotal: 100.0,
                erroXChegada: 0.003,
                erroYChegada: 0.004,
                erroZChegada: 0.020);

            // Act
            var resultado = strategy.Compensar(input);

            // Assert: Segregação Planar 2D (ResultadoCompensacaoDTO)
            Assert.Equal(0.005, resultado.ErroLinearTotal, precision: 6);
            Assert.Equal(-0.003, resultado.ErroX, precision: 6);
            Assert.Equal(-0.004, resultado.ErroY, precision: 6);

            // Assert: Segregação Altimétrica 1D
            Assert.Equal(-0.020, resultado.ErroAltimetrico, precision: 6);

            // Assert: MemoriaAjustamentoDto (Segregação 2D vs 3D)
            var memoria = resultado.Memorial?.Ajustamento;
            Assert.NotNull(memoria);
            Assert.Equal(0.005, memoria.ErroFechamentoLinearMetros, precision: 6);
            Assert.Equal(Math.Sqrt(0.000425), memoria.ErroEspacial3DMetros, precision: 6);
            Assert.Equal(-0.020, memoria.ErroAltimetricoMetros, precision: 6);

            // Assert: LaudoDiscrepanciaLinhaBase (Diagnósticos e Decomposição)
            var laudo = resultado.LaudoLinhaBase;
            Assert.NotNull(laudo);
            Assert.Equal(5.0, laudo.ErroLinearMm, precision: 3);
            Assert.Equal(Math.Sqrt(0.000425) * 1000.0, laudo.ErroEspacial3DMm, precision: 3);
            Assert.Equal(Math.Sqrt(0.000425), laudo.ErroEspacial3DMetros, precision: 6);
            Assert.Equal(-0.020, laudo.DeltaZMetros, precision: 6);
            Assert.Equal(-0.003, laudo.DeltaEsteMetros, precision: 6);
            Assert.Equal(-0.004, laudo.DeltaNorteMetros, precision: 6);
        }

        [Fact]
        public void LaudoPericial_QuandoErroPlanarAprovadoMasErro3DSuperaToleranciaLinear_MantemAprovacaoLinearPlanar()
        {
            // Tolerância Linear Classe I P (1:10000) para 100 m = 10.0 mm
            // deltaE = 4 mm, deltaN = 3 mm -> Erro Planar = 5.0 mm (APROVA: 5.0 <= 10.0)
            // deltaZ = 20 mm -> Erro Espacial 3D = 20.6 mm (SUPERARIA Tl se corrompesse a planimetria)
            var strategy = new VerificacaoLinhaBaseStrategy();
            var input = CriarCenarioLinhaBase(
                distanciaTotal: 100.0,
                erroXChegada: 0.004,
                erroYChegada: 0.003,
                erroZChegada: 0.020,
                tolerancias: ParametrosTolerancia.ClasseIP);

            var resultado = strategy.Compensar(input);

            var memoria = resultado.Memorial?.Ajustamento;
            Assert.NotNull(memoria);

            // 1. Segregação Planar 2D: validação de conformidade normativa
            double erroPlanarEsperado = 0.005;
            double tolLinearEsperada = 0.010;
            Assert.Equal(erroPlanarEsperado, memoria.ErroFechamentoLinearMetros, precision: 6);
            Assert.Equal(tolLinearEsperada, memoria.ToleranciaLinearMetros, precision: 6);
            Assert.True(memoria.LinearAprovado, "Fechamento linear planar deve ser aprovado conforme NBR 13.133.");
            Assert.True(resultado.AprovadoNorma, "Aprovação normativa deve considerar apenas fechamentos planar e angular.");

            // 2. Segregação Espacial 3D: diagnóstico escalar exato sem interferência no julgamento 2D
            double erroEspacialEsperado = Math.Sqrt((0.004 * 0.004) + (0.003 * 0.003) + (0.020 * 0.020)); // sqrt(0.000425) ~= 0.0206155 m
            Assert.Equal(erroEspacialEsperado, memoria.ErroEspacial3DMetros, precision: 6);
            Assert.True(memoria.ErroEspacial3DMetros > memoria.ToleranciaLinearMetros,
                "O erro espacial 3D deve superar a tolerância linear planar, comprovando a segregação dimensional estrita.");

            // 3. Laudo Pericial: consistência dimensional das grandezas reportadas
            var laudo = resultado.LaudoLinhaBase;
            Assert.NotNull(laudo);
            Assert.Equal(5.0, laudo.ErroLinearMm, precision: 3);
            Assert.Equal(10.0, laudo.ToleranciaLinearMm, precision: 3);
            Assert.Equal(erroEspacialEsperado * 1000.0, laudo.ErroEspacial3DMm, precision: 3);
            Assert.True(laudo.Aprovado, "O laudo deve ser aprovado pois a tolerância planar foi atendida.");
        }

        [Fact]
        public void FechamentoLinear_ComErroPuramenteAltimetrico_ReportaErroLinearPlanarZero()
        {
            // deltaE = 0, deltaN = 0, deltaZ = 50 mm
            var strategy = new VerificacaoLinhaBaseStrategy();
            var input = CriarCenarioLinhaBase(
                distanciaTotal: 100.0,
                erroXChegada: 0.0,
                erroYChegada: 0.0,
                erroZChegada: 0.050);

            var resultado = strategy.Compensar(input);

            // Segregação Planar 2D
            Assert.Equal(0.0, resultado.ErroLinearTotal, precision: 6);

            // Segregação Altimétrica 1D
            Assert.Equal(-0.050, resultado.ErroAltimetrico, precision: 6);

            var memoria = resultado.Memorial?.Ajustamento;
            Assert.NotNull(memoria);
            Assert.Equal(0.0, memoria.ErroFechamentoLinearMetros, precision: 6);
            Assert.Equal(0.050, memoria.ErroEspacial3DMetros, precision: 6);
            Assert.Equal(-0.050, memoria.ErroAltimetricoMetros, precision: 6);

            var laudo = resultado.LaudoLinhaBase;
            Assert.NotNull(laudo);
            Assert.Equal(0.0, laudo.ErroLinearMm, precision: 3);
            Assert.Equal(50.0, laudo.ErroEspacial3DMm, precision: 3);
            Assert.Equal(-0.050, laudo.DeltaZMetros, precision: 6);
        }

        [Fact]
        public void SegregacaoDimensional_AltimetricoExcedeToleranciaMasPlanarAprova_AvaliaSeparadamente()
        {
            // Classe I P: Tl (1:10000) para 100 m = 10.0 mm.
            // Tz Classe I P (C=1.5): Tz = (1.5 / 1000) * sqrt(0.1) ~= 0.474 mm.
            // deltaE = 1 mm, deltaN = 1 mm -> Erro planar ~= 1.41 mm (APROVA planar: 1.41 <= 10.0 mm).
            // deltaZ = 5 mm -> Erro altimétrico 5 mm (REPROVA altimetria: 5.0 > 0.474 mm).
            var strategy = new VerificacaoLinhaBaseStrategy();
            var input = CriarCenarioLinhaBase(
                distanciaTotal: 100.0,
                erroXChegada: 0.001,
                erroYChegada: 0.001,
                erroZChegada: 0.005,
                tolerancias: ParametrosTolerancia.ClasseIP);

            var resultado = strategy.Compensar(input);
            var memoria = resultado.Memorial?.Ajustamento;

            Assert.NotNull(memoria);

            // Planar 2D: verificação com tolerância esperada exata
            double erroPlanarEsperado = Math.Sqrt((0.001 * 0.001) + (0.001 * 0.001)); // sqrt(0.000002) ~= 0.0014142 m
            Assert.Equal(erroPlanarEsperado, memoria.ErroFechamentoLinearMetros, precision: 6);
            Assert.Equal(0.010, memoria.ToleranciaLinearMetros, precision: 6);
            Assert.True(memoria.LinearAprovado, "Fechamento linear planar deve estar aprovado dentro da tolerância de 10mm");

            // Altimetria 1D: verificação com tolerância altimétrica esperada exata
            double tolAltimetricaEsperada = (1.5 / 1000.0) * Math.Sqrt(0.1); // ~0.00047434 m
            Assert.Equal(-0.005, memoria.ErroAltimetricoMetros, precision: 6);
            Assert.Equal(tolAltimetricaEsperada, memoria.ToleranciaAltimetricaMetros, precision: 6);
            Assert.False(memoria.AltimetricoAprovado, "Fechamento altimétrico deve ser reprovado por exceder a tolerância de 0.474mm");
        }

        [Fact]
        public void SegregacaoDimensional_PlanarExcedeToleranciaMasAltimetricoAprova_AvaliaSeparadamente()
        {
            // Tolerância Padrão: Tl (1:12000) para 100 m = 8.33 mm.
            // Tz Padrão (C=150.0): Tz = (150 / 1000) * sqrt(0.1) ~= 47.43 mm.
            // deltaE = 30 mm, deltaN = 40 mm -> Erro planar = 50 mm (REPROVA planar: 50 > 8.33 mm).
            // deltaZ = 10 mm -> Erro altimétrico 10 mm (APROVA altimetria: 10 < 47.43 mm).
            var strategy = new VerificacaoLinhaBaseStrategy();
            var input = CriarCenarioLinhaBase(
                distanciaTotal: 100.0,
                erroXChegada: 0.030,
                erroYChegada: 0.040,
                erroZChegada: 0.010,
                tolerancias: ParametrosTolerancia.Padrao);

            var resultado = strategy.Compensar(input);
            var memoria = resultado.Memorial?.Ajustamento;

            Assert.NotNull(memoria);

            // Planar 2D: reprovado com tolerância esperada exata (100 / 12000)
            double tolLinearEsperada = 100.0 / 12000.0;
            Assert.Equal(0.050, memoria.ErroFechamentoLinearMetros, precision: 6);
            Assert.Equal(tolLinearEsperada, memoria.ToleranciaLinearMetros, precision: 6);
            Assert.False(memoria.LinearAprovado, "Fechamento linear planar deve ser reprovado por exceder a tolerância");

            // Altimetria 1D: aprovado com tolerância altimétrica esperada exata
            double tolAltimetricaEsperada = (ParametrosTolerancia.Padrao.C / 1000.0) * Math.Sqrt(0.1);
            Assert.Equal(-0.010, memoria.ErroAltimetricoMetros, precision: 6);
            Assert.Equal(tolAltimetricaEsperada, memoria.ToleranciaAltimetricaMetros, precision: 6);
            Assert.True(memoria.AltimetricoAprovado, "Fechamento altimétrico deve ser aprovado dentro da tolerância normativa");

            Assert.False(resultado.AprovadoNorma, "Resultado geral da norma deve ser reprovado devido ao fechamento planar");
        }

        [Fact]
        public void LaudoPericial_FormatacaoCoerenciaDimensional_ProduzTextosEsperados()
        {
            var laudo = new LaudoDiscrepanciaLinhaBase
            {
                NomePontoPartida = "E1",
                NomePontoChegada = "E4",
                DistanciaTeórica = 100.0,
                AzimuteTeóricoGraus = 90.0,
                AzimuteMedidoGraus = 90.0,
                DeltaEsteMetros = -0.003,
                DeltaNorteMetros = -0.004,
                DeltaZMetros = -0.020,
                ErroLinearMm = 5.0,
                ErroEspacial3DMm = 20.6155,
                ErroAngularSegundos = 0.0,
                PrecisaoRelativa = 5.0 / (100.0 * 1000.0),
                ToleranciaLinearMm = 10.0,
                ToleranciaAngularSegundos = 15.0,
                Aprovado = true
            };

            Assert.Equal("+5.0 mm", laudo.ErroLinearFormatado);
            Assert.Equal("+20.6 mm", laudo.ErroEspacial3DFormatado);
            Assert.Equal("-3.0 mm", laudo.DeltaEsteMmFormatado);
            Assert.Equal("-4.0 mm", laudo.DeltaNorteMmFormatado);
            Assert.Equal("-20.0 mm", laudo.DeltaZMmFormatado);
            Assert.Equal(0.0206155, laudo.ErroEspacial3DMetros, precision: 6);
        }
    }
}
