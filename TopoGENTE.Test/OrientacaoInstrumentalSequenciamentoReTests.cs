using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FluentAssertions;
using TopoGente.Core.Entities;
using TopoGente.Core.Services;
using TopoGente.Core.Strategies;
using TopoGente.Core.Utilities;
using TopoGente.Infrastructure.Adapters.Leitores;
using Xunit;

namespace TopoGente.Test
{
    public class OrientacaoInstrumentalSequenciamentoReTests
    {
        private const double ToleranciaAngularGraus = 1e-4;
        private const double ToleranciaAngularSegundos = 0.01;
        private const double ToleranciaLinearMetros = 1e-3;

        private static LevantamentoProcessor CriarProcessor()
            => new(new ClassificadorGrafo(), new CompensacaoStrategyFactory());

        private static string ResolverCaminhoCaderneta(string nomeArquivo)
        {
            var baseDir = AppDomain.CurrentDomain.BaseDirectory;
            var candidatos = new[]
            {
                Path.Combine(baseDir, "readme", nomeArquivo),
                Path.Combine(baseDir, "..", "..", "..", "..", "readme", nomeArquivo),
                Path.Combine(baseDir, "..", "..", "..", "readme", nomeArquivo)
            };

            foreach (var candidato in candidatos)
            {
                var full = Path.GetFullPath(candidato);
                if (File.Exists(full)) return full;
            }

            throw new FileNotFoundException($"Caderneta não encontrada: {nomeArquivo}");
        }

        private static LeituraEstacaoTotal CriarLeitura(
            string estacao,
            string visado,
            double hz,
            double dist,
            TipoLeitura tipo,
            string? purpose,
            int ordem = 0,
            string? setupId = null,
            double hi = 1.50) => new()
        {
            EstacaoOcupada = estacao,
            PontoVisado = visado,
            AnguloHorizontal = hz,
            AnguloVertical = 90.0,
            DistanciaInclinada = dist,
            AlturaInstrumento = hi,
            AlturaPrisma = 1.50,
            Tipo = tipo,
            Purpose = purpose,
            OrdemArquivo = ordem,
            SetupId = setupId
        };

        private static Estacao CriarEstacao(string nome, int sessao, params LeituraEstacaoTotal[] leituras)
            => CriarEstacaoComHi(nome, sessao, 1.50, leituras);

        private static Estacao CriarEstacaoComHi(string nome, int sessao, double hi, params LeituraEstacaoTotal[] leituras)
        {
            var estacao = new Estacao
            {
                Nome = nome,
                NumeroSessao = sessao,
                AlturaInstrumento = hi
            };
            foreach (var l in leituras)
            {
                estacao.AdicionarVisada(l);
            }
            return estacao;
        }

        [Fact]
        public void Processar_PoligonalFechada_ComReNaoNulaEmTodasEstacoes_DescontaHzReUniformemente()
        {
            // Triângulo fechado E1 -> P1 -> P2 -> E1 com ré inicial em REF (Az = 0°).
            // E1: Az(E1->P1)=90° => alpha1=90°, ré=15° => vante=105°
            // P1: Az(P1->P2)=210° => alpha2=300°, ré=350° => vante=290° (passagem por 360°)
            // P2: Az(P2->E1)=330° => alpha3=300°, ré=45.25° => vante=345.25°
            // E1(s2): Az(E1->REF)=0° => alpha4=210°, ré=180° => vante=30°
            const double lado = 100.0;
            var e1S1 = CriarEstacao("E1", 1,
                CriarLeitura("E1", "REF", 15.0, lado, TipoLeitura.Re, "re", ordem: 1),
                CriarLeitura("E1", "P1", 105.0, lado, TipoLeitura.Poligonal, "vante", ordem: 2));

            var p1 = CriarEstacao("P1", 1,
                CriarLeitura("P1", "E1", 350.0, lado, TipoLeitura.ReLocal, "re", ordem: 3),
                CriarLeitura("P1", "P2", 290.0, lado, TipoLeitura.Poligonal, "vante", ordem: 4));

            var p2 = CriarEstacao("P2", 1,
                CriarLeitura("P2", "P1", 45.25, lado, TipoLeitura.ReLocal, "re", ordem: 5),
                CriarLeitura("P2", "E1", 345.25, lado, TipoLeitura.Poligonal, "vante", ordem: 6));

            var e1S2 = CriarEstacao("E1", 2,
                CriarLeitura("E1", "P2", 180.0, lado, TipoLeitura.ReLocal, "re", ordem: 7),
                CriarLeitura("E1", "REF", 30.0, lado, TipoLeitura.Poligonal, "vante", ordem: 8));

            var estacoes = new List<Estacao> { e1S1, p1, p2, e1S2 };
            var metadados = new MetadadosCenario
            {
                TipoCenario = TipoCenarioPoligonal.Fechada,
                PartidaX = 1000.0,
                PartidaY = 1000.0,
                PartidaZ = 100.0,
                AzimutePartida = 0.0,
                NomeRe = "REF",
                SequenciaEstacoesSelecionadas = new List<string> { "E1", "P1", "P2", "E1" }
            };

            var seqs = new List<SequenciaPoligonal> { new() { EhPrincipal = true, Metadados = metadados } };
            var processor = CriarProcessor();

            var esboco = processor.GerarEsbocoBruto(seqs, estacoes);
            var res = processor.Processar(seqs, estacoes, new Dictionary<string, PontoCoordenada>());

            esboco.PoligonalBruta.Should().HaveCount(4);
            esboco.PoligonalBruta[1].AzimuteChegada.Should().BeApproximately(90.0, ToleranciaAngularGraus);
            esboco.PoligonalBruta[2].AzimuteChegada.Should().BeApproximately(210.0, ToleranciaAngularGraus);
            esboco.PoligonalBruta[3].AzimuteChegada.Should().BeApproximately(330.0, ToleranciaAngularGraus);
            esboco.ErroLinear.Should().BeApproximately(0.0, ToleranciaLinearMetros);

            res.AprovadoNorma.Should().BeTrue();
            res.ErroAngular.Should().BeApproximately(0.0, ToleranciaAngularGraus);
            res.ErroLinear.Should().BeApproximately(0.0, ToleranciaLinearMetros);
        }

