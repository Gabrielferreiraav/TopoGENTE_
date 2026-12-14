using System;
using System.Collections.Generic;
using System.Linq;
using TopoGente.Core.Entities;
using TopoGente.Core.Entities.Pericia;
using TopoGente.Core.Services;
using TopoGente.Core.Strategies;
using Xunit;

namespace TopoGente.Test
{
    /// <summary>
    /// Fechamento altimétrico (NBR 13133:2021, 5.5.3 e Tabela 6) com regra única nas duas estratégias
    /// de poligonal e um único ponto de decisão de conformidade.
    ///
    /// Regra verificada: a altimetria é julgada à parte da planimetria (5.6.5). Se a planimetria passa e a
    /// altimetria reprova, X e Y são compensados por Bowditch e as cotas ficam brutas (5.6.4: só se ajusta
    /// o que atende à tolerância). Todos os oráculos foram calculados à mão, sem executar o código.
    /// </summary>
    public class FechamentoAltimetricoRegraUnicaTests
    {
        private const double Margem = 1e-6;

        // ── Ponto único de decisão ───────────────────────────────────────────

        // PP: Tz(1 km) = 120 mm·√1 = 0,120 m.
        [Theory]
        [InlineData(0.120, true)]
        [InlineData(-0.120, true)]
        [InlineData(0.119999, true)]
        [InlineData(0.120001, false)]
        [InlineData(-0.120001, false)]
        public void AvaliarConformidadeAltimetrica_PP1km_FronteiraExataEmTz(double erro, bool esperado)
        {
            Assert.Equal(esperado, ParametrosTolerancia.PoligonalPrincipalPP.AvaliarConformidadeAltimetrica(erro, 1000.0));
        }

        // PS: Tz(1 km) = 200 mm.
        [Fact]
        public void AvaliarConformidadeAltimetrica_PS1km_UsaDuzentosMilimetros()
        {
            var ps = ParametrosTolerancia.PoligonalSecundariaPS;
            Assert.True(ps.AvaliarConformidadeAltimetrica(0.200, 1000.0));
            Assert.False(ps.AvaliarConformidadeAltimetrica(0.2001, 1000.0));
        }

        // Antes, o QA aceitava até Tz + 0,1 mm e as estratégias só até Tz + 1e-12 m: 50 µm acima de Tz
        // dava "conforme" no relatório e "reprovado" na compensação. Agora os dois concordam.
        [Fact]
        public void QaCheckService_ErroCinquentaMicrometrosAcimaDeTz_ReprovaComoAEstrategia()
        {
            var tol = ParametrosTolerancia.PoligonalPrincipalPP;
            double erro = 0.120 + 50e-6;

            var relatorio = QaCheckService.Avaliar(0.0, 0.0, erro, 1000.0, 4, tol);

            Assert.False(relatorio.AltimetricoConforme);
            Assert.False(tol.AvaliarConformidadeAltimetrica(erro, 1000.0));
        }

        // ── Poligonal fechada ────────────────────────────────────────────────
        // Retângulo E1→P1→P2→P3→E1 de 600,05 m, com erro planimétrico (+0,02; +0,03) aprovado (1:16 642).
        // Tz = 0,120·√0,60005 = 0,092956 m.
        // O lance 1 tem hp = hi − dn1, criando dn1 e portanto fz = dn1 (os outros desníveis são nulos).

        [Fact]
        public void Fechada_AltimetriaReprovadaPlanimetriaAprovada_CompensaXYEMantemCotasBrutas()
        {
            const double dn1 = 0.10; // fz = +0,100 m > 0,092956 m
            var resultado = new CompensacaoFechadaStrategy().Compensar(CriarRetangulo(dn1));

            Assert.False(resultado.AprovadoNorma);
            Assert.Equal(dn1, resultado.ErroAltimetrico, Margem);
            Assert.Contains("cotas mantidas sem compensação", resultado.AlertaReprovacao);

            var ajuste = resultado.Memorial!.Ajustamento;
            Assert.True(ajuste.AngularAprovado);
            Assert.True(ajuste.LinearAprovado);
            Assert.False(ajuste.AltimetricoAprovado);
            Assert.Equal(TipoEstrategiaAjustamento.Bowditch, ajuste.Tipo);

            var p = resultado.PoligonalCompensada;
            // Planimetria compensada (mesmos oráculos de CompensacaoPoligonalFechadaPlanimetricaTests).
            Assert.Equal(100.016666277810, p[1].X, Margem);
            Assert.Equal(-0.005000583285, p[1].Y, Margem);
            Assert.Equal(0.0, p[4].X, Margem);
            Assert.Equal(0.0, p[4].Y, Margem);
            // Cotas brutas: Z0 + Σdn acumulado, sem rateio; a chegada mostra o próprio fz.
            Assert.All(p.Skip(1), v => Assert.Equal(100.0 + dn1, v.Z, Margem));
            Assert.All(ajuste.RateioVertices, r => Assert.Equal(0.0, r.CorrecaoZMilimetros, 1e-9));
        }

