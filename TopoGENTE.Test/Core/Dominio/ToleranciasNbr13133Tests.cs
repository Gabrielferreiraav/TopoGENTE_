using System;
using System.Collections.Generic;
using System.IO;
using FluentAssertions;
using TopoGente.Core.Entities.Pericia;
using TopoGente.Core.Entities;
using TopoGente.Core.Services;
using TopoGente.Core.Strategies;
using TopoGente.Infrastructure.Adapters.Leitores;
using TopoGente.PresentationCore.Tolerances;
using TopoGente.PresentationCore.Units;
using TopoGente.Test.Builders;
using Xunit;

namespace TopoGente.Test
{
    /// <summary>
    /// Tolerâncias da NBR 13133 (1994 e 2021): presets e classes, fórmulas angular, linear e altimétrica,
    /// modos de avaliação linear, unidades de exibição e metadados dos presets.
    /// O cálculo da tolerância linear por modo está em ParametrosToleranciaLinearTests.
    /// </summary>
    public class ToleranciasNbr13133Tests
    {
        // ===================== origem: ToleranciasNBR13133MultiunidadeTests.cs =====================

        [Theory]
        [InlineData(6.0, 4, 0.0, 12.0)]     // Classe I P (b=6", n=4, Ca=0) -> Ta = 6*2 + 0 = 12.0"
        [InlineData(15.0, 9, 0.0, 45.0)]    // Classe II P (b=15", n=9, Ca=0) -> Ta = 15*3 + 0 = 45.0"
        [InlineData(15.0, 9, 5.0, 50.0)]    // Classe II P com Centragem (b=15", n=9, Ca=5") -> Ta = 45 + 5 = 50.0"
        [InlineData(15.0, 3, 0.0, 25.98)]   // Classe II P (b=15", n=3, Ca=0) -> Ta = 15*sqrt(3) = 25.98"
        [InlineData(15.0, 3, 5.0, 30.98)]   // Classe II P com Centragem (b=15", n=3, Ca=5") -> Ta = 25.98 + 5 = 30.98"
        [InlineData(30.0, 3, 0.0, 51.96)]   // Classe III P (b=30", n=3, Ca=0) -> Ta = 30*sqrt(3) = 51.96"
        [InlineData(30.0, 4, 0.0, 60.0)]    // Classe III P (b=30", n=4, Ca=0) -> Ta = 30*2 = 60.0"
        [InlineData(60.0, 4, 10.0, 130.0)]  // Classe IV P (b=60", n=4, Ca=10") -> Ta = 120 + 10 = 130.0"
        public void CalcularToleranciaAngular_DeveSeguirFormulaNbr13133(double b, int n, double ca, double toleranciaEsperada)
        {
            var parametros = new ParametrosTolerancia
            {
                EdicaoNorma = EdicaoNorma13133Enum.Nbr13133_1994,
                CoeficienteAngularB = b,
                TermoCentragemCa = ca,
                FactorK = 2.0,
                DenominadorPrecisaoLinear = 5000,
                ErroLinearConstanteC = 0.003
            };

            double taCalculado = parametros.CalcularToleranciaAngularSegundos(n);

            Assert.Equal(toleranciaEsperada, taCalculado, precision: 2);
        }

        [Fact]
        public void CalcularToleranciaLinearAbsoluta_DeveSeguirFormulaNbr13133()
        {
            // Perímetro de 97.44 m = 0.09744 km
            // Classe II P: c = 0.0030 m, d = 0.30 m/sqrt(km)
            // TP = 0.0030 + 0.30 * sqrt(0.09744) = 0.0030 + 0.30 * 0.31215 = 0.0030 + 0.09364 = 0.09664 m (96.6 mm)
            var parametros = ParametrosTolerancia.ClasseIIP;

            double tpMetros = parametros.CalcularToleranciaLinearAbsolutaMetros(97.44);

            Assert.InRange(tpMetros, 0.096, 0.097);
        }