        [Fact]
        public void Processar_ConferenciaAntesDoZeroSetEPosVante_SelecionaUltimaReAnteriorAVantePorOrdemArquivo()
        {
            // Triângulo equilátero fechado E1 -> P1 -> P2 -> E1 (Az_partida = 0°, ângulos líquidos: 90°, 300°, 300°, fechamento 210°).
            // Leituras inseridas fora de ordem na lista para validar ordenação por OrdemArquivo.
            const double lado = 100.0;
            var e1S1 = CriarEstacao("E1", 1,
                CriarLeitura("E1", "REF", 0.0050, lado, TipoLeitura.Re, "re", ordem: 4),
                CriarLeitura("E1", "P1", 90.0010, lado, TipoLeitura.Poligonal, "vante", ordem: 3),
                CriarLeitura("E1", "REF", 0.0010, lado, TipoLeitura.Re, "re", ordem: 2),
                CriarLeitura("E1", "REF", 359.9980, lado, TipoLeitura.Re, "re", ordem: 1));

            var p1 = CriarEstacao("P1", 1,
                CriarLeitura("P1", "E1", 0.0000, lado, TipoLeitura.ReLocal, "re", ordem: 11),
                CriarLeitura("P1", "P2", 300.0000, lado, TipoLeitura.Poligonal, "vante", ordem: 12),
                CriarLeitura("P1", "E1", 359.9990, lado, TipoLeitura.ReLocal, "re", ordem: 10));

            var p2 = CriarEstacao("P2", 1,
                CriarLeitura("P2", "P1", 0.0, lado, TipoLeitura.ReLocal, "re", ordem: 20),
                CriarLeitura("P2", "E1", 300.0, lado, TipoLeitura.Poligonal, "vante", ordem: 21));

            var e1S2 = CriarEstacao("E1", 2,
                CriarLeitura("E1", "P2", 0.0090, lado, TipoLeitura.ReLocal, "re", ordem: 35),
                CriarLeitura("E1", "REF", 210.0, lado, TipoLeitura.Poligonal, "vante", ordem: 33),
                CriarLeitura("E1", "P2", 0.0000, lado, TipoLeitura.ReLocal, "re", ordem: 32),
                CriarLeitura("E1", "P2", 359.9997, lado, TipoLeitura.ReLocal, "re", ordem: 30));

            var estacoes = new List<Estacao> { e1S1, p1, p2, e1S2 };
            var metadados = new MetadadosCenario
            {
                TipoCenario = TipoCenarioPoligonal.Fechada,
                PartidaX = 0.0,
                PartidaY = 0.0,
                PartidaZ = 100.0,
                AzimutePartida = 0.0,
                NomeRe = "REF",
                SequenciaEstacoesSelecionadas = new List<string> { "E1", "P1", "P2", "E1" }
            };

            var res = CriarProcessor().Processar(
                new List<SequenciaPoligonal> { new() { EhPrincipal = true, Metadados = metadados } },
                estacoes,
                new Dictionary<string, PontoCoordenada>());

            res.AprovadoNorma.Should().BeTrue();
            res.ErroAngular.Should().BeApproximately(0.0, ToleranciaAngularGraus);
            res.ErroLinear.Should().BeApproximately(0.0, ToleranciaLinearMetros);
        }

        [Fact]
        public void Processar_Fbk121377_DescontaHzReInicialEZeroSetNaReocupacao_Produz69_84Segundos()
        {
            var linhas = File.ReadAllLines(ResolverCaminhoCaderneta("121377.FBK"));
            var caderneta = new LeituraArquivoFactory().ProcessarArquivoComResultado(FormatoArquivoEntrada.Fbk, linhas);
            var estacoesUnificadas = new OrganizarCaminhamento().UnificarEstacoes(caderneta.Estacoes);

            var e1 = caderneta.PontosConhecidosGlobais["E1"];
            var e4 = caderneta.PontosConhecidosGlobais["E4"];
            var metadados = new MetadadosCenario
            {
                TipoCenario = TipoCenarioPoligonal.Fechada,
                PartidaX = e1.X,
                PartidaY = e1.Y,
                PartidaZ = e1.Z,
                UsarCoordenadaRe = true,
                ReX = e4.X,
                ReY = e4.Y,
                ReZ = e4.Z,
                NomeRe = "E4",
                SequenciaEstacoesSelecionadas = new List<string> { "E1", "P1", "P2", "E1" },
                Tolerancias = ParametrosTolerancia.Padrao,
                SentinelasDescartadas = caderneta.SentinelasDescartadas
            };

            var seqs = new List<SequenciaPoligonal> { new() { EhPrincipal = true, Metadados = metadados } };
            var processor = CriarProcessor();

            var resUnificado = processor.Processar(seqs, estacoesUnificadas, new Dictionary<string, PontoCoordenada>(caderneta.PontosConhecidosGlobais));
            var resDireto = processor.Processar(seqs, caderneta.Estacoes, new Dictionary<string, PontoCoordenada>(caderneta.PontosConhecidosGlobais));

            double erroSegundosUnificado = Math.Abs(resUnificado.ErroAngular) * 3600.0;
            double erroSegundosDireto = Math.Abs(resDireto.ErroAngular) * 3600.0;

            erroSegundosUnificado.Should().BeApproximately(69.84, ToleranciaAngularSegundos);
            erroSegundosDireto.Should().BeApproximately(69.84, ToleranciaAngularSegundos);

            double azPartida = GeometriaTopograficaHelper.CalcularAzimutePorCoordenadas(e1.X, e1.Y, e4.X, e4.Y);
            double azEsperadoP1 = GeometriaTopograficaHelper.Normalizar360(azPartida + (346.8847 - 0.0003));
            resUnificado.PoligonalBruta[1].AzimuteChegada.Should().BeApproximately(azEsperadoP1, 1e-6);
        }

