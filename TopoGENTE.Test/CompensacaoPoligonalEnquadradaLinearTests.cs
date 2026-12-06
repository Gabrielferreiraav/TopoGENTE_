using System.Collections.Generic;
using Xunit;
using TopoGente.Core.Entities;
using TopoGente.Core.Strategies;

namespace TopoGente.Test
{
    /// <summary>
    /// Domínio: Tolerância de Precisão Relativa Linear em Poligonal Enquadrada (NBR 13.133).
    /// </summary>
    public class CompensacaoPoligonalEnquadradaLinearTests
    {
        [Fact]
        public void Compensar_QuandoPrecisaoLinearSuperaPisoNormativo_AprovaLevantamento()
        {
            var pontoPartida = new PontoCoordenada { X = 0, Y = 0, Z = 0, Nome = "M1", AzimuteChegada = 90.0 };
            var pontoChegada = new PontoCoordenada { X = 999.95, Y = 0, Z = 0, Nome = "M2" };

            var leituras = new List<LeituraEstacaoTotal>
            {
                new LeituraEstacaoTotal { DistanciaInclinada = 1000.0, AnguloHorizontal = 180.0, AnguloVertical = 90.0, AlturaInstrumento = 0, AlturaPrisma = 0 }
            };

            // Injeção da malha com fechamento angular perfeito. 
            // Az. Calculado: 90 + 180 = 270. Az. Fechamento: 270 + 180 = 450 -> 90. Erro Angular = 0.
            var poligonalBruta = new List<PontoCoordenada>
            {
                pontoPartida,
                new PontoCoordenada { X = 1000.0, Y = 0, Z = 0, Nome = "M2", AzimuteChegada = 90.0 }
            };

            var entrada = new CompensacaoPoligonalInputDTO
            {
                PontoPartida = pontoPartida,
                PontoChegada = pontoChegada,
                AzimuteInicial = 90.0,
                AzimuteChegada = 90.0,
                AnguloFechamento = 180.0,
                Leituras = leituras,
                PoligonalBruta = poligonalBruta,
                Tolerancias = ParametrosTolerancia.PoligonalPrincipalPP
            };

            var strategy = new CompensacaoStrategyFactory().Criar(TipoCenarioPoligonal.Enquadrada);
            var resultado = strategy.Compensar(entrada);

            // Assert: Oráculo aprova a precisão planimétrica de 1:20.000 (superior ao piso 1:12.000)
            Assert.True(resultado.AprovadoNorma);
            Assert.Empty(resultado.AlertaReprovacao);
        }

        [Fact]
        public void Compensar_QuandoPrecisaoLinearInferiorAoExigido_ReprovaLevantamento()
        {
            // A leitura gera 1000m. A chegada teórica exige 998.0m. 
            // Erro forjado no oráculo será de 2.0m. Precisão Relativa de 1:500.
            var pontoPartida = new PontoCoordenada { X = 0, Y = 0, Z = 0, Nome = "M1", AzimuteChegada = 90.0 };
            var pontoChegada = new PontoCoordenada { X = 998.0, Y = 0, Z = 0, Nome = "M2" };

            var leituras = new List<LeituraEstacaoTotal>
            {
                new LeituraEstacaoTotal { DistanciaInclinada = 1000.0, AnguloVertical = 90.0, AnguloHorizontal = 180.0, AlturaInstrumento = 0, AlturaPrisma = 0 }
            };

            var poligonalBruta = new List<PontoCoordenada>
            {
                pontoPartida,
                new PontoCoordenada { X = 1000.0, Y = 0, Z = 0, Nome = "M2", AzimuteChegada = 90.0 }
            };

            var entrada = new CompensacaoPoligonalInputDTO
            {
                PontoPartida = pontoPartida,
                PontoChegada = pontoChegada,
                AzimuteInicial = 90.0,
                AzimuteChegada = 90.0,
                AnguloFechamento = 180.0,
                Leituras = leituras,
                PoligonalBruta = poligonalBruta,
                Tolerancias = ParametrosTolerancia.PoligonalPrincipalPP
            };

            var strategy = new CompensacaoStrategyFactory().Criar(TipoCenarioPoligonal.Enquadrada);
            var resultado = strategy.Compensar(entrada);

            // Assert: O mascaramento angular foi evitado. O sistema falha exclusivamente pelo limite linear.
            Assert.False(resultado.AprovadoNorma);
            Assert.Contains("inferior ao exigido (1:12000)", resultado.AlertaReprovacao);
        }

