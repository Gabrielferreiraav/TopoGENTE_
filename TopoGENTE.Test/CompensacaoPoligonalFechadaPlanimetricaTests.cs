using System.Collections.Generic;
using TopoGente.Core.Entities;
using TopoGente.Core.Entities.Pericia;
using TopoGente.Core.Strategies;
using Xunit;

namespace TopoGente.Test
{
    /// <summary>
    /// Teste de unidade da compensação planimétrica da poligonal fechada sob o perfil PP da
    /// ABNT NBR 13.133:2021 (Pressman, 2011, pp. 407–409: teste de unidade).
    ///
    /// Operação exercitada: <see cref="CompensacaoFechadaStrategy.Compensar"/>, chamada diretamente
    /// com um <see cref="CompensacaoPoligonalInputDTO"/>.
    ///
    /// Regra matemática verificada (Veiga, Zanetti e Faggion, 2012, p. 148): a correção de cada lance é
    /// proporcional ao seu comprimento, Cx_i = −e_X·L_i/L e Cy_i = −e_Y·L_i/L.
    ///
    /// Todos os valores esperados foram calculados manualmente (aritmética racional exata) a partir das
    /// observações abaixo, sem executar a rotina sob teste.
    /// </summary>
    public class CompensacaoPoligonalFechadaPlanimetricaTests
    {
        // Margem numérica das asserções: 1 µm. Absorve apenas ruído IEEE 754 (cos 90° ≈ 6e-17 etc.).
        // Não confundir com a tolerância topográfica T_L = L/12 000 ≈ 0,050 m, que é a grandeza julgada.
        private const double MargemNumericaMetros = 1e-6;
        private const double MargemNumericaMilimetros = 1e-3;

        // ── Dados de campo (caminhamento bruto E1 → P1 → P2 → P3 → E1) ──
        // Lance | Direção | Azimute | Comprimento
        //   1   | Leste   |   90°   | 100,02 m
        //   2   | Norte   |    0°   | 200,03 m
        //   3   | Oeste   |  270°   | 100,00 m
        //   4   | Sul     |  180°   | 200,00 m
        private const double L1 = 100.02;
        private const double L2 = 200.03;
        private const double L3 = 100.00;
        private const double L4 = 200.00;

        // ── Oráculo (cálculo manual independente) ──
        // L   = 100,02 + 200,03 + 100,00 + 200,00 = 600,05 m
        // e_X = ΣΔX = 100,02 − 100,00 = +0,02 m
        // e_Y = ΣΔY = 200,03 − 200,00 = +0,03 m
        // e_L = √(0,02² + 0,03²) = √0,0013 = 0,036 055 513 m
        // T_L = 600,05 / 12 000 = 0,050 004 167 m   → e_L ≤ T_L (aprovado pelo critério linear)
        // Precisão relativa = e_L / L = 6,008 751 4e-5  (≈ 1:16 642)
        private const double PerimetroEsperado = 600.05;
        private const double ErroXEsperado = 0.02;
        private const double ErroYEsperado = 0.03;
        private const double ErroLinearEsperado = 0.036055512754640;
        private const double ToleranciaLinearEsperada = 600.05 / 12000.0;
        private const double PrecisaoRelativaEsperada = 0.036055512754640 / 600.05;

        // Correção do lance 1: Cx_1 = −0,02·100,02/600,05 = −3,333 722 mm ; Cy_1 = −0,03·100,02/600,05 = −5,000 583 mm
        private const double CorrecaoLance1XMm = -3.333722189818;
        private const double CorrecaoLance1YMm = -5.000583284726;

        // Correções acumuladas até cada vértice, C_k = −e·(ΣL_i, i ≤ k)/L, e coordenadas ajustadas
        // (coordenada bruta acumulada + correção acumulada):
        //   P1: ΣL = 100,02 → Cx = −3,333 722 mm, Cy = −5,000 583 mm
        //       X = 100,02 − 0,003 333 722 = 100,016 666 278 ;  Y = 0 − 0,005 000 583 = −0,005 000 583
        //   P2: ΣL = 300,05 → Cx = −0,02·300,05/600,05 = −10,000 833 mm, Cy = −0,03·300,05/600,05 = −15,001 250 mm
        //       X = 100,02 − 0,010 000 833 = 100,009 999 167 ;  Y = 200,03 − 0,015 001 250 = 200,014 998 750
        //   P3: ΣL = 400,05 → Cx = −13,333 889 mm, Cy = −20,000 833 mm
        //       X = 0,02 − 0,013 333 889 = 0,006 666 111     ;  Y = 200,03 − 0,020 000 833 = 200,009 999 167
        //   E1 (chegada): ΣL = 600,05 → Cx = −20 mm, Cy = −30 mm → (0,02 − 0,02; 0,03 − 0,03) = (0; 0)
        private const double P1XAjustado = 100.016666277810;
        private const double P1YAjustado = -0.005000583285;
        private const double P2XAjustado = 100.009999166736;
        private const double P2YAjustado = 200.014998750104;
        private const double P3XAjustado = 0.006666111157;
        private const double P3YAjustado = 200.009999166736;

