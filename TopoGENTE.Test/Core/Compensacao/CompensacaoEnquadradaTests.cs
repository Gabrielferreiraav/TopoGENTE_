using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using TopoGente.Core.Entities;
using TopoGente.Core.Strategies;
using TopoGente.Test.Builders;
using Xunit;

namespace TopoGente.Test
{
    /// <summary>
    /// CompensacaoEnquadradaStrategy: entradas inválidas, fechamento angular, linear e altimétrico
    /// e distribuição das correções (NBR 13133:2021). A regra altimétrica comum à fechada
    /// está em FechamentoAltimetricoRegraUnicaTests.
    /// </summary>
    public class CompensacaoEnquadradaTests
    {
        // ===================== origem: CompensacaoEnquadradaDistribuicaoLinearTests.cs =====================

        private static CompensacaoPoligonalInputDTO CriarEntradaBase()
        {
            return new PoligonalTestBuilder()
                .ComoEnquadrada("E0", (0, 0, 0), "E4", (400, 0, 0), azimutePartida: 270.0)
                .ComAzimuteChegada(270.0)
                .ComEstacao("E0", hi: 0).VisandoVante("E1", anguloHz: 180, distanciaInclinada: 100, anguloVt: 90, hp: 0)
                .ComEstacao("E1", hi: 0).VisandoVante("E2", anguloHz: 180, distanciaInclinada: 100, anguloVt: 90, hp: 0)
                .ComEstacao("E2", hi: 0).VisandoVante("E3", anguloHz: 180, distanciaInclinada: 100, anguloVt: 90, hp: 0)
                .ComEstacao("E3", hi: 0).VisandoVante("E4", anguloHz: 180, distanciaInclinada: 100, anguloVt: 90, hp: 0)
                .BuildDto();
        }

        [Fact]
        public void Compensar_QuandoLeiturasAusentes_ReprovaComAlertaExplicito()
        {
            var entrada = CriarEntradaBase() with { Leituras = new List<LeituraEstacaoTotal>() };

            var strategy = new CompensacaoEnquadradaStrategy();
            var resultado = strategy.Compensar(entrada);

            resultado.AprovadoNorma.Should().BeFalse();
            resultado.AlertaReprovacao.Should().Be("Nenhuma leitura fornecida. Compensação não realizada.");
        }

        [Fact]
        public void Compensar_QuandoCoordenadasChegadaAusentes_ReprovaComAlertaExplicito()
        {
            var entrada = CriarEntradaBase() with
            {
                Metadados = new MetadadosCenario { NomeChegada = "E4" }
            };

            var strategy = new CompensacaoEnquadradaStrategy();
            var resultado = strategy.Compensar(entrada);

            resultado.AprovadoNorma.Should().BeFalse();
            resultado.AlertaReprovacao.Should().Be("Poligonal enquadrada exige coordenadas de chegada (X, Y, Z).");
        }

        [Fact]
        public void Compensar_QuandoTodosCriteriosAtendidos_AprovaEDistribuiCorrecaoMilimetrica()
        {
            var entrada = CriarEntradaBase();

            var strategy = new CompensacaoEnquadradaStrategy();
            var resultado = strategy.Compensar(entrada);

            resultado.AprovadoNorma.Should().BeTrue();
            resultado.AlertaReprovacao.Should().BeEmpty();
            resultado.PoligonalCompensada[1].X.Should().BeApproximately(100.0, 0.001);
            resultado.PoligonalCompensada[1].Y.Should().BeApproximately(0.0, 0.001);
            resultado.PoligonalCompensada[1].Z.Should().BeApproximately(0.0, 0.001);
            resultado.PoligonalCompensada[4].X.Should().BeApproximately(400.0, 0.001);
            resultado.PoligonalCompensada[4].Y.Should().BeApproximately(0.0, 0.001);
            resultado.PoligonalCompensada[4].Z.Should().BeApproximately(0.0, 0.001);
        }

        // ===================== origem: CompensacaoPoligonalEnquadradaAngularTests.cs =====================