        [Fact]
        public void AvaliarQaLinear_ModoAmbosRigorosoNBR_ComRelativoReprovado_DeveReprovarGeral()
        {
            // Perímetro 1000m, erro 0.25m -> P_obtido = 4000. Classe II P exige 1/5000 (P_min = 5000)
            // Relativo reprova. Absoluto: TP = 0.003 + 0.30*sqrt(1) = 0.303m (Absoluto aprovaria: 0.25 <= 0.303)
            var parametros = ParametrosTolerancia.ClasseIIP with
            {
                ModoAvaliacaoLinear = ModoAvaliacaoLinearEnum.AmbosRigorosoNBR
            };

            var laudo = QaCheckService.Avaliar(
                erroAngularGraus: 0,
                erroLinearMetros: 0.25,
                erroAltimetricoMetros: 0,
                perimetroTotalMetros: 1000.0,
                numVertices: 4,
                tolerancias: parametros);

            Assert.False(laudo.AprovadoRelativo);
            Assert.True(laudo.AprovadoAbsoluto);
            Assert.False(laudo.AprovadoLinearGeral);
        }

        [Fact]
        public void AvaliarQaLinear_ModoApenasRelativo_ComAbsolutoExcedidoMasRelativoOk_DeveAprovar()
        {
            // Erro de 0.10m em 600m -> P_obtido = 6000 (6000 >= 3000 -> Relativo OK)
            // Absoluto com c=0.001 e d=0.10: TP = 0.001 + 0.10*sqrt(0.6) = 0.078m -> Absoluto Reprovaria (0.10 > 0.078)
            var parametros = new ParametrosTolerancia
            {
                EdicaoNorma = EdicaoNorma13133Enum.Nbr13133_1994,
                ModoAvaliacaoLinear = ModoAvaliacaoLinearEnum.ApenasRelativo,
                DenominadorPrecisaoLinear = 3000,
                ErroLinearConstanteC = 0.001,
                CoeficienteLinearD = 0.10,
                FactorK = 2.0,
                CoeficienteAngularB = 30.0
            };

            var laudo = QaCheckService.Avaliar(
                erroAngularGraus: 0,
                erroLinearMetros: 0.10,
                erroAltimetricoMetros: 0,
                perimetroTotalMetros: 600.0,
                numVertices: 4,
                tolerancias: parametros);

            Assert.True(laudo.AprovadoRelativo);
            Assert.False(laudo.AprovadoAbsoluto);
            Assert.True(laudo.AprovadoLinearGeral); // Aprovado porque modo ativo é ApenasRelativo
        }

        [Fact]
        public void AvaliarQaLinear_ModoApenasAbsoluto_ComRelativoFracoMasAbsolutoMilimetrico_DeveAprovar()
        {
            // Levantamento ultracurto (ex: lote urbano 50m)
            // Erro linear de 0.015m (15 mm). P_obtido = 50 / 0.015 = 3333 (inferior a 5000 do relativo)
            // Absoluto TP = 0.003 + 0.30*sqrt(0.05) = 0.003 + 0.067 = 0.070m (70 mm) -> 15 mm <= 70 mm (OK)
            var parametros = ParametrosTolerancia.ClasseIIP with
            {
                ModoAvaliacaoLinear = ModoAvaliacaoLinearEnum.ApenasAbsoluto
            };

            var laudo = QaCheckService.Avaliar(
                erroAngularGraus: 0,
                erroLinearMetros: 0.015,
                erroAltimetricoMetros: 0,
                perimetroTotalMetros: 50.0,
                numVertices: 3,
                tolerancias: parametros);

            Assert.False(laudo.AprovadoRelativo);
            Assert.True(laudo.AprovadoAbsoluto);
            Assert.True(laudo.AprovadoLinearGeral); // Aprovado porque modo é ApenasAbsoluto
        }

        [Theory]
        [InlineData(0.0152, UnidadeLinearEnum.Milimetros, "15.2 mm")]
        [InlineData(0.0152, UnidadeLinearEnum.Metros, "0.0152 m")]
        [InlineData(0.0152, UnidadeLinearEnum.Centimetros, "1.52 cm")]
        [InlineData(0.00227, UnidadeLinearEnum.Milimetros, "2.27 mm")]
        public void FormatadorUnidades_Linear_DeveFormatarCorretamente(double valorMetros, UnidadeLinearEnum unidade, string esperado)
        {
            string resultado = FormatadorUnidades.FormatarLinear(valorMetros, unidade);
            Assert.Equal(esperado, resultado);
        }