        [Fact]
        public void Processar_Fbk113503_Preserva30_96SegundosEAprovacaoNormativa()
        {
            var linhas = File.ReadAllLines(ResolverCaminhoCaderneta("113503.FBK"));
            var caderneta = new LeituraArquivoFactory().ProcessarArquivoComResultado(FormatoArquivoEntrada.Fbk, linhas);
            var estacoesUnificadas = new OrganizarCaminhamento().UnificarEstacoes(caderneta.Estacoes);

            var e1 = caderneta.PontosConhecidosGlobais["E1"];
            var e4 = caderneta.PontosConhecidosGlobais["E4"];
            var metadados = new MetadadosCenario
            {
                TipoCenario = TipoCenarioPoligonal.Fechada,
                PartidaX = e1.X,
                PartidaY = e1.Y,
                PartidaZ = e1.Z,
                UsarCoordenadaRe = true,
                ReX = e4.X,
                ReY = e4.Y,
                ReZ = e4.Z,
                NomeRe = "E4",
                SequenciaEstacoesSelecionadas = new List<string> { "E1", "P1", "P2", "E1" },
                Tolerancias = ParametrosTolerancia.Padrao,
                SentinelasDescartadas = caderneta.SentinelasDescartadas
            };

            var res = CriarProcessor().Processar(
                new List<SequenciaPoligonal> { new() { EhPrincipal = true, Metadados = metadados } },
                estacoesUnificadas,
                new Dictionary<string, PontoCoordenada>(caderneta.PontosConhecidosGlobais));

            res.AprovadoNorma.Should().BeTrue();
            (Math.Abs(res.ErroAngular) * 3600.0).Should().BeApproximately(30.96, ToleranciaAngularSegundos);
        }

        [Fact]
        public void Processar_CsvSemReExplicita_AssumeHzReZeroSemRegressao()
        {
            var linhas = new[]
            {
                "COORD;A;721803.217;7702490.066;650.354",
                "COORD;REF;721810.622;7702474.274;0.000",
                "A;34.2821;VANTE;90.5033;50.662;1.58;B;1.58",
                "A;207.1630;Marco;89.2624;33.877;1.64;A2;1.56",
                "B;117.3823;VANTE;88.1118;61.282;1.63;C;1.58",
                "C;27.5417;VANTE;90.4622;95.897;1.54;A;1.58"
            };

            var caderneta = new LeituraArquivoFactory().ProcessarArquivoComResultado(FormatoArquivoEntrada.CsvPadrao, linhas);
            var estacoesUnificadas = new OrganizarCaminhamento().UnificarEstacoes(caderneta.Estacoes);

            var ptA = caderneta.PontosConhecidosGlobais["A"];
            var ptRef = caderneta.PontosConhecidosGlobais["REF"];
            var metadados = new MetadadosCenario
            {
                TipoCenario = TipoCenarioPoligonal.Fechada,
                PartidaX = ptA.X,
                PartidaY = ptA.Y,
                PartidaZ = ptA.Z,
                UsarCoordenadaRe = true,
                ReX = ptRef.X,
                ReY = ptRef.Y,
                ReZ = ptRef.Z,
                NomeRe = "REF",
                SequenciaEstacoesSelecionadas = new List<string> { "A", "B", "C", "A" },
                Tolerancias = ParametrosTolerancia.Padrao
            };

            var res = CriarProcessor().Processar(
                new List<SequenciaPoligonal> { new() { EhPrincipal = true, Metadados = metadados } },
                estacoesUnificadas,
                new Dictionary<string, PontoCoordenada>(caderneta.PontosConhecidosGlobais));

            double azPartida = GeometriaTopograficaHelper.CalcularAzimutePorCoordenadas(ptA.X, ptA.Y, ptRef.X, ptRef.Y);
            double azEsperadoB = GeometriaTopograficaHelper.Normalizar360(azPartida + ConversorAngulos.DeFormatoCompacto(34.2821));

            res.PoligonalBruta.Should().HaveCount(4);
            res.PoligonalBruta[1].AzimuteChegada.Should().BeApproximately(azEsperadoB, 1e-6);
        }

        [Fact]
        public void Processar_AbertaOrientadaEnquadradaELinhaBase_DescontamHzReNoCaminhamento()
        {
            // E1 (0,0,100) com ré REF (Az=0°) lida em 20°; vante P1 em 110° (Az=90°, d=100m -> (100,0,100))
            // P1 com ré E1 lida em 350°; vante P2 em 80° (alpha=90° => Az(P1->P2)=0°, d=100m -> (100,100,100))
            Estacao[] CriarBase() => new[]
            {
                CriarEstacao("E1", 1,
                    CriarLeitura("E1", "REF", 20.0, 50.0, TipoLeitura.Re, "re", ordem: 1),
                    CriarLeitura("E1", "P1", 110.0, 100.0, TipoLeitura.Poligonal, "vante", ordem: 2)),
                CriarEstacao("P1", 1,
                    CriarLeitura("P1", "E1", 350.0, 100.0, TipoLeitura.ReLocal, "re", ordem: 3),
                    CriarLeitura("P1", "P2", 80.0, 100.0, TipoLeitura.Poligonal, "vante", ordem: 4))
            };

            var processor = CriarProcessor();

            var metaAberta = new MetadadosCenario
            {
                TipoCenario = TipoCenarioPoligonal.AbertaOrientada,
                PartidaX = 0.0,
                PartidaY = 0.0,
                PartidaZ = 100.0,
                AzimutePartida = 0.0,
                NomeRe = "REF",
                SequenciaEstacoesSelecionadas = new List<string> { "E1", "P1", "P2" }
            };
            var resAberta = processor.Processar(
                new List<SequenciaPoligonal> { new() { EhPrincipal = true, Metadados = metaAberta } },
                CriarBase().ToList(),
                new Dictionary<string, PontoCoordenada>());

            resAberta.Poligonal[^1].X.Should().BeApproximately(100.0, ToleranciaLinearMetros);
            resAberta.Poligonal[^1].Y.Should().BeApproximately(100.0, ToleranciaLinearMetros);
            resAberta.Poligonal[^1].AzimuteChegada.Should().BeApproximately(0.0, ToleranciaAngularGraus);

            var metaLinhaBase = new MetadadosCenario
            {
                TipoCenario = TipoCenarioPoligonal.VerificacaoLinhaBase,
                PartidaX = 0.0,
                PartidaY = 0.0,
                PartidaZ = 100.0,
                AzimutePartida = 0.0,
                NomeRe = "REF",
                ChegadaX = 100.0,
                ChegadaY = 100.0,
                ChegadaZ = 100.0,
                NomeChegada = "P2",
                SequenciaEstacoesSelecionadas = new List<string> { "E1", "P1", "P2" }
            };
            var resLinhaBase = processor.Processar(
                new List<SequenciaPoligonal> { new() { EhPrincipal = true, Metadados = metaLinhaBase } },
                CriarBase().ToList(),
                new Dictionary<string, PontoCoordenada>());

            resLinhaBase.LaudoLinhaBase.Should().NotBeNull();
            resLinhaBase.LaudoLinhaBase.ErroLinearMm.Should().BeApproximately(0.0, 0.1);
            resLinhaBase.Poligonal[^1].X.Should().BeApproximately(100.0, ToleranciaLinearMetros);
            resLinhaBase.Poligonal[^1].Y.Should().BeApproximately(100.0, ToleranciaLinearMetros);

            var metaEnquadrada = new MetadadosCenario
            {
                TipoCenario = TipoCenarioPoligonal.Enquadrada,
                PartidaX = 0.0,
                PartidaY = 0.0,
                PartidaZ = 100.0,
                AzimutePartida = 0.0,
                NomeRe = "REF",
                ChegadaX = 100.0,
                ChegadaY = 100.0,
                ChegadaZ = 100.0,
                NomeChegada = "P2",
                AzimuteChegada = 180.0,
                SequenciaEstacoesSelecionadas = new List<string> { "E1", "P1", "P2" }
            };
            var resEnquadrada = processor.Processar(
                new List<SequenciaPoligonal> { new() { EhPrincipal = true, Metadados = metaEnquadrada } },
                CriarBase().ToList(),
                new Dictionary<string, PontoCoordenada>());

            resEnquadrada.AprovadoNorma.Should().BeTrue();
            resEnquadrada.ErroAngular.Should().BeApproximately(0.0, ToleranciaAngularGraus);
            resEnquadrada.ErroLinear.Should().BeApproximately(0.0, ToleranciaLinearMetros);
        }

