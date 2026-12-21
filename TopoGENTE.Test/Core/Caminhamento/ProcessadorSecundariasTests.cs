using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TopoGente.Core.Entities;
using TopoGente.Core.Services;
using TopoGente.Core.Strategies;
using TopoGente.Infrastructure.Adapters.Leitores;
using TopoGente.Infrastructure.Adapters.Storage;
using TopoGente.Test.Builders;
using Xunit;

namespace TopoGente.Test
{
    /// <summary>T10: PS pedidas recalculadas depois da PP; aceite gravado vale só para a mesma PP e o mesmo resultado.</summary>
    public class ProcessadorSecundariasTests
    {
        private static readonly AceiteResponsavelTecnico Aceite =
            new("Eng. Fulano de Tal", new DateTime(2026, 12, 17, 10, 30, 0), "Controles substitutos da partida dentro de 3σ.");

        private static (List<Estacao> Estacoes, RedePoligonal Rede) Caderneta()
        {
            var estacoes = new LeitorFbk().Ler(CadernetasReais.Linhas("cadernetadecampo.FBK"));
            return (estacoes, DetectorRedePoligonal.Detectar(estacoes));
        }

        private static ResultadoSecundarias Processar(List<PontoCoordenada> pp, IReadOnlyCollection<AceiteRegistrado> aceites, out CalculoRedePoligonal rede)
        {
            var (estacoes, deteccao) = Caderneta();
            rede = new CalculoRedePoligonal();
            rede.RegistrarCalculoPrincipal(pp, aprovada: true);
            return ProcessadorSecundarias.Processar(rede, deteccao, new[] { "PS-1", "PS-2" }, estacoes, pp, PerfilInstrumento.ClasseNbr(2),
                FinalidadeLevantamentoEnum.LevantamentoNbr13133, aceites);
        }

        [Fact]
        public void SemAceite_CalculaAsDuas_SemPontos()
        {
            var r = Processar(ReferenciaCivil3D.CoordenadasAjustadas("PRINCIPAL"), Array.Empty<AceiteRegistrado>(), out _);

            Assert.Equal(new[] { "PS-1", "PS-2" }, r.Calculadas.Select(c => c.Detectada.Nome));
            Assert.All(r.Calculadas, c => Assert.Equal(SituacaoConformidadePsEnum.PendenteAceiteRt, c.Conformidade.Situacao));
            Assert.Empty(r.Vertices);
            Assert.Empty(r.Irradiacoes);
        }

        [Fact]
        public void AceiteDaMesmaPpEResultado_Reaplicado_PontosEntram()
        {
            var pp = ReferenciaCivil3D.CoordenadasAjustadas("PRINCIPAL");
            var primeira = Processar(pp, Array.Empty<AceiteRegistrado>(), out var rede);
            var aceites = primeira.Calculadas
                .Select(c => new AceiteRegistrado(c.Detectada.Nome, Aceite, rede.VersaoPrincipal!, c.AssinaturaSecundaria)).ToList();

            var r = Processar(pp, aceites, out _);

            Assert.Empty(r.AceitesDescartados);
            Assert.All(r.Calculadas, c => Assert.Equal(SituacaoConformidadePsEnum.AceitaPeloRt, c.Conformidade.Situacao));
            Assert.Equal(new[] { "A00", "A01", "A02", "B00", "B01" }, r.Vertices.Select(v => v.Nome));
            Assert.All(r.Vertices, v => Assert.True(v.EhPontoPoligonal));
            Assert.Equal("Vértice da PS-1", r.Vertices[0].TipoDescricao);
            Assert.Equal(550, r.Irradiacoes.Count);
        }

        [Fact]
        public void PpMudou_AceiteDescartado()
        {
            var pp = ReferenciaCivil3D.CoordenadasAjustadas("PRINCIPAL");
            var primeira = Processar(pp, Array.Empty<AceiteRegistrado>(), out var rede);
            var aceites = primeira.Calculadas
                .Select(c => new AceiteRegistrado(c.Detectada.Nome, Aceite, rede.VersaoPrincipal!, c.AssinaturaSecundaria)).ToList();
            var outraPp = pp.Select(p => new PontoCoordenada { Nome = p.Nome, X = p.X + 0.005, Y = p.Y, Z = p.Z }).ToList();

            var r = Processar(outraPp, aceites, out _);

            Assert.Equal(new[] { "PS-1", "PS-2" }, r.AceitesDescartados);
            Assert.All(r.Calculadas, c => Assert.Equal(SituacaoConformidadePsEnum.PendenteAceiteRt, c.Conformidade.Situacao));
            Assert.Empty(r.Irradiacoes);
        }

        [Fact]
        public void PpNaoAprovada_NaoCalcula_EAvisa()
        {
            var (estacoes, deteccao) = Caderneta();
            var rede = new CalculoRedePoligonal();
            var pp = ReferenciaCivil3D.CoordenadasAjustadas("PRINCIPAL");
            rede.RegistrarCalculoPrincipal(pp, aprovada: false);

            var r = ProcessadorSecundarias.Processar(rede, deteccao, new[] { "PS-1" }, estacoes, pp, PerfilInstrumento.ClasseNbr(2),
                FinalidadeLevantamentoEnum.LevantamentoNbr13133, Array.Empty<AceiteRegistrado>());

            Assert.Empty(r.Calculadas);
            Assert.Contains("não está aprovada", Assert.Single(r.Avisos));
        }