        private (PontoCoordenada partida, PontoCoordenada chegada, List<LeituraEstacaoTotal> leituras, List<PontoCoordenada> poligonalBruta) SetupGrafoPoligonal(double erroAngularEmGraus)
        {
            var partida = new PontoCoordenada { X = 0, Y = 0, Z = 0, Nome = "E0", AzimuteChegada = 90.0 };

            double corrUnitaria = -erroAngularEmGraus / 4.0;
            double rad1 = (90.0 + (1 * corrUnitaria)) * Math.PI / 180.0;
            double rad2 = (90.0 + (2 * corrUnitaria)) * Math.PI / 180.0;
            double rad3 = (90.0 + (3 * corrUnitaria)) * Math.PI / 180.0;
            double rad4 = (90.0 + erroAngularEmGraus + (4 * corrUnitaria)) * Math.PI / 180.0;

            double chegadaXEsperada = 25.0 * (Math.Sin(rad1) + Math.Sin(rad2) + Math.Sin(rad3) + Math.Sin(rad4));
            double chegadaYEsperada = 25.0 * (Math.Cos(rad1) + Math.Cos(rad2) + Math.Cos(rad3) + Math.Cos(rad4));

            var chegada = new PontoCoordenada { X = chegadaXEsperada, Y = chegadaYEsperada, Z = 0, Nome = "E4" };

            var leituras = new List<LeituraEstacaoTotal>
            {
                new LeituraEstacaoTotal { DistanciaInclinada = 25.0, AnguloVertical = 90.0, AnguloHorizontal = 180.0 },
                new LeituraEstacaoTotal { DistanciaInclinada = 25.0, AnguloVertical = 90.0, AnguloHorizontal = 180.0 },
                new LeituraEstacaoTotal { DistanciaInclinada = 25.0, AnguloVertical = 90.0, AnguloHorizontal = 180.0 },
                new LeituraEstacaoTotal { DistanciaInclinada = 25.0, AnguloVertical = 90.0, AnguloHorizontal = 180.0 }
            };

            var poligonalBruta = new List<PontoCoordenada>
            {
                partida,
                new PontoCoordenada { X = 25, Y = 0, Z = 0, Nome = "E1", AzimuteChegada = 90.0 },
                new PontoCoordenada { X = 50, Y = 0, Z = 0, Nome = "E2", AzimuteChegada = 90.0 },
                new PontoCoordenada { X = 75, Y = 0, Z = 0, Nome = "E3", AzimuteChegada = 90.0 },
                new PontoCoordenada { X = 100, Y = 0, Z = 0, Nome = "E4", AzimuteChegada = 90.0 + erroAngularEmGraus }
            };

            return (partida, chegada, leituras, poligonalBruta);
        }

        [Fact]
        public void Compensar_QuandoErroAngularDentroDaToleranciaNormativa_AprovaLevantamento()
        {
            double erroValidoEmGraus = 20.0 / 3600.0;
            var (partida, chegada, leituras, poligonalBruta) = SetupGrafoPoligonal(erroValidoEmGraus);

            var entrada = new CompensacaoPoligonalInputDTO
            {
                PontoPartida = partida,
                PontoChegada = chegada,
                AzimuteInicial = 270.0,
                AzimuteChegada = 90.0,
                AnguloFechamento = 180.0,
                Leituras = leituras,
                PoligonalBruta = poligonalBruta
            };

            var strategy = new CompensacaoStrategyFactory().Criar(TipoCenarioPoligonal.Enquadrada);
            var resultado = strategy.Compensar(entrada);

            Assert.True(resultado.AprovadoNorma);
            Assert.Empty(resultado.AlertaReprovacao);
        }

        [Fact]
        public void Compensar_QuandoErroAngularExcedeToleranciaNormativa_ReprovaLevantamento()
        {
            double erroInvalidoEmGraus = 50.0 / 3600.0;
            var (partida, chegada, leituras, poligonalBruta) = SetupGrafoPoligonal(erroInvalidoEmGraus);

            var entrada = new CompensacaoPoligonalInputDTO
            {
                PontoPartida = partida,
                PontoChegada = chegada,
                AzimuteInicial = 270.0,
                AzimuteChegada = 90.0,
                AnguloFechamento = 180.0,
                Leituras = leituras,
                PoligonalBruta = poligonalBruta
            };

            var strategy = new CompensacaoStrategyFactory().Criar(TipoCenarioPoligonal.Enquadrada);
            var resultado = strategy.Compensar(entrada);

            Assert.False(resultado.AprovadoNorma);
            Assert.Contains("acima da tolerância", resultado.AlertaReprovacao);
        }