        [Theory]
        [InlineData(0.0018055555555555556, UnidadeAngularEnum.Segundos, "6.5\"")]
        [InlineData(0.0018055555555555556, UnidadeAngularEnum.Gms, "00°00'06.50\"")]
        [InlineData(0.0086, UnidadeAngularEnum.Segundos, "30.96\"")]
        public void FormatadorUnidades_Angular_DeveFormatarCorretamente(double valorGraus, UnidadeAngularEnum unidade, string esperado)
        {
            string resultado = FormatadorUnidades.FormatarAngular(valorGraus, unidade);
            Assert.Equal(esperado, resultado);
        }

        [Fact]
        public void AjustarPoligonalFechada_SobParametrosClasseIIIP_AprovaFechamentoAngularELinear()
        {
            // O arquivo 113503.FBK possui erro angular de 30.96" e erro linear de 2.27 mm em 97.44 m
            // Na Classe III P (b=30"): Ta = 30 * sqrt(3) = 51.96" >= 30.96" -> APROVADO!
            // Fechamento linear: 2.27 mm <= TP (136 mm) -> APROVADO!
            string caminhoFbk = CadernetasReais.Caminho("113503.FBK");

            var leitor = new LeitorFbk();
            var estacoes = leitor.Ler(File.ReadAllLines(caminhoFbk), ConfiguracaoImportacao.PadraoFbk);
            var ptosConhecidos = new Dictionary<string, PontoCoordenada>(leitor.UltimosPontosConhecidos, StringComparer.OrdinalIgnoreCase);

            var classificador = new ClassificadorGrafo();
            var proc = new LevantamentoProcessor(classificador, new CompensacaoStrategyFactory());

            var ptPartida = ptosConhecidos["E1"];
            var ptRe = ptosConhecidos["E4"];

            var seqs = new List<SequenciaPoligonal>
            {
                new SequenciaPoligonal
                {
                    Nome = "Poligonal Teste 113503",
                    EhPrincipal = true,
                    Estacoes = new List<string> { "E1", "P1", "P2", "E1" },
                    Metadados = new MetadadosCenario
                    {
                        TipoCenario = TipoCenarioPoligonal.Fechada,
                        Tolerancias = ParametrosTolerancia.PoligonalPrincipalPP,
                        NomeRe = "E4",
                        NomeChegada = "E4",
                        UsarCoordenadaRe = true,
                        ReX = ptRe.X,
                        ReY = ptRe.Y,
                        ReZ = ptRe.Z,
                        PartidaX = ptPartida.X,
                        PartidaY = ptPartida.Y,
                        PartidaZ = ptPartida.Z,
                        ChegadaX = ptRe.X,
                        ChegadaY = ptRe.Y,
                        ChegadaZ = ptRe.Z,
                        SequenciaEstacoesSelecionadas = new List<string> { "E1", "P1", "P2", "E1" }
                    }
                }
            };

            var resultado = proc.Processar(seqs, estacoes, ptosConhecidos);

            Assert.True(resultado.AprovadoNorma, $"O levantamento 113503.FBK deve ser 100% aprovado na Classe III P! Alertas: {string.Join("; ", resultado.Alertas)}");
            Assert.True(resultado.PoligonalFechada);
            Assert.InRange(resultado.ErroLinear * 1000.0, 1.0, 8.0); // 6.17 mm após Bowditch
        }