        [Fact]
        public void Processar_PoligonalFechada_ReocupacaoSomenteComReEIrradiacoes_NaoUsaReComoFechamento()
        {
            const double lado = 100.0;
            // AzimutePartida = 150° (colinear a E1->P2=330°+180°) para isolar erro de anguloFechamento sem fechamento externo.
            // E1: Az(E1->P1)=90° => alpha1=300°, ré=15° => vante=315°
            var e1S1 = CriarEstacao("E1", 1,
                CriarLeitura("E1", "REF", 15.0, lado, TipoLeitura.Re, "re", ordem: 1),
                CriarLeitura("E1", "P1", 315.0, lado, TipoLeitura.Poligonal, "vante", ordem: 2));
            var p1 = CriarEstacao("P1", 1,
                CriarLeitura("P1", "E1", 350.0, lado, TipoLeitura.ReLocal, "re", ordem: 3),
                CriarLeitura("P1", "P2", 290.0, lado, TipoLeitura.Poligonal, "vante", ordem: 4));
            var p2 = CriarEstacao("P2", 1,
                CriarLeitura("P2", "P1", 45.25, lado, TipoLeitura.ReLocal, "re", ordem: 5),
                CriarLeitura("P2", "E1", 345.25, lado, TipoLeitura.Poligonal, "vante", ordem: 6));
            var e1S2 = CriarEstacao("E1", 2,
                CriarLeitura("E1", "REF", 25.0, lado, TipoLeitura.Re, "re", ordem: 7),
                CriarLeitura("E1", "D1", 120.0, 20.0, TipoLeitura.Irradiacao, null, ordem: 8));

            var metadados = new MetadadosCenario
            {
                TipoCenario = TipoCenarioPoligonal.Fechada,
                PartidaX = 1000.0,
                PartidaY = 1000.0,
                PartidaZ = 100.0,
                AzimutePartida = 150.0,
                NomeRe = "REF",
                SequenciaEstacoesSelecionadas = new List<string> { "E1", "P1", "P2", "E1" }
            };

            var res = CriarProcessor().Processar(
                new List<SequenciaPoligonal> { new() { EhPrincipal = true, Metadados = metadados } },
                new List<Estacao> { e1S1, p1, p2, e1S2 },
                new Dictionary<string, PontoCoordenada>());

            res.AprovadoNorma.Should().BeTrue();
            res.ErroAngular.Should().BeApproximately(0.0, ToleranciaAngularGraus);
        }

        [Fact]
        public void Processar_PoligonalFechada_EstacaoInicialComBlocoAnteriorDeConferenciaSemFechamento_IgnoraBlocoAnterior()
        {
            const double lado = 100.0;
            var e1Conf = new Estacao { Nome = "E1", NumeroSessao = 1, AlturaInstrumento = 1.50 };
            e1Conf.AdicionarVisada(CriarLeitura("E1", "REF", 12.0, lado, TipoLeitura.Re, "re", ordem: 1));
            e1Conf.AdicionarVisada(CriarLeitura("E1", "REF", 12.0, lado, TipoLeitura.Re, "re", ordem: 2));

            var e1Partida = new Estacao { Nome = "E1", NumeroSessao = 2, AlturaInstrumento = 1.60 };
            e1Partida.AdicionarVisada(CriarLeitura("E1", "REF", 15.0, lado, TipoLeitura.Re, "re", ordem: 3));
            e1Partida.AdicionarVisada(CriarLeitura("E1", "P1", 315.0, lado, TipoLeitura.Poligonal, "vante", ordem: 4));

            var p1 = CriarEstacao("P1", 1,
                CriarLeitura("P1", "E1", 350.0, lado, TipoLeitura.ReLocal, "re", ordem: 5),
                CriarLeitura("P1", "P2", 290.0, lado, TipoLeitura.Poligonal, "vante", ordem: 6));
            var p2 = CriarEstacao("P2", 1,
                CriarLeitura("P2", "P1", 45.25, lado, TipoLeitura.ReLocal, "re", ordem: 7),
                CriarLeitura("P2", "E1", 345.25, lado, TipoLeitura.Poligonal, "vante", ordem: 8));

            var metadados = new MetadadosCenario
            {
                TipoCenario = TipoCenarioPoligonal.Fechada,
                PartidaX = 1000.0,
                PartidaY = 1000.0,
                PartidaZ = 100.0,
                AzimutePartida = 150.0,
                NomeRe = "REF",
                SequenciaEstacoesSelecionadas = new List<string> { "E1", "P1", "P2", "E1" }
            };

            var res = CriarProcessor().Processar(
                new List<SequenciaPoligonal> { new() { EhPrincipal = true, Metadados = metadados } },
                new List<Estacao> { e1Conf, e1Partida, p1, p2 },
                new Dictionary<string, PontoCoordenada>());

            res.AprovadoNorma.Should().BeTrue();
            res.ErroAngular.Should().BeApproximately(0.0, ToleranciaAngularGraus);
        }

