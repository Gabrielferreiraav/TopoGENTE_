using System;
using System.Collections.Generic;
using FluentAssertions;
using TopoGente.Core.Entities;
using TopoGente.Core.Services;
using TopoGente.Core.Strategies;
using Xunit;

namespace TopoGente.Test
{
    public class Modulo3AjustamentoNbr2021Tests
    {
        private static LevantamentoProcessor CriarProcessor()
            => new(new ClassificadorGrafo(), new CompensacaoStrategyFactory());

        private static LeituraEstacaoTotal CriarLeitura(
            string estacao,
            string visado,
            double hz,
            double dist,
            double zenital,
            TipoLeitura tipo,
            string? purpose,
            int ordem) => new()
        {
            EstacaoOcupada = estacao,
            PontoVisado = visado,
            AnguloHorizontal = hz,
            AnguloVertical = zenital,
            DistanciaInclinada = dist,
            AlturaInstrumento = 1.50,
            AlturaPrisma = 1.50,
            Tipo = tipo,
            Purpose = purpose,
            OrdemArquivo = ordem
        };

        private static Estacao CriarEstacao(string nome, int sessao, params LeituraEstacaoTotal[] leituras)
        {
            var est = new Estacao { Nome = nome, NumeroSessao = sessao, AlturaInstrumento = 1.50 };
            foreach (var l in leituras) est.AdicionarVisada(l);
            return est;
        }

        [Fact]
        public void Processar_ComVisadasReciprocas_CancelaErroSistematicoDeIndiceVertical()
        {
            // Erro sistemático de +0.02° no ângulo zenital em todas as visadas (unilateral acumularia ~ -105 mm).
            // Com redução recíproca (dn_av - dn_re)/2, o erro sistemático se cancela (fz ~ 0 mm).
            const double lado = 100.0;
            const double zenitalComErro = 90.02;

            var e1 = CriarEstacao("E1", 1,
                CriarLeitura("E1", "P2", 0.0, lado, zenitalComErro, TipoLeitura.Re, "re", 1),
                CriarLeitura("E1", "P1", 90.0, lado, zenitalComErro, TipoLeitura.Poligonal, "vante", 2));
            var p1 = CriarEstacao("P1", 1,
                CriarLeitura("P1", "E1", 0.0, lado, zenitalComErro, TipoLeitura.ReLocal, "re", 3),
                CriarLeitura("P1", "P2", 60.0, lado, zenitalComErro, TipoLeitura.Poligonal, "vante", 4));
            var p2 = CriarEstacao("P2", 1,
                CriarLeitura("P2", "P1", 0.0, lado, zenitalComErro, TipoLeitura.ReLocal, "re", 5),
                CriarLeitura("P2", "E1", 60.0, lado, zenitalComErro, TipoLeitura.Poligonal, "vante", 6));

            var e1Corr = CriarEstacao("E1", 1,
                CriarLeitura("E1", "P2", 0.0, lado, zenitalComErro, TipoLeitura.Re, "re", 1),
                CriarLeitura("E1", "P1", 60.0, lado, zenitalComErro, TipoLeitura.Poligonal, "vante", 2));

            var meta = new MetadadosCenario
            {
                TipoCenario = TipoCenarioPoligonal.Fechada,
                PartidaX = 1000,
                PartidaY = 1000,
                PartidaZ = 100,
                AzimutePartida = 0.0,
                NomeRe = "P2",
                SequenciaEstacoesSelecionadas = new List<string> { "E1", "P1", "P2", "E1" },
                Tolerancias = ParametrosTolerancia.PoligonalPrincipalPP
            };

            var res = CriarProcessor().Processar(
                new List<SequenciaPoligonal> { new() { EhPrincipal = true, Metadados = meta } },
                new List<Estacao> { e1Corr, p1, p2 },
                new Dictionary<string, PontoCoordenada>());

            res.AprovadoNorma.Should().BeTrue();
            Math.Abs(res.ErroFechamentoZ).Should().BeLessThan(0.001);
        }