        [Fact]
        public void AjustarPoligonalFechada_SobClasseIIPComTermoCentragem_AprovaFechamentoAngular()
        {
            // Na Classe II P com termo constante de centragem de 10":
            // Ta = 15 * sqrt(3) + 10 = 25.98 + 10 = 35.98" >= 30.96" -> APROVADO!
            string caminhoFbk = CadernetasReais.Caminho("113503.FBK");

            var leitor = new LeitorFbk();
            var estacoes = leitor.Ler(File.ReadAllLines(caminhoFbk), ConfiguracaoImportacao.PadraoFbk);
            var ptosConhecidos = new Dictionary<string, PontoCoordenada>(leitor.UltimosPontosConhecidos, StringComparer.OrdinalIgnoreCase);

            var classificador = new ClassificadorGrafo();
            var proc = new LevantamentoProcessor(classificador, new CompensacaoStrategyFactory());

            var ptPartida = ptosConhecidos["E1"];
            var ptRe = ptosConhecidos["E4"];

            var tolComCentragem = ParametrosTolerancia.PoligonalPrincipalPP with { TermoCentragemCa = 10.0 };

            var seqs = new List<SequenciaPoligonal>
            {
                new SequenciaPoligonal
                {
                    Nome = "Poligonal Teste 113503",
                    EhPrincipal = true,
                    Estacoes = new List<string> { "E1", "P1", "P2", "E1" },
                    Metadados = new MetadadosCenario
                    {
                        TipoCenario = TipoCenarioPoligonal.Fechada,
                        Tolerancias = tolComCentragem,
                        NomeRe = "E4",
                        NomeChegada = "E4",
                        UsarCoordenadaRe = true,
                        ReX = ptRe.X,
                        ReY = ptRe.Y,
                        ReZ = ptRe.Z,
                        PartidaX = ptPartida.X,
                        PartidaY = ptPartida.Y,
                        PartidaZ = ptPartida.Z,
                        ChegadaX = ptRe.X,
                        ChegadaY = ptRe.Y,
                        ChegadaZ = ptRe.Z,
                        SequenciaEstacoesSelecionadas = new List<string> { "E1", "P1", "P2", "E1" }
                    }
                }
            };

            var resultado = proc.Processar(seqs, estacoes, ptosConhecidos);

            Assert.True(resultado.AprovadoNorma, "O levantamento 113503.FBK deve ser aprovado na Classe II P com centragem de 10 segundos!");
        }

        // ──────────────────────────────────────────────────────────────────────────────
        // 5. Metadados e Tooltips Informativos das Classes NBR 13.133 e Modos Lineares
        // ──────────────────────────────────────────────────────────────────────────────

        [Theory]
        [InlineData(PresetToleranciaEnum.ClasseIP)]
        [InlineData(PresetToleranciaEnum.ClasseIIP)]
        [InlineData(PresetToleranciaEnum.ClasseIIIP)]
        [InlineData(PresetToleranciaEnum.ClasseIVP)]
        [InlineData(PresetToleranciaEnum.ClasseVP)]
        [InlineData(PresetToleranciaEnum.Personalizado)]
        public void ToleranciaInfoHelper_TodasClassesNBR13133_DevemConterMetadadosCompletos(PresetToleranciaEnum preset)
        {
            var info = TopoGente.PresentationCore.Tolerances.ToleranciaInfoHelper.ObterInfo(preset);

            Assert.NotNull(info);
            Assert.False(string.IsNullOrWhiteSpace(info.Titulo));
            Assert.False(string.IsNullOrWhiteSpace(info.NomeExibicao));
            Assert.False(string.IsNullOrWhiteSpace(info.ParametrosResumo));
            Assert.False(string.IsNullOrWhiteSpace(info.Descricao));
            Assert.False(string.IsNullOrWhiteSpace(info.Aplicacoes));
            Assert.Contains("•", info.Aplicacoes); // Lista formatada de tipos de levantamento
        }

        [Theory]
        [InlineData(ModoAvaliacaoLinearEnum.AmbosRigorosoNBR)]
        [InlineData(ModoAvaliacaoLinearEnum.ApenasRelativo)]
        [InlineData(ModoAvaliacaoLinearEnum.ApenasAbsoluto)]
        public void ToleranciaInfoHelper_TodosModosLineares_DevemConterMetadadosCompletos(ModoAvaliacaoLinearEnum modo)
        {
            var info = TopoGente.PresentationCore.Tolerances.ToleranciaInfoHelper.ObterInfoModo(modo);

            Assert.NotNull(info);
            Assert.False(string.IsNullOrWhiteSpace(info.Titulo));
            Assert.False(string.IsNullOrWhiteSpace(info.NomeExibicao));
            Assert.False(string.IsNullOrWhiteSpace(info.RegraMatematica));
            Assert.False(string.IsNullOrWhiteSpace(info.Descricao));
            Assert.False(string.IsNullOrWhiteSpace(info.Aplicacoes));
            Assert.Contains("•", info.Aplicacoes);
        }