        private const double P1CorrecaoAcumXMm = -3.333722189818;
        private const double P1CorrecaoAcumYMm = -5.000583284726;
        private const double P2CorrecaoAcumXMm = -10.000833263895;
        private const double P2CorrecaoAcumYMm = -15.001249895842;

        [Fact]
        public void Compensar_PoligonalFechadaPP2021ComLadosDesiguais_DistribuiCorrecoesProporcionaisAoComprimento()
        {
            // Arrange
            var entrada = CriarEntradaRetanguloComErroDeFechamento();

            // Act
            var resultado = new CompensacaoFechadaStrategy().Compensar(entrada);

            // Assert — fechamento angular nulo e perímetro
            Assert.Equal(0.0, resultado.ErroAngular, 1e-12);
            var memorial = resultado.Memorial!;
            Assert.Equal(PerimetroEsperado, memorial.Lances.PerimetroTotal, MargemNumericaMetros);

            // Assert — diferenças de fechamento e erro linear bruto (antes do rateio)
            Assert.Equal(ErroXEsperado, resultado.ErroX, MargemNumericaMetros);
            Assert.Equal(ErroYEsperado, resultado.ErroY, MargemNumericaMetros);
            Assert.Equal(ErroLinearEsperado, resultado.ErroLinearTotal, MargemNumericaMetros);
            Assert.Equal(PrecisaoRelativaEsperada, resultado.PrecisaoRelativa, 1e-9);

            // Assert — julgamento pelo critério linear da NBR 13.133:2021 (PP)
            var ajuste = memorial.Ajustamento;
            Assert.Equal(EdicaoNorma13133Enum.Nbr13133_2021, ajuste.EdicaoNorma);
            Assert.Equal(40.0, ajuste.ToleranciaAngularSegundos, 1e-9); // 3·5"·√4 + 10" (item 5.6.6 a)
            Assert.True(ajuste.AngularAprovado);
            Assert.Equal(ToleranciaLinearEsperada, ajuste.ToleranciaLinearMetros, 1e-9);
            Assert.Equal(ErroLinearEsperado, ajuste.ErroFechamentoLinearMetros, MargemNumericaMetros);
            Assert.Equal(PrecisaoRelativaEsperada, ajuste.PrecisaoRelativaObtida, 1e-9);
            Assert.True(ajuste.LinearAprovado);
            Assert.True(resultado.AprovadoNorma);
            Assert.Empty(resultado.AlertaReprovacao);
            Assert.Equal(TipoEstrategiaAjustamento.Bowditch, ajuste.Tipo);

            // Assert — correção do primeiro lance (deslocamento corrigido − deslocamento bruto)
            var poligonal = resultado.PoligonalCompensada;
            Assert.Equal(5, poligonal.Count);
            double correcaoLance1XMm = ((poligonal[1].X - poligonal[0].X) - L1) * 1000.0;
            double correcaoLance1YMm = (poligonal[1].Y - poligonal[0].Y) * 1000.0;
            Assert.Equal(CorrecaoLance1XMm, correcaoLance1XMm, MargemNumericaMilimetros);
            Assert.Equal(CorrecaoLance1YMm, correcaoLance1YMm, MargemNumericaMilimetros);

            // Assert — coordenadas ajustadas de vértices intermediários (acumulação manual)
            Assert.Equal(P1XAjustado, poligonal[1].X, MargemNumericaMetros);
            Assert.Equal(P1YAjustado, poligonal[1].Y, MargemNumericaMetros);
            Assert.Equal(P2XAjustado, poligonal[2].X, MargemNumericaMetros);
            Assert.Equal(P2YAjustado, poligonal[2].Y, MargemNumericaMetros);
            Assert.Equal(P3XAjustado, poligonal[3].X, MargemNumericaMetros);
            Assert.Equal(P3YAjustado, poligonal[3].Y, MargemNumericaMetros);

            // Assert — a posição final ajustada retorna à partida
            Assert.Equal(0.0, poligonal[4].X, MargemNumericaMetros);
            Assert.Equal(0.0, poligonal[4].Y, MargemNumericaMetros);

            // Assert — rateio registrado no memorial: correções acumuladas até P1 e P2
            var rateio = ajuste.RateioVertices;
            Assert.Equal(5, rateio.Count);
            Assert.Equal("P1", rateio[1].NomeVertice);
            Assert.Equal(L1, rateio[1].DistanciaAcumulada, MargemNumericaMetros);
            Assert.Equal(P1CorrecaoAcumXMm, rateio[1].CorrecaoEMilimetros, MargemNumericaMilimetros);
            Assert.Equal(P1CorrecaoAcumYMm, rateio[1].CorrecaoNMilimetros, MargemNumericaMilimetros);
            Assert.Equal(P1XAjustado, rateio[1].CoordenadaECompensada, MargemNumericaMetros);
            Assert.Equal(P1YAjustado, rateio[1].CoordenadaNCompensada, MargemNumericaMetros);

            Assert.Equal("P2", rateio[2].NomeVertice);
            Assert.Equal(L1 + L2, rateio[2].DistanciaAcumulada, MargemNumericaMetros);
            Assert.Equal(P2CorrecaoAcumXMm, rateio[2].CorrecaoEMilimetros, MargemNumericaMilimetros);
            Assert.Equal(P2CorrecaoAcumYMm, rateio[2].CorrecaoNMilimetros, MargemNumericaMilimetros);
            Assert.Equal(P2XAjustado, rateio[2].CoordenadaECompensada, MargemNumericaMetros);
            Assert.Equal(P2YAjustado, rateio[2].CoordenadaNCompensada, MargemNumericaMetros);

            // Assert — influência do comprimento: o lance 2 (200,03 m) recebe correção (200,03/100,02 ≈ 2,0×)
            // maior que a do lance 1 (100,02 m); as correções não são uniformes por estação.
            double correcaoLance2XMm = rateio[2].CorrecaoEMilimetros - rateio[1].CorrecaoEMilimetros;
            Assert.Equal(L2 / L1, correcaoLance2XMm / rateio[1].CorrecaoEMilimetros, 1e-6);
        }