        [Fact]
        public void Compensar_QuandoReprovaAngular_CalculaErroLinearPosGiroEPreservaErroAltimetrico()
        {
            var strategy = new CompensacaoFechadaStrategy();
            var partida = new PontoCoordenada { Nome = "E1", X = 0, Y = 0, Z = 100, AzimuteChegada = 0.0 };
            var p1 = new PontoCoordenada { Nome = "P1", X = 100, Y = 0, Z = 100.05, AzimuteChegada = 90.0 };
            var p2 = new PontoCoordenada { Nome = "P2", X = 100, Y = 100, Z = 100.10, AzimuteChegada = 0.0 };
            var p3 = new PontoCoordenada { Nome = "P3", X = 0, Y = 100, Z = 100.15, AzimuteChegada = 270.0 };
            var chegada = new PontoCoordenada { Nome = "E1", X = 0, Y = 0, Z = 100.20, AzimuteChegada = 180.0 };

            var leituras = new List<LeituraEstacaoTotal>
            {
                CriarLeitura("E1", "P1", 90.0, 100.0, 90.0, TipoLeitura.Poligonal, "vante", 1),
                CriarLeitura("P1", "P2", 90.0, 100.0, 90.0, TipoLeitura.Poligonal, "vante", 2),
                CriarLeitura("P2", "P3", 90.0, 100.0, 90.0, TipoLeitura.Poligonal, "vante", 3),
                CriarLeitura("P3", "E1", 90.0, 100.0, 90.0, TipoLeitura.Poligonal, "vante", 4)
            };

            var reducoes = new List<(double, double)>
            {
                (100.0, 0.05),
                (100.0, 0.05),
                (100.0, 0.05),
                (100.0, 0.05)
            };

            var input = new CompensacaoPoligonalInputDTO
            {
                PontoPartida = partida,
                PontoChegada = chegada,
                AzimuteInicial = 0.0,
                AnguloFechamento = 1.0, // Erro angular de +1° (reprova norma)
                NumeroEstacoesAngulares = 4,
                PossuiVisadaFechamentoExterna = true,
                Leituras = leituras,
                ReducoesReciprocas = reducoes,
                PoligonalBruta = new List<PontoCoordenada> { partida, p1, p2, p3, chegada },
                Tolerancias = ParametrosTolerancia.PoligonalPrincipalPP
            };

            var res = strategy.Compensar(input);

            res.AprovadoNorma.Should().BeFalse();
            res.ErroAltimetrico.Should().BeApproximately(0.20, 1e-6);
            res.ErroLinearTotal.Should().BeGreaterThan(0.5);
            res.PrecisaoRelativa.Should().BeGreaterThan(0.0);
        }

        [Fact]
        public void Compensar_RateioAltimetrico_DistribuiProporcionalmenteADistanciaHorizontal()
        {
            var strategy = new CompensacaoFechadaStrategy();
            var partida = new PontoCoordenada { Nome = "E1", X = 0, Y = 0, Z = 100.0, AzimuteChegada = 0.0 };
            var p1 = new PontoCoordenada { Nome = "P1", X = 100, Y = 0, Z = 100.0, AzimuteChegada = 90.0 };
            var p2 = new PontoCoordenada { Nome = "P2", X = 100, Y = 200, Z = 100.0, AzimuteChegada = 0.0 };
            var p3 = new PontoCoordenada { Nome = "P3", X = 0, Y = 200, Z = 100.0, AzimuteChegada = 270.0 };
            var chegada = new PontoCoordenada { Nome = "E1", X = 0, Y = 0, Z = 100.06, AzimuteChegada = 180.0 };

            // Perímetro = 100 + 200 + 100 + 200 = 600 m; fz = +0.06 m
            // Lance 1 (100 m) recebe -0.01 m -> Z(P1) = 100.00 - 0.01 = 99.99 m (se dn=0,06 no lance 1: 100.05 m)
            var leituras = new List<LeituraEstacaoTotal>
            {
                CriarLeitura("E1", "P1", 90.0, 100.0, 90.0, TipoLeitura.Poligonal, "vante", 1),
                CriarLeitura("P1", "P2", 90.0, 200.0, 90.0, TipoLeitura.Poligonal, "vante", 2),
                CriarLeitura("P2", "P3", 90.0, 100.0, 90.0, TipoLeitura.Poligonal, "vante", 3),
                CriarLeitura("P3", "E1", 90.0, 200.0, 90.0, TipoLeitura.Poligonal, "vante", 4)
            };

            var reducoes = new List<(double, double)>
            {
                (100.0, 0.06),
                (200.0, 0.0),
                (100.0, 0.0),
                (200.0, 0.0)
            };

            var input = new CompensacaoPoligonalInputDTO
            {
                PontoPartida = partida,
                PontoChegada = chegada,
                AzimuteInicial = 0.0,
                NumeroEstacoesAngulares = 4,
                PossuiVisadaFechamentoExterna = false,
                Leituras = leituras,
                ReducoesReciprocas = reducoes,
                PoligonalBruta = new List<PontoCoordenada> { partida, p1, p2, p3, chegada },
                Tolerancias = ParametrosTolerancia.PoligonalPrincipalPP
            };

            var res = strategy.Compensar(input);

            res.AprovadoNorma.Should().BeTrue();
            // P1: Z = 100 + (0.06 - 0.06 * (100/600)) = 100.05
            res.PoligonalCompensada[1].Z.Should().BeApproximately(100.05, 1e-6);
            // P2: Z = 100.05 + (0 - 0.06 * (200/600)) = 100.03
            res.PoligonalCompensada[2].Z.Should().BeApproximately(100.03, 1e-6);
            // Chegada E1: fecha exatamente em 100.00
            res.PoligonalCompensada[4].Z.Should().BeApproximately(100.00, 1e-6);
        }
    }
}