        [Fact]
        public void Processar_PoligonalFechada_TerceiraOcupacaoComReEmRefSemFechamento_PreservaFechamentoDaSessao2()
        {
            const double lado = 100.0;
            var e1S1 = CriarEstacao("E1", 1,
                CriarLeitura("E1", "REF", 15.0, lado, TipoLeitura.Re, "re", ordem: 1),
                CriarLeitura("E1", "P1", 105.0, lado, TipoLeitura.Poligonal, "vante", ordem: 2));
            var p1 = CriarEstacao("P1", 1,
                CriarLeitura("P1", "E1", 350.0, lado, TipoLeitura.ReLocal, "re", ordem: 3),
                CriarLeitura("P1", "P2", 290.0, lado, TipoLeitura.Poligonal, "vante", ordem: 4));
            var p2 = CriarEstacao("P2", 1,
                CriarLeitura("P2", "P1", 45.25, lado, TipoLeitura.ReLocal, "re", ordem: 5),
                CriarLeitura("P2", "E1", 345.25, lado, TipoLeitura.Poligonal, "vante", ordem: 6));
            var e1S2 = CriarEstacao("E1", 2,
                CriarLeitura("E1", "P2", 180.0, lado, TipoLeitura.ReLocal, "re", ordem: 7),
                CriarLeitura("E1", "REF", 30.0, lado, TipoLeitura.Poligonal, "vante", ordem: 8));
            var e1S3 = CriarEstacao("E1", 3,
                CriarLeitura("E1", "REF", 0.0, lado, TipoLeitura.Re, "re", ordem: 9),
                CriarLeitura("E1", "D2", 95.0, 15.0, TipoLeitura.Irradiacao, null, ordem: 10));

            var metadados = new MetadadosCenario
            {
                TipoCenario = TipoCenarioPoligonal.Fechada,
                PartidaX = 1000.0,
                PartidaY = 1000.0,
                PartidaZ = 100.0,
                AzimutePartida = 0.0,
                NomeRe = "REF",
                SequenciaEstacoesSelecionadas = new List<string> { "E1", "P1", "P2", "E1" }
            };

            var res = CriarProcessor().Processar(
                new List<SequenciaPoligonal> { new() { EhPrincipal = true, Metadados = metadados } },
                new List<Estacao> { e1S1, p1, p2, e1S2, e1S3 },
                new Dictionary<string, PontoCoordenada>());

            res.AprovadoNorma.Should().BeTrue();
            res.ErroAngular.Should().BeApproximately(0.0, ToleranciaAngularGraus);
        }

        [Fact]
        public void VerificacaoLinhaBase_PoligonalBrutaIncompativelComPartida_RecalculaAPartirDasLeituras()
        {
            var partida = new PontoCoordenada { Nome = "E1", X = 0.0, Y = 0.0, Z = 100.0, AzimuteChegada = 90.0 };
            var chegada = new PontoCoordenada { Nome = "E3", X = 100.0, Y = 0.0, Z = 100.0 };
            var leituras = new List<LeituraEstacaoTotal>
            {
                CriarLeitura("E1", "E2", 0.0, 50.0, TipoLeitura.Poligonal, "vante"),
                CriarLeitura("E2", "E3", 180.0, 50.0, TipoLeitura.Poligonal, "vante")
            };

            var poligonalBrutaIncompativel = new List<PontoCoordenada>
            {
                new() { Nome = "OUTRO", X = 999.0, Y = 999.0, Z = 0.0, AzimuteChegada = 0.0 },
                new() { Nome = "E2", X = 999.0, Y = 1049.0, Z = 0.0, AzimuteChegada = 0.0 },
                new() { Nome = "E3", X = 999.0, Y = 1099.0, Z = 0.0, AzimuteChegada = 0.0 }
            };

            var input = new CompensacaoPoligonalInputDTO
            {
                PontoPartida = partida,
                PontoChegada = chegada,
                AzimuteInicial = 90.0,
                Leituras = leituras,
                PoligonalBruta = poligonalBrutaIncompativel,
                Tolerancias = ParametrosTolerancia.Padrao,
                Metadados = new MetadadosCenario
                {
                    TipoCenario = TipoCenarioPoligonal.VerificacaoLinhaBase,
                    PartidaX = 0.0,
                    PartidaY = 0.0,
                    PartidaZ = 100.0,
                    ChegadaX = 100.0,
                    ChegadaY = 0.0,
                    ChegadaZ = 100.0,
                    NomeChegada = "E3"
                }
            };

            var res = new VerificacaoLinhaBaseStrategy().Compensar(input);

            res.AprovadoNorma.Should().BeTrue();
            res.LaudoLinhaBase!.ErroLinearMm.Should().BeApproximately(0.0, 0.1);
        }