        /// <summary>
        /// Monta o DTO de entrada com observações, azimutes e coordenadas brutas coerentes entre si.
        /// A estratégia lê: distâncias e desníveis das <c>Leituras</c>; azimutes de
        /// <c>PoligonalBruta[i+1].AzimuteChegada</c>; o azimute da ré inicial em <c>AzimuteInicial</c>.
        /// Com <c>PossuiVisadaFechamentoExterna = false</c>, o erro angular é Σα − (n − 2)·180°.
        /// Ré inicial em E1 = P3 (Az. 0°); α_i = Az_vante − Az_ré = 90° em todas as estações → Σα = 360° → e_α = 0.
        /// </summary>
        private static CompensacaoPoligonalInputDTO CriarEntradaRetanguloComErroDeFechamento()
        {
            var e1 = new PontoCoordenada { Nome = "E1", X = 0.0, Y = 0.0, Z = 100.0, EhPontoPoligonal = true, AzimuteChegada = 0.0 };
            var p1 = new PontoCoordenada { Nome = "P1", X = 100.02, Y = 0.0, Z = 100.0, EhPontoPoligonal = true, AzimuteChegada = 90.0 };
            var p2 = new PontoCoordenada { Nome = "P2", X = 100.02, Y = 200.03, Z = 100.0, EhPontoPoligonal = true, AzimuteChegada = 0.0 };
            var p3 = new PontoCoordenada { Nome = "P3", X = 0.02, Y = 200.03, Z = 100.0, EhPontoPoligonal = true, AzimuteChegada = 270.0 };
            var e1Chegada = new PontoCoordenada { Nome = "E1", X = 0.02, Y = 0.03, Z = 100.0, EhPontoPoligonal = true, AzimuteChegada = 180.0 };

            var leituras = new List<LeituraEstacaoTotal>
            {
                CriarVante("E1", "P1", L1),
                CriarVante("P1", "P2", L2),
                CriarVante("P2", "P3", L3),
                CriarVante("P3", "E1", L4)
            };

            return new CompensacaoPoligonalInputDTO
            {
                Metadados = new MetadadosCenario
                {
                    TipoCenario = TipoCenarioPoligonal.Fechada,
                    NomeRe = "P3",
                    Tolerancias = ParametrosTolerancia.PoligonalPrincipalPP
                },
                PontoPartida = e1,
                PontoChegada = e1,
                AzimuteInicial = 0.0,
                NumeroEstacoesAngulares = 4,
                PossuiVisadaFechamentoExterna = false,
                Leituras = leituras,
                PoligonalBruta = new List<PontoCoordenada> { e1, p1, p2, p3, e1Chegada },
                Tolerancias = ParametrosTolerancia.PoligonalPrincipalPP
            };
        }

        // Visada horizontal (zenital 90°) com hi = hp → desnível nulo; ângulo horizontal horário ré→vante = 90°.
        private static LeituraEstacaoTotal CriarVante(string estacao, string visado, double distancia) => new()
        {
            EstacaoOcupada = estacao,
            PontoVisado = visado,
            AnguloHorizontal = 90.0,
            AnguloVertical = 90.0,
            DistanciaInclinada = distancia,
            AlturaInstrumento = 1.50,
            AlturaPrisma = 1.50,
            Tipo = TipoLeitura.Poligonal,
            Purpose = "vante"
        };
    }
}