        [Fact]
        public void Fechada_AltimetriaAprovada_DistribuiFzProporcionalAoComprimento()
        {
            const double dn1 = 0.05; // fz = +0,050 m ≤ 0,092956 m
            var resultado = new CompensacaoFechadaStrategy().Compensar(CriarRetangulo(dn1));

            Assert.True(resultado.AprovadoNorma);
            var p = resultado.PoligonalCompensada;
            // Correção do lance 1 = −0,05·100,02/600,05 → Z(P1) = 100 + 0,05 − 0,008334305
            Assert.Equal(100.0 + dn1 - (dn1 * 100.02 / 600.05), p[1].Z, Margem);
            Assert.Equal(100.0, p[4].Z, Margem);
        }

        // ── Poligonal enquadrada ─────────────────────────────────────────────
        // Linha reta E0→E4 de 4 km, chegada em X = 4000,05 (erro planimétrico −0,05 m, 1:80 000, aprovado).
        // Tz = 0,120·√4 = 0,240 m.

        [Fact]
        public void Enquadrada_AltimetriaReprovadaPlanimetriaAprovada_CompensaXYEMantemCotasBrutas()
        {
            // Chegada declarada 0,35 m acima do transporte → fz = −0,35 m, |fz| > 0,24 m.
            var resultado = new CompensacaoEnquadradaStrategy().Compensar(CriarLinhaReta(zChegada: 100.35));

            Assert.False(resultado.AprovadoNorma);
            Assert.Equal(-0.35, resultado.ErroAltimetrico, Margem);
            Assert.Contains("cotas mantidas sem compensação", resultado.AlertaReprovacao);

            var ajuste = resultado.Memorial!.Ajustamento;
            Assert.True(ajuste.LinearAprovado);
            Assert.False(ajuste.AltimetricoAprovado);
            Assert.Equal(TipoEstrategiaAjustamento.PoligonalEnquadrada, ajuste.Tipo);

            var p = resultado.PoligonalCompensada;
            // Bowditch: cada lance de 1000 m recebe +0,0125 m em X; a chegada cai exatamente em 4000,05.
            Assert.Equal(1000.0125, p[1].X, Margem);
            Assert.Equal(4000.05, p[4].X, Margem);
            // Cotas brutas: desníveis nulos, então todas iguais à partida, sem rateio de fz.
            Assert.All(p, v => Assert.Equal(100.0, v.Z, Margem));
        }

        [Fact]
        public void Enquadrada_ComReducoesReciprocas_UsaMediaVanteReComoAFechada()
        {
            // As vantes dão desnível nulo, mas a média recíproca de cada lance é +0,075 m:
            // Σdn = 0,300 m, exatamente a diferença até a chegada → fz = 0.
            // Sem as recíprocas, fz seria −0,300 m e a poligonal seria reprovada (|fz| > 0,24 m).
            var entrada = CriarLinhaReta(zChegada: 100.30) with
            {
                ReducoesReciprocas = Enumerable.Repeat((1000.0, 0.075), 4).ToList()
            };

            var resultado = new CompensacaoEnquadradaStrategy().Compensar(entrada);

            Assert.Equal(0.0, resultado.ErroAltimetrico, Margem);
            Assert.True(resultado.AprovadoNorma);
            Assert.Equal(100.30, resultado.PoligonalCompensada[^1].Z, Margem);
        }

        // ── Avisos das condições da Tabela 6 / 5.5.3.1 ─────────────────────

        [Fact]
        public void Condicoes_PPComVisadasCurtasERecíprocas_SemAvisos()
        {
            var lances = new[] { Lance(100, true), Lance(120, true) };
            Assert.Empty(CondicoesNivelamentoTrigonometrico.Avaliar(lances, ParametrosTolerancia.PoligonalPrincipalPP));
        }

        [Fact]
        public void Condicoes_PPVisadaAcimaDe300m_AvisaLimiteDaClasse1()
        {
            var avisos = CondicoesNivelamentoTrigonometrico.Avaliar(new[] { Lance(350, true) }, ParametrosTolerancia.PoligonalPrincipalPP);

            var aviso = Assert.Single(avisos);
            Assert.Contains("Tabela 6", aviso);
            Assert.Contains("300 m", aviso);
            Assert.Contains("A→B (350 m)", aviso);
        }

        [Fact]
        public void Condicoes_PSVisadaDe250m_AvisaLimiteDe200mSemExigirReciproca()
        {
            var avisos = CondicoesNivelamentoTrigonometrico.Avaliar(new[] { Lance(250, true) }, ParametrosTolerancia.PoligonalSecundariaPS);

            var aviso = Assert.Single(avisos);
            Assert.Contains("200 m", aviso);
        }

