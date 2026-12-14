using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FluentAssertions;
using TopoGente.Core.Entities;
using TopoGente.Core.Interfaces;
using TopoGente.Core.Services;
using TopoGente.Core.Strategies;
using TopoGente.Core.Utilities;
using TopoGente.Infrastructure.Adapters.Leitores;
using Xunit;

namespace TopoGente.Test
{
    /// <summary>
    /// A ré externa da estação de partida é orientada pelo mesmo azimute que orienta a poligonal
    /// (informado pelo usuário ou calculado pela coordenada da ré, conforme o modo escolhido).
    /// Se a irradiação usasse outra fonte (ex.: a NEZ da ré na caderneta com o modo "azimute informado"),
    /// as irradiações da partida ficariam giradas em relação à poligonal.
    /// </summary>
    public class OrientacaoIrradiacaoEstacaoPartidaTests
    {
        private const double Tol = 1e-6;

        private static LeituraEstacaoTotal Leitura(string est, string visado, TipoLeitura tipo, double ah, double dist = 100.0) => new()
        {
            EstacaoOcupada = est,
            PontoVisado = visado,
            Tipo = tipo,
            AnguloHorizontal = ah,
            AnguloVertical = 90.0,
            DistanciaInclinada = dist,
            AlturaInstrumento = 1.5,
            AlturaPrisma = 1.5
        };

        private static Estacao Estacao(string nome, params LeituraEstacaoTotal[] leituras)
        {
            var e = new Estacao { Nome = nome };
            foreach (var l in leituras) e.AdicionarVisada(l);
            return e;
        }

        [Fact]
        public void RéExternaDaPartida_ComNezDivergente_UsaOAzimuteDePartidaENaoACoordenada()
        {
            // REF está a norte de E1 pelas coordenadas (azimute 0°), mas a poligonal foi orientada com 10°.
            var poligonal = new List<PontoCoordenada>
            {
                new() { Nome = "E1", X = 1000, Y = 1000, Z = 100, EhPontoPoligonal = true },
                new() { Nome = "P1", X = 1100, Y = 1000, Z = 100, EhPontoPoligonal = true }
            };
            var conhecidos = new Dictionary<string, PontoCoordenada>(StringComparer.OrdinalIgnoreCase)
            {
                ["REF"] = new() { Nome = "REF", X = 1000, Y = 1100, Z = 100 }
            };
            var visitor = new CalculoIrradiacaoVisitor(poligonal, conhecidos, azimuteInicial: 10.0);

            Estacao("E1",
                Leitura("E1", "REF", TipoLeitura.Re, 0.0),
                Leitura("E1", "IRR", TipoLeitura.Irradiacao, 90.0, 50.0)).Accept(visitor);

            var p = visitor.IrradiacoesCalculadas.Single();
            double az = GeometriaTopograficaHelper.CalcularAzimutePorCoordenadas(1000, 1000, p.X, p.Y);
            az.Should().BeApproximately(100.0, Tol, "azimute da ré (10°) + ângulo lido (90° − 0°)");
        }

        [Fact]
        public void RéDaPartidaQueEVerticeDaPoligonal_ContinuaOrientadaPelasCoordenadas()
        {
            // Reocupação de E1 no fechamento, com ré em P2 (vértice compensado): orientação pela coordenada de P2.
            var poligonal = new List<PontoCoordenada>
            {
                new() { Nome = "E1", X = 1000, Y = 1000, Z = 100, EhPontoPoligonal = true },
                new() { Nome = "P1", X = 1100, Y = 1000, Z = 100, EhPontoPoligonal = true },
                new() { Nome = "P2", X = 1000, Y = 1100, Z = 100, EhPontoPoligonal = true }
            };
            var visitor = new CalculoIrradiacaoVisitor(poligonal, null, azimuteInicial: 10.0);

            Estacao("E1",
                Leitura("E1", "P2", TipoLeitura.Re, 0.0),
                Leitura("E1", "IRR", TipoLeitura.Irradiacao, 90.0, 50.0)).Accept(visitor);

            var p = visitor.IrradiacoesCalculadas.Single();
            double az = GeometriaTopograficaHelper.CalcularAzimutePorCoordenadas(1000, 1000, p.X, p.Y);
            az.Should().BeApproximately(90.0, Tol, "azimute E1→P2 pelas coordenadas (0°) + 90°");
        }