        [Fact]
        public void Compensar_NoLimiteExatoDaToleranciaAngular_AprovaLevantamento()
        {
            double erroFronteiraEmGraus = 40.0 / 3600.0;
            var (partida, chegada, leituras, poligonalBruta) = SetupGrafoPoligonal(erroFronteiraEmGraus);

            var entrada = new CompensacaoPoligonalInputDTO
            {
                PontoPartida = partida,
                PontoChegada = chegada,
                AzimuteInicial = 270.0,
                AzimuteChegada = 90.0,
                AnguloFechamento = 180.0,
                Leituras = leituras,
                PoligonalBruta = poligonalBruta
            };

            var strategy = new CompensacaoStrategyFactory().Criar(TipoCenarioPoligonal.Enquadrada);
            var resultado = strategy.Compensar(entrada);

            Assert.True(resultado.AprovadoNorma);
            Assert.Empty(resultado.AlertaReprovacao);
        }

        // ===================== origem: CompensacaoPoligonalEnquadradaLinearTests.cs =====================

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
            Assert.Contains("precisão mínima 1:12000", resultado.AlertaReprovacao);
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
                Assert.StartsWith("Erro de fechamento linear", resultado.AlertaReprovacao);
                Assert.Contains("precisão mínima 1:12000", resultado.AlertaReprovacao);
            }
        }

        // ===================== origem: CompensacaoPoligonalEnquadradaAltimetricaTests.cs =====================

        private (PontoCoordenada partida, PontoCoordenada chegada, List<LeituraEstacaoTotal> leituras, List<PontoCoordenada> poligonalBruta)
            SetupGrafoAltimetrico(double erroAltimetricoInjetado)
        {
            var partida = new PontoCoordenada { X = 0, Y = 0, Z = 100.0, Nome = "E0", AzimuteChegada = 90.0 };

            var chegadaTeorica = new PontoCoordenada
            {
                X = 4000.0,
                Y = 0,
                Z = 100.0 + erroAltimetricoInjetado,
                Nome = "E4"
            };

            var leituras = new List<LeituraEstacaoTotal>
            {
                new LeituraEstacaoTotal { DistanciaInclinada = 1000.0, AnguloVertical = 90.0, AnguloHorizontal = 180.0, AlturaInstrumento = 0.0, AlturaPrisma = 0.0, PontoVisado = "E1" },
                new LeituraEstacaoTotal { DistanciaInclinada = 1000.0, AnguloVertical = 90.0, AnguloHorizontal = 180.0, AlturaInstrumento = 0.0, AlturaPrisma = 0.0, PontoVisado = "E2" },
                new LeituraEstacaoTotal { DistanciaInclinada = 1000.0, AnguloVertical = 90.0, AnguloHorizontal = 180.0, AlturaInstrumento = 0.0, AlturaPrisma = 0.0, PontoVisado = "E3" },
                new LeituraEstacaoTotal { DistanciaInclinada = 1000.0, AnguloVertical = 90.0, AnguloHorizontal = 180.0, AlturaInstrumento = 0.0, AlturaPrisma = 0.0, PontoVisado = "E4" }
            };

            var poligonalBruta = new List<PontoCoordenada>
            {
                partida,
                new PontoCoordenada { X = 1000.0, Y = 0, Z = 100.0, Nome = "E1", AzimuteChegada = 90.0 },
                new PontoCoordenada { X = 2000.0, Y = 0, Z = 100.0, Nome = "E2", AzimuteChegada = 90.0 },
                new PontoCoordenada { X = 3000.0, Y = 0, Z = 100.0, Nome = "E3", AzimuteChegada = 90.0 },
                new PontoCoordenada { X = 4000.0, Y = 0, Z = 100.0, Nome = "E4", AzimuteChegada = 90.0 }
            };

            return (partida, chegadaTeorica, leituras, poligonalBruta);
        }

        [Fact]
        public void Compensar_QuandoErroAltimetricoDentroDaTolerancia_AprovaLevantamento()
        {
            var (partida, chegada, leituras, poligonalBruta) = SetupGrafoAltimetrico(0.20);

            var entrada = new CompensacaoPoligonalInputDTO
            {
                PontoPartida = partida,
                PontoChegada = chegada,
                AzimuteInicial = 270.0,
                AzimuteChegada = 90.0,
                AnguloFechamento = 180.0,
                Leituras = leituras,
                PoligonalBruta = poligonalBruta
            };

            var strategy = new CompensacaoStrategyFactory().Criar(TipoCenarioPoligonal.Enquadrada);
            var resultado = strategy.Compensar(entrada);

            Assert.True(resultado.AprovadoNorma);
            Assert.Empty(resultado.AlertaReprovacao);
        }

        [Fact]
        public void Compensar_QuandoErroAltimetricoExcedeTolerancia_ReprovaLevantamento()
        {
            var (partida, chegada, leituras, poligonalBruta) = SetupGrafoAltimetrico(0.35);

            var entrada = new CompensacaoPoligonalInputDTO
            {
                PontoPartida = partida,
                PontoChegada = chegada,
                AzimuteInicial = 270.0,
                AzimuteChegada = 90.0,
                AnguloFechamento = 180.0,
                Leituras = leituras,
                PoligonalBruta = poligonalBruta
            };

            var strategy = new CompensacaoStrategyFactory().Criar(TipoCenarioPoligonal.Enquadrada);
            var resultado = strategy.Compensar(entrada);

            Assert.False(resultado.AprovadoNorma);
            Assert.Contains("altimétrico", resultado.AlertaReprovacao.ToLowerInvariant());
        }

        // ===================== origem: EnquadradaAltimetriaProporcionalTests.cs =====================

        // Lances de 50, 300 e 50 m em linha reta; cota bruta de chegada 0.000, conhecida −0.030: erro = +30 mm.
        private static ResultadoCompensacaoDTO Compensar() =>
            new CompensacaoEnquadradaStrategy().Compensar(new PoligonalTestBuilder()
                .ComoEnquadrada("E0", (0, 0, 0), "E3", (400, 0, -0.030), azimutePartida: 270.0)
                .ComAzimuteChegada(270.0)
                .ComEstacao("E0", hi: 0).VisandoVante("E1", anguloHz: 180, distanciaInclinada: 50, anguloVt: 90, hp: 0)
                .ComEstacao("E1", hi: 0).VisandoVante("E2", anguloHz: 180, distanciaInclinada: 300, anguloVt: 90, hp: 0)
                .ComEstacao("E2", hi: 0).VisandoVante("E3", anguloHz: 180, distanciaInclinada: 50, anguloVt: 90, hp: 0)
                .BuildDto());

        [Fact]
        public void CorrecaoDeCota_ProporcionalADistanciaAcumulada()
        {
            var r = Compensar();

            r.AprovadoNorma.Should().BeTrue();
            r.ErroAltimetrico.Should().BeApproximately(0.030, 1e-9);
            // E1 a 50 m: −30 · 50/400 = −3.75 mm (igual por lance daria −10 mm)
            r.PoligonalCompensada[1].Z.Should().BeApproximately(-0.00375, 1e-9);
            // E2 a 350 m: −30 · 350/400 = −26.25 mm (igual por lance daria −20 mm)
            r.PoligonalCompensada[2].Z.Should().BeApproximately(-0.02625, 1e-9);
            r.PoligonalCompensada[3].Z.Should().BeApproximately(-0.030, 1e-9, "a chegada fecha na cota conhecida");
        }

        [Fact]
        public void Memorial_InformaORateioDeCotaAplicado()
        {
            var rateio = Compensar().Memorial!.Ajustamento.RateioVertices;

            rateio.Select(v => v.CorrecaoZMilimetros).Should().Equal(
                new[] { 0.0, -3.75, -26.25, -30.0 }, (a, b) => System.Math.Abs(a - b) < 1e-6);
        }

        [Fact]
        public void Memorial_Capitulo3_DescreveACotaProporcional_ECitaO5_5_2_12PorAnalogia()
        {
            var cap3 = new TopoGente.Core.Services.FormatadorMemorialPericialService()
                .FormatarCapitulo3Ajustamento(Compensar().Memorial!.Ajustamento);

            cap3.Should().Contain("assim como o erro de cota");
            cap3.Should().NotContain("dividido igualmente entre os lances", "desde a Task 4 a cota da enquadrada é proporcional à distância");
            cap3.Should().Contain("5.5.2.12").And.Contain("por analogia");
        }
    }
}