        [Fact]
        public void CalculoPoligonalVisitor_ComReNaoNula_DescontaHzReNaPropagacao()
        {
            var partida = new PontoCoordenada { Nome = "E1", X = 0.0, Y = 0.0, Z = 100.0 };
            var estacao = CriarEstacao("E1", 1,
                CriarLeitura("E1", "REF", 15.0, 50.0, TipoLeitura.Re, "re", ordem: 1),
                CriarLeitura("E1", "P1", 105.0, 100.0, TipoLeitura.Poligonal, "vante", ordem: 2));

            var visitor = new CalculoPoligonalVisitor(partida, 0.0);
            estacao.Accept(visitor);

            visitor.PontosCalculados.Should().HaveCount(2);
            visitor.PontosCalculados[1].AzimuteChegada.Should().BeApproximately(90.0, ToleranciaAngularGraus);
            visitor.PontosCalculados[1].X.Should().BeApproximately(100.0, ToleranciaLinearMetros);
            visitor.PontosCalculados[1].Y.Should().BeApproximately(0.0, ToleranciaLinearMetros);
        }

        [Fact]
        public void Processar_PoligonalEnquadrada_ComEstacaoChegadaEConferenciaAntesDoZeroSet_DescontaUltimaRe()
        {
            var e1 = CriarEstacao("E1", 1,
                CriarLeitura("E1", "REF", 20.0, 50.0, TipoLeitura.Re, "re", ordem: 1),
                CriarLeitura("E1", "P1", 110.0, 100.0, TipoLeitura.Poligonal, "vante", ordem: 2));
            var p1 = CriarEstacao("P1", 1,
                CriarLeitura("P1", "E1", 350.0, 100.0, TipoLeitura.ReLocal, "re", ordem: 3),
                CriarLeitura("P1", "P2", 80.0, 100.0, TipoLeitura.Poligonal, "vante", ordem: 4));
            var p2 = CriarEstacao("P2", 1,
                CriarLeitura("P2", "P1", 359.9, 100.0, TipoLeitura.ReLocal, "re", ordem: 5),
                CriarLeitura("P2", "P1", 10.0, 100.0, TipoLeitura.ReLocal, "re", ordem: 6),
                CriarLeitura("P2", "MARCO_FIM", 190.0, 80.0, TipoLeitura.Poligonal, "vante", ordem: 7));

            var meta = new MetadadosCenario
            {
                TipoCenario = TipoCenarioPoligonal.Enquadrada,
                PartidaX = 0.0,
                PartidaY = 0.0,
                PartidaZ = 100.0,
                AzimutePartida = 0.0,
                NomeRe = "REF",
                ChegadaX = 100.0,
                ChegadaY = 100.0,
                ChegadaZ = 100.0,
                NomeChegada = "P2",
                AzimuteChegada = 0.0,
                SequenciaEstacoesSelecionadas = new List<string> { "E1", "P1", "P2" }
            };

            var res = CriarProcessor().Processar(
                new List<SequenciaPoligonal> { new() { EhPrincipal = true, Metadados = meta } },
                new List<Estacao> { e1, p1, p2 },
                new Dictionary<string, PontoCoordenada>());

            res.AprovadoNorma.Should().BeTrue();
            res.ErroAngular.Should().BeApproximately(0.0, ToleranciaAngularGraus);
            res.ErroLinear.Should().BeApproximately(0.0, ToleranciaLinearMetros);
        }

        [Fact]
        public void Processar_SetupIdComBacksightSemSetupIdEmSessoesUnificadas_NaoVazaEntreSetups()
        {
            const double lado = 100.0;
            var e1 = CriarEstacao("E1", 1,
                CriarLeitura("E1", "REF", 15.0, lado, TipoLeitura.Re, "re", ordem: 1, setupId: "s1"),
                CriarLeitura("E1", "P1", 105.0, lado, TipoLeitura.Poligonal, "vante", ordem: 2, setupId: "s1"),
                CriarLeitura("E1", "P2", 180.0, lado, TipoLeitura.ReLocal, "re", ordem: 7, setupId: null),
                CriarLeitura("E1", "REF", 30.0, lado, TipoLeitura.Poligonal, "fechamento", ordem: 8, setupId: "s2"));
            var p1 = CriarEstacao("P1", 1,
                CriarLeitura("P1", "E1", 350.0, lado, TipoLeitura.ReLocal, "re", ordem: 3),
                CriarLeitura("P1", "P2", 290.0, lado, TipoLeitura.Poligonal, "vante", ordem: 4));
            var p2 = CriarEstacao("P2", 1,
                CriarLeitura("P2", "P1", 45.25, lado, TipoLeitura.ReLocal, "re", ordem: 5),
                CriarLeitura("P2", "E1", 345.25, lado, TipoLeitura.Poligonal, "vante", ordem: 6));

            var meta = new MetadadosCenario
            {
                TipoCenario = TipoCenarioPoligonal.Fechada,
                PartidaX = 0.0,
                PartidaY = 0.0,
                PartidaZ = 100.0,
                AzimutePartida = 0.0,
                NomeRe = "REF",
                SequenciaEstacoesSelecionadas = new List<string> { "E1", "P1", "P2", "E1" }
            };

            var res = CriarProcessor().Processar(
                new List<SequenciaPoligonal> { new() { EhPrincipal = true, Metadados = meta } },
                new List<Estacao> { e1, p1, p2 },
                new Dictionary<string, PontoCoordenada>());

            res.AprovadoNorma.Should().BeTrue();
            res.ErroAngular.Should().BeApproximately(0.0, ToleranciaAngularGraus);
        }