        [Fact]
        public void Nbr2021_PoligonalPrincipalPP_CalculaToleranciasConformeNorma()
        {
            var p = ParametrosTolerancia.PoligonalPrincipalPP;
            // Ta = (3 * p * sqrt(n)) + 10" para p=5", n=4: (3 * 5 * 2) + 10 = 40"
            double ta = p.CalcularToleranciaAngularSegundos(4);
            Assert.Equal(40.0, ta, precision: 2);

            // Linear: L / 12000. Para L=1200m -> 0.10m
            double tl = p.CalcularToleranciaLinearMetros(1200.0);
            Assert.Equal(0.10, tl, precision: 4);

            // Altimetria: Tz = (120/1000) * sqrt(1.0) = 0.120m para 1km
            double tz = p.CalcularToleranciaAltimetricaMetros(1000.0);
            Assert.Equal(0.120, tz, precision: 4);
        }

        [Fact]
        public void Nbr2021_PoligonalSecundariaPS_CalculaToleranciasConformeNorma()
        {
            var p = ParametrosTolerancia.PoligonalSecundariaPS;
            // Ta = (3 * p * sqrt(n)) + 10" para p=10", n=4: (3 * 10 * 2) + 10 = 70"
            double ta = p.CalcularToleranciaAngularSegundos(4);
            Assert.Equal(70.0, ta, precision: 2);

            // Altimetria: Tz = (200/1000) * sqrt(1.0) = 0.200m para 1km
            double tz = p.CalcularToleranciaAltimetricaMetros(1000.0);
            Assert.Equal(0.200, tz, precision: 4);
        }

        // ===================== origem: ToleranciasNormativasNBR13133Tests.cs =====================

        // ──────────────────────────────────────────────────────────────────────────────
        // 1. ParametrosTolerancia (Cálculos Matemáticos NBR 13.133)
        // ──────────────────────────────────────────────────────────────────────────────

        [Fact]
        public void ParametrosTolerancia_ClasseIP_CalculaLimitesCorretos()
        {
            var tol = ParametrosTolerancia.ClasseIP;

            tol.K.Should().BeApproximately(2.0, 1e-4);
            tol.SigmaA.Should().BeApproximately(3.0, 1e-4);
            tol.DenominadorPrecisaoLinear.Should().Be(10000);
            tol.C.Should().BeApproximately(1.5, 1e-4);
            tol.PrecisaoLinearMinima.Should().BeApproximately(0.0001, 1e-6);

            // n = 4 estações: Ta = 6.0 * sqrt(4) = 12.0"
            double taSegundos = tol.CalcularToleranciaAngularSegundos(4);
            taSegundos.Should().BeApproximately(12.0, 1e-4);

            double taGraus = tol.CalcularToleranciaAngularGraus(4);
            taGraus.Should().BeApproximately(12.0 / 3600.0, 1e-7);

            // Perímetro = 1000 m (1 km): Tz = (1.5 / 1000) * sqrt(1) = 0.0015 m (1.5 mm)
            double tzMetros = tol.CalcularToleranciaAltimetricaMetros(1000.0);
            tzMetros.Should().BeApproximately(0.0015, 1e-5);

            // Perímetro = 1000 m: Tl = 1000 / 10000 = 0.10 m (10 cm)
            double tlMetros = tol.CalcularToleranciaLinearMetros(1000.0);
            tlMetros.Should().BeApproximately(0.10, 1e-4);
        }

        [Fact]
        public void ParametrosTolerancia_ClasseIIP_CalculaLimitesCorretos()
        {
            var tol = ParametrosTolerancia.ClasseIIP;

            tol.K.Should().BeApproximately(2.0, 1e-4);
            tol.SigmaA.Should().BeApproximately(7.5, 1e-4);
            tol.DenominadorPrecisaoLinear.Should().Be(5000);
            tol.C.Should().BeApproximately(3.0, 1e-4);

            // n = 9 estações: Ta = 15.0 * sqrt(9) = 45.0"
            double taSegundos = tol.CalcularToleranciaAngularSegundos(9);
            taSegundos.Should().BeApproximately(45.0, 1e-4);

            // Perímetro = 4000 m (4 km): Tz = (3.0 / 1000) * sqrt(4) = 0.006 m (6.0 mm)
            double tzMetros = tol.CalcularToleranciaAltimetricaMetros(4000.0);
            tzMetros.Should().BeApproximately(0.006, 1e-5);
        }