        [Fact]
        public void ResultadoLevantamento_AplicarSecundarias_TrocaProvisorioEPodeRepetir()
        {
            var resultado = new ResultadoLevantamento
            {
                Poligonal = new[] { new PontoCoordenada { Nome = "M00", EhPontoPoligonal = true } },
                Irradiacoes = new[] { new PontoCoordenada { Nome = "A00" }, new PontoCoordenada { Nome = "1" } }
            };
            var vertice = new PontoCoordenada { Nome = "A00", EhPontoPoligonal = true, PoligonalOrigem = "PS-1" };
            var irr = new PontoCoordenada { Nome = "500", PoligonalOrigem = "PS-1" };

            resultado.AplicarSecundarias(new[] { vertice }, new[] { irr });
            resultado.AplicarSecundarias(new[] { vertice }, new[] { irr }); // reprocessar não duplica

            Assert.Equal(new[] { "1", "A00", "500" }, resultado.Irradiacoes.Select(p => p.Nome));
            Assert.Same(vertice, resultado.Irradiacoes[1]);
            Assert.Equal(4, resultado.TodosOsPontos.Count);
            Assert.Equal(2, resultado.IrradiacoesDaPrincipal.Count);
            Assert.Equal(new[] { "PS-1" }, resultado.SecundariasAplicadas);
        }

        [Fact]
        public void Memoria_ListaAsSecundariasAplicadas()
        {
            var resultado = new ResultadoLevantamento
            {
                Poligonal = new[] { new PontoCoordenada { Nome = "M00", EhPontoPoligonal = true } },
                Irradiacoes = new[] { new PontoCoordenada { Nome = "A00" } }
            };
            resultado.AplicarSecundarias(
                new[] { new PontoCoordenada { Nome = "A00", EhPontoPoligonal = true, PoligonalOrigem = "PS-1" } },
                new[] { new PontoCoordenada { Nome = "500", PoligonalOrigem = "PS-1" }, new PontoCoordenada { Nome = "501", PoligonalOrigem = "PS-1" } });
            var caminho = Path.Combine(Path.GetTempPath(), $"t10_mem_{Guid.NewGuid():N}.txt");
            try
            {
                new TopoGente.Infrastructure.Adapters.Exportadores.ExportarTxtService().ExportarMemoriaCalculo(resultado, caminho);
                var texto = File.ReadAllText(caminho);
                Assert.Contains("POLIGONAIS SECUNDARIAS (vertices e irradiacoes na lista de pontos; relatorio proprio de cada uma) :", texto);
                Assert.Contains("PS-1 : 1 vertices compensados, 2 irradiacoes", texto);
            }
            finally
            {
                if (File.Exists(caminho)) File.Delete(caminho);
            }
        }

        [Fact]
        public void Projeto_GravaEReleSecundariasEAceites()
        {
            var caminho = Path.Combine(Path.GetTempPath(), $"t10_{Guid.NewGuid():N}.topogente");
            try
            {
                var servico = new ArquivoProjetoService();
                servico.SalvarProjeto(new ProjetoTopo
                {
                    Finalidade = FinalidadeLevantamentoEnum.GeorreferenciamentoIncra,
                    SecundariasCalculadas = new() { "PS-1", "PS-2" },
                    AceitesSecundarias = new()
                    {
                        new AceiteSecundariaDto { Secundaria = "PS-1", NomeResponsavel = "Eng. Fulano", Data = new DateTime(2026, 12, 17, 10, 30, 0),
                            Justificativa = "Controles substitutos dentro de 3σ.", VersaoPrincipal = "ABC", AssinaturaSecundaria = "DEF" }
                    },
                    DecisoesExclusao = new()
                    {
                        new DecisaoExclusaoDto { Chave = "M01|M02|DistanciaHorizontal|8", Decisao = "Confirmada", Usuario = "gabri", Data = new DateTime(2026, 12, 21, 12, 49, 0) }
                    }
                }, caminho);

                var lido = servico.CarregarProjeto(caminho);

                Assert.Equal(FinalidadeLevantamentoEnum.GeorreferenciamentoIncra, lido.Finalidade);
                Assert.Equal(new[] { "PS-1", "PS-2" }, lido.SecundariasCalculadas);
                var a = Assert.Single(lido.AceitesSecundarias);
                Assert.Equal(("PS-1", "Eng. Fulano", "ABC", "DEF"), (a.Secundaria, a.NomeResponsavel, a.VersaoPrincipal, a.AssinaturaSecundaria));
                Assert.Equal(new DateTime(2026, 12, 17, 10, 30, 0), a.Data);
                var d = Assert.Single(lido.DecisoesExclusao);
                Assert.Equal(("M01|M02|DistanciaHorizontal|8", "Confirmada", "gabri"), (d.Chave, d.Decisao, d.Usuario));
                Assert.Equal(new DateTime(2026, 12, 21, 12, 49, 0), d.Data);
            }
            finally
            {
                if (File.Exists(caminho)) File.Delete(caminho);
            }
        }
    }
}
