using System;
using System.Collections.Generic;
using System.Linq;
using TopoGente.Core.Entities;
using TopoGente.Core.Services;
using TopoGente.Core.Strategies;
using TopoGente.PresentationCore.Relatorio;
using Xunit;

namespace TopoGente.Test
{
    /// <summary>
    /// D8/T13: a poligonal só é calculada com orientação da partida atribuída (AZ da caderneta, coordenada da ré
    /// ou azimute digitado). "Nada informado" era calculado como 0° sem aviso; agora o motor recusa.
    /// </summary>
    public class OrientacaoPartidaObrigatoriaTests
    {
        private static readonly List<string> Sequencia = new() { "E1", "P1", "P2", "E1" };

        private static List<Estacao> TrianguloFechado()
        {
            static Estacao Est(string nome, string vante)
            {
                var estacao = new Estacao { Nome = nome, AlturaInstrumento = 1.5 };
                estacao.AdicionarVisada(new LeituraEstacaoTotal
                {
                    EstacaoOcupada = nome, PontoVisado = vante, AnguloHorizontal = 60.0, AnguloVertical = 90.0,
                    DistanciaInclinada = 100.0, AlturaInstrumento = 1.5, AlturaPrisma = 1.5,
                    Tipo = TipoLeitura.Poligonal, Purpose = "vante"
                });
                return estacao;
            }
            return new List<Estacao> { Est("E1", "P1"), Est("P1", "P2"), Est("P2", "E1") };
        }

        private static MetadadosCenario Metadados(Action<MetadadosCenario>? ajuste = null)
        {
            var m = new MetadadosCenario
            {
                TipoCenario = TipoCenarioPoligonal.Fechada,
                PartidaX = 1000.0, PartidaY = 5000.0, PartidaZ = 100.0,
                SequenciaEstacoesSelecionadas = new List<string>(Sequencia)
            };
            ajuste?.Invoke(m);
            return m;
        }

        private static ResultadoLevantamento Processar(MetadadosCenario m) =>
            new LevantamentoProcessor(new ClassificadorGrafo(), new CompensacaoStrategyFactory()).Processar(
                new List<SequenciaPoligonal> { new() { EhPrincipal = true, Estacoes = new List<string>(Sequencia), Metadados = m } },
                TrianguloFechado(),
                new Dictionary<string, PontoCoordenada>(StringComparer.OrdinalIgnoreCase));

        [Fact]
        public void Processar_SemAzimuteESemCoordenadaDaRe_RecusaOCalculo()
        {
            var ex = Assert.Throws<DadosInsuficientesException>(() => Processar(Metadados()));

            Assert.Contains("Orientação da partida não informada", ex.Message);
        }

        [Fact]
        public void Processar_AzimuteZeroDigitado_CalculaComoSistemaLocalInformado()
        {
            var resultado = Processar(Metadados(m => m.AzimutePartida = 0.0));

            Assert.NotNull(resultado.OrientacaoPartida);
            Assert.Equal(OrigemOrientacaoEnum.AzimuteInformado, resultado.OrientacaoPartida!.Origem);
            Assert.Equal(0.0, resultado.OrientacaoPartida.AzimuteGraus, 12);
        }

        [Fact]
        public void Processar_AzimuteDaCaderneta_ResultadoRegistraOrigemELinha()
        {
            var resultado = Processar(Metadados(m =>
            {
                m.AzimutePartida = 344.5701889;
                m.AzimutePartidaDaCaderneta = true;
                m.LinhaAzimuteCaderneta = 3;
                m.NomeRe = "M00";
            }));

            var o = resultado.OrientacaoPartida!;
            Assert.Equal(OrigemOrientacaoEnum.AzimuteCaderneta, o.Origem);
            Assert.Equal(344.5701889, o.AzimuteGraus, 7);
            Assert.Equal(3, o.LinhaCaderneta);
            Assert.Equal("M00", o.NomeRe);
        }

        [Fact]
        public void Processar_ReCoincidenteComAPartida_RecusaOCalculo()
        {
            var ex = Assert.Throws<DadosInsuficientesException>(() => Processar(Metadados(m =>
            {
                m.UsarCoordenadaRe = true;
                m.ReX = m.PartidaX;
                m.ReY = m.PartidaY;
                m.NomeRe = "REF";
            })));

            Assert.Contains("coincide com a partida", ex.Message);
        }

        [Fact]
        public void ResolverOrientacao_PorCoordenadaDaRe_UsaOAzimutePartidaRe()
        {
            var m = Metadados(x => { x.UsarCoordenadaRe = true; x.ReX = 1100.0; x.ReY = 5000.0; x.NomeRe = "R"; });

            var o = m.ResolverOrientacaoPartida();

            Assert.Equal(OrigemOrientacaoEnum.CoordenadaRe, o.Origem);
            Assert.Equal(90.0, o.AzimuteGraus, 9);
            Assert.Equal(OrigemOrientacaoEnum.CoordenadaRe, m.OrigemOrientacao);
        }