        // ─────────────────────────────────────────────────────────────────────────────
        // Análise de valores-limite do critério linear — NBR 13.133:2021, itens 5.6.5(b) e 5.6.6(b)
        // (Pressman, 2011, pp. 441–442: particionamento de equivalência e valores-limite).
        //
        // Operação exercitada : CompensacaoEnquadradaStrategy.Compensar (via CompensacaoStrategyFactory).
        // Dados constantes    : partida M1 (0; 0; 0), Az. de partida 90° (leste), um lance de
        //                       1 200,00 m horizontal (zenital 90°, hi = hp = 0) → X calculado = 1 200,00 m;
        //                       fechamento angular nulo (90 + 180 + 180 ≡ 90°) e desnível nulo.
        // Variável            : somente o X de referência do ponto de chegada M2.
        // Oráculo (manual)    : e_L = |1 200,00 − X_ref|;  T_L = L / 12 000 = 1 200 / 12 000 = 0,10 m.
        //                       Aprova ⇔ e_L ≤ T_L (a igualdade é aceita pela regra normativa).
        // Margem da asserção  : 1e-9 m sobre e_L (ruído de representação IEEE 754); não se confunde com
        //                       a tolerância topográfica T_L = 0,10 m, que é a grandeza julgada.
        // ─────────────────────────────────────────────────────────────────────────────
        private const double PerimetroFronteiraMetros = 1200.0;
        private const double ToleranciaLinearPP2021Metros = 1200.0 / 12000.0; // 0,10 m (oráculo)
        private const double MargemNumericaMetros = 1e-9;

        [Theory]
        [InlineData(1199.91, 0.09, true)]  // abaixo da fronteira  → aprova
        [InlineData(1199.90, 0.10, true)]  // na fronteira (e_L = T_L) → aprova
        [InlineData(1199.89, 0.11, false)] // acima da fronteira  → reprova pelo critério linear
        public void Compensar_FronteiraDoFechamentoLinearPP2021_DecideConformeLimite1Para12000(
            double xReferenciaChegada,
            double erroLinearEsperado,
            bool aprovacaoEsperada)
        {
            // Arrange
            var pontoPartida = new PontoCoordenada { X = 0, Y = 0, Z = 0, Nome = "M1", AzimuteChegada = 90.0 };
            var pontoChegada = new PontoCoordenada { X = xReferenciaChegada, Y = 0, Z = 0, Nome = "M2" };

            var leituras = new List<LeituraEstacaoTotal>
            {
                new LeituraEstacaoTotal { PontoVisado = "M2", DistanciaInclinada = PerimetroFronteiraMetros, AnguloHorizontal = 180.0, AnguloVertical = 90.0, AlturaInstrumento = 0, AlturaPrisma = 0 }
            };

            var poligonalBruta = new List<PontoCoordenada>
            {
                pontoPartida,
                new PontoCoordenada { X = PerimetroFronteiraMetros, Y = 0, Z = 0, Nome = "M2", AzimuteChegada = 90.0 }
            };

            var entrada = new CompensacaoPoligonalInputDTO
            {
                PontoPartida = pontoPartida,
                PontoChegada = pontoChegada,
                AzimuteInicial = 90.0,
                AzimuteChegada = 90.0,
                AnguloFechamento = 180.0,
                Leituras = leituras,
                PoligonalBruta = poligonalBruta,
                Tolerancias = ParametrosTolerancia.PoligonalPrincipalPP
            };

            // Act
            var strategy = new CompensacaoStrategyFactory().Criar(TipoCenarioPoligonal.Enquadrada);
            var resultado = strategy.Compensar(entrada);

            // Assert — grandeza calculada (margem numérica, não a tolerância topográfica)
            Assert.Equal(erroLinearEsperado, resultado.ErroLinearTotal, MargemNumericaMetros);
            Assert.Equal(erroLinearEsperado / PerimetroFronteiraMetros, resultado.PrecisaoRelativa, MargemNumericaMetros);

            // Assert — condições mantidas constantes (o julgamento não depende delas)
            var ajuste = resultado.Memorial!.Ajustamento;
            Assert.Equal(0.0, resultado.ErroAngular, 1e-12);
            Assert.True(ajuste.AngularAprovado);
            Assert.True(ajuste.AltimetricoAprovado);
            Assert.Equal(ToleranciaLinearPP2021Metros, ajuste.ToleranciaLinearMetros, MargemNumericaMetros);

            // Assert — decisão pelo critério linear (campo específico de conformidade)
            Assert.Equal(aprovacaoEsperada, ajuste.LinearAprovado);
            Assert.Equal(aprovacaoEsperada, resultado.AprovadoNorma);

            if (aprovacaoEsperada)
            {
                Assert.Empty(resultado.AlertaReprovacao);
            }
            else
            {
                // A rejeição decorre do fechamento linear, e não do angular ou do altimétrico.
                Assert.StartsWith("Precisão Linear", resultado.AlertaReprovacao);
                Assert.Contains("inferior ao exigido (1:12000)", resultado.AlertaReprovacao);
            }
        }
    }
}