        [Fact]
        public void ParametrosTolerancia_Personalizado_MantemValoresCustomizados()
        {
            var custom = ParametrosTolerancia.CriarPersonalizado(
                k: 2.5,
                sigmaA: 3.0,
                denominadorPrecisao: 15000,
                c: 2.0,
                checkXY: 0.005,
                checkZ: 0.010);

            custom.Preset.Should().Be(PresetToleranciaEnum.Personalizado);
            custom.K.Should().BeApproximately(2.5, 1e-4);
            custom.SigmaA.Should().BeApproximately(3.0, 1e-4);
            custom.DenominadorPrecisaoLinear.Should().Be(15000);
            custom.C.Should().BeApproximately(2.0, 1e-4);
            custom.ToleranciaCheckDeltaXY.Should().BeApproximately(0.005, 1e-4);
            custom.ToleranciaCheckDeltaZ.Should().BeApproximately(0.010, 1e-4);
        }

        // ──────────────────────────────────────────────────────────────────────────────
        // 2. CompensacaoEnquadradaStrategy com Injeção de Tolerâncias Customizáveis
        // ──────────────────────────────────────────────────────────────────────────────

        [Fact]
        public void CompensacaoEnquadrada_AplicaToleranciaAngularInjetada()
        {
            var strategy = new CompensacaoEnquadradaStrategy();

            // Erro angular de 16 segundos (0.004444°)
            double erroAngularEmGraus = 16.0 / 3600.0;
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
                new() { DistanciaInclinada = 25.0, AnguloVertical = 90.0, AnguloHorizontal = 180.0, Tipo = TipoLeitura.Poligonal },
                new() { DistanciaInclinada = 25.0, AnguloVertical = 90.0, AnguloHorizontal = 180.0, Tipo = TipoLeitura.Poligonal },
                new() { DistanciaInclinada = 25.0, AnguloVertical = 90.0, AnguloHorizontal = 180.0, Tipo = TipoLeitura.Poligonal },
                new() { DistanciaInclinada = 25.0, AnguloVertical = 90.0, AnguloHorizontal = 180.0, Tipo = TipoLeitura.Poligonal }
            };

            var poligonalBruta = new List<PontoCoordenada>
            {
                partida,
                new() { X = 25, Y = 0, Z = 0, Nome = "E1", AzimuteChegada = 90.0 },
                new() { X = 50, Y = 0, Z = 0, Nome = "E2", AzimuteChegada = 90.0 },
                new() { X = 75, Y = 0, Z = 0, Nome = "E3", AzimuteChegada = 90.0 },
                new() { X = 100, Y = 0, Z = 0, Nome = "E4", AzimuteChegada = 90.0 + erroAngularEmGraus }
            };

            // Sob Classe I P (n=4): Ta = 6.0 * sqrt(4) = 12.0" -> Erro de 16.0" DEVE REPROVAR
            var inputClasse1 = new CompensacaoPoligonalInputDTO
            {
                PontoPartida = partida,
                PontoChegada = chegada,
                AzimuteInicial = 270.0,
                AzimuteChegada = 90.0,
                AnguloFechamento = 180.0,
                Leituras = leituras,
                PoligonalBruta = poligonalBruta,
                Tolerancias = ParametrosTolerancia.ClasseIP
            };

            var resultado1 = strategy.Compensar(inputClasse1);
            Assert.False(resultado1.AprovadoNorma);
            Assert.Contains("Erro de fechamento angular", resultado1.AlertaReprovacao);

            // Sob Classe II P (n=4): Ta = 15.0 * sqrt(4) = 30.0" -> Erro de 16.0" DEVE APROVAR
            var inputClasse2 = inputClasse1 with { Tolerancias = ParametrosTolerancia.ClasseIIP };
            var resultado2 = strategy.Compensar(inputClasse2);