        [Theory]
        [InlineData(360.0, 0.0)]
        [InlineData(-10.0, 350.0)]
        [InlineData(725.5, 5.5)]
        public void ResolverOrientacao_AzimuteForaDeZeroA360_ENormalizado(double informado, double esperado)
        {
            var o = Metadados(m => m.AzimutePartida = informado).ResolverOrientacaoPartida();

            Assert.Equal(esperado, o.AzimuteGraus, 9);
        }

        [Fact]
        public void OrigemOrientacao_SemNadaInformado_ENaoInformada()
        {
            Assert.Equal(OrigemOrientacaoEnum.NaoInformada, Metadados().OrigemOrientacao);
        }

        [Fact]
        public void GerarEsbocoBruto_SemOrientacao_DevolveEsbocoVazioComAlerta()
        {
            var processor = new LevantamentoProcessor(new ClassificadorGrafo(), new CompensacaoStrategyFactory());

            var esboco = processor.GerarEsbocoBruto(
                new List<SequenciaPoligonal> { new() { EhPrincipal = true, Estacoes = new List<string>(Sequencia), Metadados = Metadados() } },
                TrianguloFechado());

            Assert.Empty(esboco.PoligonalBruta);
            Assert.Contains(esboco.Alertas, a => a.Contains("Orientação da partida não informada"));
        }

        // ---------------------------------------------------------------- A3: AZ × coordenada da ré

        [Fact]
        public void ConferenciaOrientacao_AzDentroDaTolerancia_NaoAvisa()
        {
            var az = new AzimuteConhecido("E1", "R", 90.0 + 20.0 / 3600.0, 3); // 20" de diferença

            string? aviso = ConferenciaOrientacao.CompararAzimuteComCoordenadas(az, 1000, 5000, 1100, 5000, 25.0);

            Assert.Null(aviso);
        }

        [Fact]
        public void ConferenciaOrientacao_AzForaDaTolerancia_AvisaComADiferenca()
        {
            var az = new AzimuteConhecido("M01", "M00", 90.0 + 47.5 / 3600.0, 3);

            string? aviso = ConferenciaOrientacao.CompararAzimuteComCoordenadas(az, 1000, 5000, 1100, 5000, 25.0);

            Assert.NotNull(aviso);
            Assert.Contains("47.5\"", aviso);
            Assert.Contains("linha 3", aviso);
        }

        [Fact]
        public void ConferenciaOrientacao_DiferencaAtravessandoONorte_UsaOMenorArco()
        {
            // Coordenadas dão ~0° (norte); AZ de 359°59'50" está a 10", e não a 359°59'50".
            var az = new AzimuteConhecido("E1", "R", 360.0 - 10.0 / 3600.0, 1);

            Assert.Null(ConferenciaOrientacao.CompararAzimuteComCoordenadas(az, 1000, 5000, 1000, 5100, 25.0));
        }

        // ---------------------------------------------------------------- memória de cálculo (TXT)

        [Fact]
        public void MemoriaCalculo_RegistraAzimuteEOrigemDaOrientacao()
        {
            string caminho = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"memoria_orientacao_{Guid.NewGuid():N}.txt");
            try
            {
                new TopoGente.Infrastructure.Adapters.Exportadores.ExportarTxtService().ExportarMemoriaCalculo(
                    new ResultadoLevantamento
                    {
                        OrientacaoPartida = new OrientacaoPartida(OrigemOrientacaoEnum.AzimuteInformado, 344.5701889, "M00", null)
                    },
                    caminho);

                Assert.Contains(
                    "Orientacao da Partida : Az(partida -> M00) = 344.570189º (informado pelo usuario)",
                    System.IO.File.ReadAllText(caminho));
            }
            finally
            {
                System.IO.File.Delete(caminho);
            }
        }

        // ---------------------------------------------------------------- relatório

        [Fact]
        public void Relatorio_TextoOrientacao_DizAOrigemDeCadaCaso()
        {
            string caderneta = FormatadorRelatorioPoligonal.TextoOrientacao(
                new OrientacaoPartida(OrigemOrientacaoEnum.AzimuteCaderneta, 344.5701889, "M00", 3));
            Assert.StartsWith("Orientação da partida: azimute até 'M00' = 344°34'12", caderneta);
            Assert.EndsWith("(comando AZ da caderneta, linha 3)", caderneta);

            Assert.Contains("calculado pelas coordenadas da partida e da ré",
                FormatadorRelatorioPoligonal.TextoOrientacao(new OrientacaoPartida(OrigemOrientacaoEnum.CoordenadaRe, 90.0, "E4", null)));

            Assert.Contains("informado pelo usuário: sistema local",
                FormatadorRelatorioPoligonal.TextoOrientacao(new OrientacaoPartida(OrigemOrientacaoEnum.AzimuteInformado, 0.0, null, null)));

            Assert.EndsWith("(informado pelo usuário)",
                FormatadorRelatorioPoligonal.TextoOrientacao(new OrientacaoPartida(OrigemOrientacaoEnum.AzimuteInformado, 12.5, "R", null)));
        }
    }
}