        [Fact]
        public void Processar_TodasEstacoesComReArbitrariaEOrdemArquivoForaDeSequencia_OrdenaCronologicamente()
        {
            var e1S1 = CriarEstacao("E1", 1,
                CriarLeitura("E1", "REF", 359.9950, 100, TipoLeitura.Re, "re", ordem: 1),
                CriarLeitura("E1", "REF", 12.3456, 100, TipoLeitura.Re, "re", ordem: 2),
                CriarLeitura("E1", "P1", 257.9195, 100, TipoLeitura.Poligonal, "vante", ordem: 3));

            var p1 = CriarEstacao("P1", 1,
                CriarLeitura("P1", "E1", 359.9990, 100, TipoLeitura.Re, "re", ordem: 4),
                CriarLeitura("P1", "E1", 45.0000, 100, TipoLeitura.Re, "re", ordem: 5),
                CriarLeitura("P1", "P2", 0.0000, 141.421356, TipoLeitura.Poligonal, "vante", ordem: 6));

            var p2 = CriarEstacao("P2", 1,
                CriarLeitura("P2", "P1", 270.0000, 141.421356, TipoLeitura.Re, "re", ordem: 9),
                CriarLeitura("P2", "P1", 10.0000, 141.421356, TipoLeitura.Re, "re", ordem: 7),
                CriarLeitura("P2", "E1", 225.0000, 100, TipoLeitura.Poligonal, "vante", ordem: 10));

            var e1S2 = CriarEstacaoComHi("E1", 2, 1.55,
                CriarLeitura("E1", "P2", 359.9997, 100, TipoLeitura.Re, "re", ordem: 11),
                CriarLeitura("E1", "P2", 180.0000, 100, TipoLeitura.Re, "re", ordem: 12),
                CriarLeitura("E1", "REF", 204.4261, 100, TipoLeitura.Poligonal, "vante", ordem: 13));

            var metadados = new MetadadosCenario
            {
                TipoCenario = TipoCenarioPoligonal.Fechada,
                PartidaX = 0,
                PartidaY = 0,
                PartidaZ = 100,
                AzimutePartida = 204.4261,
                NomeRe = "REF",
                SequenciaEstacoesSelecionadas = new List<string> { "E1", "P1", "P2", "E1" }
            };

            var res = CriarProcessor().Processar(
                new List<SequenciaPoligonal> { new() { EhPrincipal = true, Metadados = metadados } },
                new List<Estacao> { e1S1, p1, p2, e1S2 },
                new Dictionary<string, PontoCoordenada>());

            res.AprovadoNorma.Should().BeTrue();
            res.ErroAngular.Should().BeApproximately(0.0, 1e-6);
            res.ErroLinear.Should().BeApproximately(0.0, ToleranciaLinearMetros);
        }

        [Fact]
        public void Processar_FechadaSemReocupacaoMasComReInicialNaoZerada_NaoConfundeReInicialComFechamento()
        {
            var e1 = CriarEstacao("E1", 1,
                CriarLeitura("E1", "P3", 15.0, 100, TipoLeitura.Re, "re", ordem: 1),
                CriarLeitura("E1", "P3", 15.0, 100, TipoLeitura.Re, "re", ordem: 2),
                CriarLeitura("E1", "P1", 105.0, 100, TipoLeitura.Poligonal, "vante", ordem: 3));
            var p1 = CriarEstacao("P1", 1,
                CriarLeitura("P1", "E1", 5.0, 100, TipoLeitura.Re, "re", ordem: 4),
                CriarLeitura("P1", "P2", 95.0, 100, TipoLeitura.Poligonal, "vante", ordem: 5));
            var p2 = CriarEstacao("P2", 1,
                CriarLeitura("P2", "P1", 25.0, 100, TipoLeitura.Re, "re", ordem: 6),
                CriarLeitura("P2", "P3", 115.0, 100, TipoLeitura.Poligonal, "vante", ordem: 7));
            var p3 = CriarEstacao("P3", 1,
                CriarLeitura("P3", "P2", 350.0, 100, TipoLeitura.Re, "re", ordem: 8),
                CriarLeitura("P3", "E1", 80.0, 100, TipoLeitura.Poligonal, "vante", ordem: 9));

            var metadados = new MetadadosCenario
            {
                TipoCenario = TipoCenarioPoligonal.Fechada,
                PartidaX = 0,
                PartidaY = 0,
                PartidaZ = 100,
                AzimutePartida = 0.0,
                NomeRe = "P3",
                SequenciaEstacoesSelecionadas = new List<string> { "E1", "P1", "P2", "P3", "E1" }
            };

            var res = CriarProcessor().Processar(
                new List<SequenciaPoligonal> { new() { EhPrincipal = true, Metadados = metadados } },
                new List<Estacao> { e1, p1, p2, p3 },
                new Dictionary<string, PontoCoordenada>());

            res.AprovadoNorma.Should().BeTrue();
            res.ErroAngular.Should().BeApproximately(0.0, 1e-6);
            res.ErroLinear.Should().BeApproximately(0.0, ToleranciaLinearMetros);
        }

        [Fact]
        public void Processar_SessaoIrradiacaoAntesDaSessaoVante_VinculaSessaoComVanteEDescontaRe()
        {
            var e1 = CriarEstacao("E1", 1,
                CriarLeitura("E1", "P3", 10.0, 100, TipoLeitura.Re, "re", ordem: 1),
                CriarLeitura("E1", "P1", 100.0, 100, TipoLeitura.Poligonal, "vante", ordem: 2));
            var p1Irr = CriarEstacaoComHi("P1", 1, 1.64,
                CriarLeitura("P1", "E1", 0.0, 100, TipoLeitura.Re, "re", ordem: 3),
                CriarLeitura("P1", "IRR1", 45.0, 20, TipoLeitura.Irradiacao, null, ordem: 4, hi: 1.64));
            var p1Vante = CriarEstacao("P1", 2,
                CriarLeitura("P1", "E1", 20.0, 100, TipoLeitura.Re, "re", ordem: 5),
                CriarLeitura("P1", "P2", 110.0, 100, TipoLeitura.Poligonal, "vante", ordem: 6));
            var p2 = CriarEstacao("P2", 1,
                CriarLeitura("P2", "P1", 0.0, 100, TipoLeitura.Re, "re", ordem: 7),
                CriarLeitura("P2", "P3", 90.0, 100, TipoLeitura.Poligonal, "vante", ordem: 8));
            var p3 = CriarEstacao("P3", 1,
                CriarLeitura("P3", "P2", 0.0, 100, TipoLeitura.Re, "re", ordem: 9),
                CriarLeitura("P3", "E1", 90.0, 100, TipoLeitura.Poligonal, "vante", ordem: 10));

            var metadados = new MetadadosCenario
            {
                TipoCenario = TipoCenarioPoligonal.Fechada,
                PartidaX = 0,
                PartidaY = 0,
                PartidaZ = 100,
                AzimutePartida = 0.0,
                NomeRe = "P3",
                SequenciaEstacoesSelecionadas = new List<string> { "E1", "P1", "P2", "P3", "E1" }
            };

            var res = CriarProcessor().Processar(
                new List<SequenciaPoligonal> { new() { EhPrincipal = true, Metadados = metadados } },
                new List<Estacao> { e1, p1Irr, p1Vante, p2, p3 },
                new Dictionary<string, PontoCoordenada>());

            res.AprovadoNorma.Should().BeTrue();
            res.ErroAngular.Should().BeApproximately(0.0, 1e-6);
            res.ErroLinear.Should().BeApproximately(0.0, ToleranciaLinearMetros);
        }