            Assert.True(resultado2.AprovadoNorma);
            Assert.Empty(resultado2.AlertaReprovacao ?? "");
        }

        // ──────────────────────────────────────────────────────────────────────────────
        // 3. QaCheckService com ParametrosTolerancia
        // ──────────────────────────────────────────────────────────────────────────────

        [Fact]
        public void QaCheckService_ValidaCheckpointsComToleranciaCustomizada()
        {
            var service = new QaCheckService();
            var estacoes = new List<Estacao>();
            var poligonal = new List<PontoCoordenada>
            {
                new() { Nome = "E1", X = 1000.0, Y = 1000.0, Z = 100.0, AzimuteChegada = 0.0 }
            };

            var ptosConhecidos = new Dictionary<string, PontoCoordenada>
            {
                { "M1", new PontoCoordenada { Nome = "M1", X = 1050.0, Y = 1000.0, Z = 100.0 } }
            };

            var estacao = new Estacao { Id = "E1", Nome = "E1" };
            estacao.AdicionarVisada(new LeituraEstacaoTotal
            {
                SetupId = "E1",
                EstacaoOcupada = "E1",
                PontoVisado = "M1",
                Purpose = "check",
                Tipo = TipoLeitura.Irradiacao,
                AnguloHorizontal = 90.0,
                AnguloVertical = 90.0,
                DistanciaInclinada = 50.015, // DeltaXY de 15 mm (0.015 m)
                AlturaInstrumento = 0.0,
                AlturaPrisma = 0.0
            });
            estacoes.Add(estacao);

            // A conferência usa o ponto calculado pelo motor para a leitura de controle.
            var visitor = new CalculoIrradiacaoVisitor(poligonal, null, azimuteInicial: 0.0);
            estacao.Accept(visitor);
            var resultado = new ResultadoLevantamento { Poligonal = poligonal, Irradiacoes = visitor.IrradiacoesCalculadas };

            // Tolerância estrita (DeltaXY = 0.010 m = 10 mm): deve exceder
            var tolEstrita = ParametrosTolerancia.ClasseIP with { ToleranciaCheckDeltaXY = 0.010 };
            var relEstrito = service.GerarRelatorioQaChecks(estacoes, resultado, ptosConhecidos, tolEstrita);
            Assert.Single(relEstrito.Checks);
            Assert.True(relEstrito.Checks[0].ExcedeuDeltaXY);

            // Tolerância flexível (DeltaXY = 0.020 m = 20 mm): não deve exceder
            var tolFlexivel = ParametrosTolerancia.ClasseIIP with { ToleranciaCheckDeltaXY = 0.020 };
            var relFlexivel = service.GerarRelatorioQaChecks(estacoes, resultado, ptosConhecidos, tolFlexivel);
            Assert.Single(relFlexivel.Checks);
            Assert.False(relFlexivel.Checks[0].ExcedeuDeltaXY);
        }

        // ===================== origem: PoligonalTrigonometricaEToleranciaTests.cs =====================