        /// <summary>
        /// Invariância: no modo "azimute informado", somar α ao azimute de partida gira o levantamento
        /// inteiro, rigidamente, α graus em torno da estação de partida — poligonal e todas as irradiações.
        /// </summary>
        [Theory]
        [InlineData("113503.FBK")]
        [InlineData("121377.FBK")]
        public void AzimuteInformado_GirarAPartidaGiraTodosOsPontosRigidamente(string arquivo)
        {
            const double alfa = 1.0;
            var a = Processar(arquivo, 340.0);
            var b = Processar(arquivo, 340.0 + alfa);

            var e1 = a.Poligonal[0];
            a.TodosOsPontos.Count.Should().Be(b.TodosOsPontos.Count);

            for (int i = 0; i < a.TodosOsPontos.Count; i++)
            {
                var pa = a.TodosOsPontos[i];
                var pb = b.TodosOsPontos[i];
                double da = Math.Sqrt(Math.Pow(pa.X - e1.X, 2) + Math.Pow(pa.Y - e1.Y, 2));
                if (da < 0.01) continue;

                double db = Math.Sqrt(Math.Pow(pb.X - e1.X, 2) + Math.Pow(pb.Y - e1.Y, 2));
                db.Should().BeApproximately(da, 1e-6, $"distância de '{pa.Nome}' (índice {i}) à partida");

                double giro = GeometriaTopograficaHelper.Normalizar360(
                    GeometriaTopograficaHelper.CalcularAzimutePorCoordenadas(e1.X, e1.Y, pb.X, pb.Y) -
                    GeometriaTopograficaHelper.CalcularAzimutePorCoordenadas(e1.X, e1.Y, pa.X, pa.Y));
                giro.Should().BeApproximately(alfa, 1e-7, $"'{pa.Nome}' (índice {i}) deve girar com a poligonal");
                pb.Z.Should().BeApproximately(pa.Z, 1e-9);
            }
        }

        private static ResultadoLevantamento Processar(string arquivo, double azimutePartida)
        {
            var caderneta = new LeituraArquivoFactory().ProcessarArquivoComResultado(
                FormatoArquivoEntrada.Fbk, File.ReadAllLines(ResolverCaderneta(arquivo)));
            var organizador = new OrganizarCaminhamento();
            var estacoes = organizador.UnificarEstacoes(caderneta.Estacoes);
            var conhecidos = new Dictionary<string, PontoCoordenada>(caderneta.PontosConhecidosGlobais, StringComparer.OrdinalIgnoreCase);
            var p = conhecidos["E1"];
            var r = conhecidos["E4"];
            var metadados = new MetadadosCenario
            {
                TipoCenario = TipoCenarioPoligonal.Fechada,
                PartidaX = p.X, PartidaY = p.Y, PartidaZ = p.Z,
                AzimutePartida = azimutePartida,
                NomeRe = "E4",
                UsarCoordenadaRe = false,
                ReX = r.X, ReY = r.Y, ReZ = r.Z,
                SequenciaEstacoesSelecionadas = new List<string> { "E1", "P1", "P2", "E1" },
                Tolerancias = ParametrosTolerancia.PoligonalPrincipalPP,
                SentinelasDescartadas = caderneta.SentinelasDescartadas
            };
            return new LevantamentoProcessor(new ClassificadorGrafo(), new CompensacaoStrategyFactory(), organizador)
                .Processar(new List<SequenciaPoligonal> { new() { Nome = "Principal", EhPrincipal = true, Metadados = metadados } }, estacoes, conhecidos);
        }

        private static string ResolverCaderneta(string arquivo)
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                var candidato = Path.Combine(dir.FullName, "readme", arquivo);
                if (File.Exists(candidato)) return candidato;
                dir = dir.Parent;
            }
            throw new FileNotFoundException(arquivo);
        }
    }
}