        [Fact]
        public void Processar_StnDivididoComMesmaHiSemUnificar_RespeitaReAnterior_SemVazarEntreHiDistintos()
        {
            var e1Parte1 = CriarEstacao("E1", 1,
                CriarLeitura("E1", "P2", 10.0, 100, TipoLeitura.Re, "re", ordem: 1));
            var e1Parte2 = CriarEstacao("E1", 1,
                CriarLeitura("E1", "P1", 100.0, 100, TipoLeitura.Poligonal, "vante", ordem: 2));

            var p1Hi1 = CriarEstacao("P1", 1,
                CriarLeitura("P1", "E1", 25.0, 100, TipoLeitura.Re, "re", ordem: 3));
            var p1Hi2 = CriarEstacaoComHi("P1", 2, 1.62,
                CriarLeitura("P1", "P2", 90.0, 100, TipoLeitura.Poligonal, "vante", ordem: 4, hi: 1.62));

            var p2 = CriarEstacao("P2", 1,
                CriarLeitura("P2", "P1", 0.0, 100, TipoLeitura.Re, "re", ordem: 5),
                CriarLeitura("P2", "E1", 90.0, 100, TipoLeitura.Poligonal, "vante", ordem: 6));

            var metadados = new MetadadosCenario
            {
                TipoCenario = TipoCenarioPoligonal.Fechada,
                PartidaX = 0,
                PartidaY = 0,
                PartidaZ = 100,
                AzimutePartida = 0.0,
                NomeRe = "P2",
                SequenciaEstacoesSelecionadas = new List<string> { "E1", "P1", "P2", "E1" }
            };

            var res = CriarProcessor().Processar(
                new List<SequenciaPoligonal> { new() { EhPrincipal = true, Metadados = metadados } },
                new List<Estacao> { e1Parte1, e1Parte2, p1Hi1, p1Hi2, p2 },
                new Dictionary<string, PontoCoordenada>());

            res.PoligonalBruta[1].AzimuteChegada.Should().BeApproximately(90.0, 1e-6);
            res.PoligonalBruta[2].AzimuteChegada.Should().BeApproximately(0.0, 1e-6);
        }

        [Fact]
        public void SubstituirLeituraDeRe_PreservaPosicaoCronologicaNoCalculoDeIrradiacoes()
        {
            var re = CriarLeitura("E1", "REF", 359.0, 100, TipoLeitura.Re, "re", ordem: 1);
            var irr = CriarLeitura("E1", "IRR1", 90.0, 50, TipoLeitura.Irradiacao, null, ordem: 2);
            var e1 = CriarEstacao("E1", 1, re, irr);

            e1.SubstituirLeitura(re.Id, "REF", 0.0, 90.0, 100.0, 1.50, "RE");

            var poligonal = new List<PontoCoordenada> { new() { Nome = "E1", X = 1000, Y = 1000, Z = 100, AzimuteChegada = 0.0 } };
            var conhecidos = new Dictionary<string, PontoCoordenada>(StringComparer.OrdinalIgnoreCase)
            {
                ["REF"] = new() { Nome = "REF", X = 1000, Y = 1100, Z = 100 }
            };

            var visitor = new CalculoIrradiacaoVisitor(poligonal, conhecidos, 0.0);
            e1.Accept(visitor);

            visitor.IrradiacoesCalculadas.Should().ContainSingle();
            visitor.IrradiacoesCalculadas[0].X.Should().BeApproximately(1050.0, ToleranciaLinearMetros);
            visitor.IrradiacoesCalculadas[0].Y.Should().BeApproximately(1000.0, ToleranciaLinearMetros);
        }

        [Fact]
        public void Processar_PoligonalFechadaSemVisadaFechamentoExterna_UsaNInternoEIndependeDeColinearidadeDaRe()
        {
            // Triângulo equilátero interno (60° em cada vértice) com REF não colinear (AzPartida = 200°)
            // e sem visada de fechamento externo na sessão 2.
            const double lado = 100.0;
            var e1 = CriarEstacao("E1", 1,
                CriarLeitura("E1", "REF", 0.0, lado, TipoLeitura.Re, "re", ordem: 1),
                CriarLeitura("E1", "P1", 60.0, lado, TipoLeitura.Poligonal, "vante", ordem: 2));
            var p1 = CriarEstacao("P1", 1,
                CriarLeitura("P1", "E1", 0.0, lado, TipoLeitura.ReLocal, "re", ordem: 3),
                CriarLeitura("P1", "P2", 60.0, lado, TipoLeitura.Poligonal, "vante", ordem: 4));
            var p2 = CriarEstacao("P2", 1,
                CriarLeitura("P2", "P1", 0.0, lado, TipoLeitura.ReLocal, "re", ordem: 5),
                CriarLeitura("P2", "E1", 60.0, lado, TipoLeitura.Poligonal, "vante", ordem: 6));

            var metadados = new MetadadosCenario
            {
                TipoCenario = TipoCenarioPoligonal.Fechada,
                PartidaX = 1000.0,
                PartidaY = 1000.0,
                PartidaZ = 100.0,
                AzimutePartida = 200.0,
                NomeRe = "REF",
                SequenciaEstacoesSelecionadas = new List<string> { "E1", "P1", "P2", "E1" },
                Tolerancias = ParametrosTolerancia.PoligonalPrincipalPP
            };

            var res = CriarProcessor().Processar(
                new List<SequenciaPoligonal> { new() { EhPrincipal = true, Metadados = metadados } },
                new List<Estacao> { e1, p1, p2 },
                new Dictionary<string, PontoCoordenada>());

            res.NumeroEstacoesAngulares.Should().Be(3);
            res.ErroAngular.Should().BeApproximately(0.0, ToleranciaAngularGraus);
            res.AprovadoNorma.Should().BeTrue();
        }
    }
}