        [Fact]
        public void PoligonalTrigonometrica_PresetValoresNormativos_ConformeEspecificacao()
        {
            var preset = ParametrosTolerancia.PoligonalTrigonometrica;

            // Identidade do preset normativo
            preset.Preset.Should().Be(PresetToleranciaEnum.PoligonalTrigonometrica);
            preset.ModoAvaliacaoLinear.Should().Be(ModoAvaliacaoLinearEnum.AmbosRigorosoNBR);

            // 1. Tolerância Angular Analítica: Ta = b * sqrt(n) + Ca (b = 60", Ca = 10")
            // Para n = 4 estações: Ta = 60 * sqrt(4) + 10 = 130"
            double ta4Esperado = (60.0 * Math.Sqrt(4.0)) + 10.0;
            preset.CalcularToleranciaAngularSegundos(4).Should().BeApproximately(ta4Esperado, 1e-4);
            preset.CalcularToleranciaAngularGraus(4).Should().BeApproximately(ta4Esperado / 3600.0, 1e-4);

            // Para n = 1 estação: Ta = 60 * 1 + 10 = 70"
            preset.CalcularToleranciaAngularSegundos(1).Should().BeApproximately(70.0, 1e-4);

            // 2. Tolerância Linear Planar Analítica (AmbosRigorosoNBR: min(Relativo, Absoluto))
            // 2a. Trecho curto (L = 500 m = 0.5 km): Relativa (1:5000 -> 0.100 m) é mais restritiva que Absoluta (0.005 + 0.40*sqrt(0.5) ~= 0.2878 m)
            double perimetroCurto = 500.0;
            double tolRelCurto = preset.CalcularToleranciaLinearRelativaMetros(perimetroCurto);
            double tolAbsCurto = preset.CalcularToleranciaLinearAbsolutaMetros(perimetroCurto);
            double tolLinearCurto = preset.CalcularToleranciaLinearMetros(perimetroCurto);

            tolRelCurto.Should().BeApproximately(0.100, 1e-4);
            tolAbsCurto.Should().BeApproximately(0.0050 + (0.40 * Math.Sqrt(0.5)), 1e-4);
            tolRelCurto.Should().BeLessThan(tolAbsCurto);
            tolLinearCurto.Should().BeApproximately(tolRelCurto, 1e-4);

            // 2b. Trecho extenso (L = 9000 m = 9.0 km): Absoluta (0.005 + 0.40*sqrt(9.0) = 1.205 m) é mais restritiva que Relativa (9000/5000 = 1.800 m)
            double perimetroLongo = 9000.0;
            double tolRelLongo = preset.CalcularToleranciaLinearRelativaMetros(perimetroLongo);
            double tolAbsLongo = preset.CalcularToleranciaLinearAbsolutaMetros(perimetroLongo);
            double tolLinearLongo = preset.CalcularToleranciaLinearMetros(perimetroLongo);

            tolRelLongo.Should().BeApproximately(1.800, 1e-4);
            tolAbsLongo.Should().BeApproximately(1.205, 1e-4);
            tolAbsLongo.Should().BeLessThan(tolRelLongo);
            tolLinearLongo.Should().BeApproximately(tolAbsLongo, 1e-4);

            // 2c. Avaliação de Conformidade Linear (AmbosRigorosoNBR exige aprovação simultânea em ambos os critérios)
            var (aprovadoGeral, aprovadoRel, aprovadoAbs) = preset.AvaliarConformidadeLinear(erroLinearMetros: 0.120, perimetroTotalMetros: perimetroCurto);
            aprovadoRel.Should().BeFalse("0.120 m excede a tolerância relativa de 0.100 m");
            aprovadoAbs.Should().BeTrue("0.120 m está dentro da tolerância absoluta de ~0.288 m");
            aprovadoGeral.Should().BeFalse("No modo AmbosRigorosoNBR, a violação de qualquer critério reprova o fechamento");

            // 3. Tolerância Altimétrica Analítica: Tz = (C / 1000) * sqrt(L_km) com C = 200 mm/sqrt(km)
            // Para L = 1000 m (1.0 km): Tz = 0.200 * sqrt(1.0) = 0.200 m (200 mm)
            preset.CalcularToleranciaAltimetricaMetros(1000.0).Should().BeApproximately(0.200, 1e-4);

            // Para L = 4000 m (4.0 km): Tz = 0.200 * sqrt(4.0) = 0.400 m (400 mm)
            preset.CalcularToleranciaAltimetricaMetros(4000.0).Should().BeApproximately(0.400, 1e-4);
        }

        [Fact]
        public void ToleranciaInfoHelper_PoligonalTrigonometrica_ContemMetadadosCompletos()
        {
            var info = ToleranciaInfoHelper.ObterInfo(PresetToleranciaEnum.PoligonalTrigonometrica);

            info.Should().NotBeNull();
            info.Preset.Should().Be(PresetToleranciaEnum.PoligonalTrigonometrica);
            info.Titulo.Should().Contain("Poligonal Trigonométrica");
            info.NomeExibicao.Should().NotBeNullOrWhiteSpace();
            info.ParametrosResumo.Should().Contain("C = 200 mm/√km");
            info.Descricao.Should().Contain("200 mm")
                .And.Contain("NBR 13.133");
            info.Aplicacoes.Should().NotBeNullOrWhiteSpace();
        }
    }
}