        [Fact]
        public void Condicoes_PPVisadaLongaSemReciproca_AvisaCurvaturaEClasse()
        {
            var avisos = CondicoesNivelamentoTrigonometrico.Avaliar(
                new[] { Lance(150, false), Lance(80, true) },
                ParametrosTolerancia.PoligonalPrincipalPP);

            Assert.Equal(2, avisos.Count);
            Assert.Contains(avisos, a => a.Contains("5.5.3.1") && a.Contains("A→B (150 m)"));
            Assert.Contains(avisos, a => a.Contains("1 de 2 lance(s) sem recíproca") && a.Contains("200 mm√K"));
        }

        [Fact]
        public void Condicoes_PSVisadaCurtaSemReciproca_NaoAvisa()
        {
            // Classe 2 não exige ré e vante, e 100 m está abaixo dos 125 m do item 5.5.3.1.
            Assert.Empty(CondicoesNivelamentoTrigonometrico.Avaliar(new[] { Lance(100, false) }, ParametrosTolerancia.PoligonalSecundariaPS));
        }

        [Fact]
        public void Condicoes_Edicao1994_NaoAplicaTabela6De2021()
        {
            Assert.Empty(CondicoesNivelamentoTrigonometrico.Avaliar(new[] { Lance(500, false) }, ParametrosTolerancia.ClasseIIP));
        }

        // ── Montagem ─────────────────────────────────────────────────────────

        private static CondicoesNivelamentoTrigonometrico.Lance Lance(double distancia, bool reciproca)
            => new("A", "B", distancia, reciproca);

        private static CompensacaoPoligonalInputDTO CriarRetangulo(double dn1)
        {
            const double z0 = 100.0;
            double z = z0 + dn1; // cota bruta depois do lance 1 (os demais têm desnível nulo)
            var e1 = new PontoCoordenada { Nome = "E1", X = 0.0, Y = 0.0, Z = z0, EhPontoPoligonal = true, AzimuteChegada = 0.0 };
            var p1 = new PontoCoordenada { Nome = "P1", X = 100.02, Y = 0.0, Z = z, EhPontoPoligonal = true, AzimuteChegada = 90.0 };
            var p2 = new PontoCoordenada { Nome = "P2", X = 100.02, Y = 200.03, Z = z, EhPontoPoligonal = true, AzimuteChegada = 0.0 };
            var p3 = new PontoCoordenada { Nome = "P3", X = 0.02, Y = 200.03, Z = z, EhPontoPoligonal = true, AzimuteChegada = 270.0 };
            var e1Chegada = new PontoCoordenada { Nome = "E1", X = 0.02, Y = 0.03, Z = z, EhPontoPoligonal = true, AzimuteChegada = 180.0 };

            var leituras = new List<LeituraEstacaoTotal>
            {
                Vante("E1", "P1", 100.02, alturaPrisma: 1.50 - dn1),
                Vante("P1", "P2", 200.03),
                Vante("P2", "P3", 100.00),
                Vante("P3", "E1", 200.00)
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

        private static CompensacaoPoligonalInputDTO CriarLinhaReta(double zChegada)
        {
            var partida = new PontoCoordenada { X = 0, Y = 0, Z = 100.0, Nome = "E0", AzimuteChegada = 90.0 };
            var bruta = new List<PontoCoordenada> { partida };
            var leituras = new List<LeituraEstacaoTotal>();
            for (int i = 1; i <= 4; i++)
            {
                bruta.Add(new PontoCoordenada { X = 1000.0 * i, Y = 0, Z = 100.0, Nome = $"E{i}", AzimuteChegada = 90.0 });
                leituras.Add(new LeituraEstacaoTotal
                {
                    EstacaoOcupada = $"E{i - 1}",
                    PontoVisado = $"E{i}",
                    DistanciaInclinada = 1000.0,
                    AnguloVertical = 90.0,
                    AnguloHorizontal = 180.0
                });
            }

            return new CompensacaoPoligonalInputDTO
            {
                PontoPartida = partida,
                PontoChegada = new PontoCoordenada { X = 4000.05, Y = 0, Z = zChegada, Nome = "E4" },
                AzimuteInicial = 270.0,
                AzimuteChegada = 90.0,
                AnguloFechamento = 180.0,
                Leituras = leituras,
                PoligonalBruta = bruta,
                Tolerancias = ParametrosTolerancia.PoligonalPrincipalPP
            };
        }

        private static LeituraEstacaoTotal Vante(string estacao, string visado, double distancia, double alturaPrisma = 1.50) => new()
        {
            EstacaoOcupada = estacao,
            PontoVisado = visado,
            AnguloHorizontal = 90.0,
            AnguloVertical = 90.0,
            DistanciaInclinada = distancia,
            AlturaInstrumento = 1.50,
            AlturaPrisma = alturaPrisma,
            Tipo = TipoLeitura.Poligonal,
            Purpose = "vante"
        };
    }
}
