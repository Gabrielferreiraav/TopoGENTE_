using System;
using System.IO;
using TopoGente.Core.Entities;
using TopoGente.Infrastructure.Adapters.Storage;
using Xunit;

namespace TopoGente.Test
{
    /// <summary>T14/D12: o perfil do instrumento é salvo no projeto (.topogente) e volta igual ao abrir.</summary>
    public class PerfilInstrumentoProjetoTests
    {
        private static ProjetoTopo SalvarEAbrir(ProjetoTopo projeto)
        {
            string caminho = Path.Combine(Path.GetTempPath(), $"perfil_{Guid.NewGuid():N}.topogente");
            try
            {
                var servico = new ArquivoProjetoService();
                servico.SalvarProjeto(projeto, caminho);
                return servico.CarregarProjeto(caminho);
            }
            finally
            {
                File.Delete(caminho);
            }
        }

        [Fact]
        public void PerfilPersonalizado_SobreviveAoSalvarEAbrir()
        {
            var perfil = new PerfilInstrumento
            {
                Origem = OrigemPerfilInstrumentoEnum.Personalizado,
                NomeInstrumento = "Estação 1\" ficha técnica",
                DesvioDirecaoSegundos = 1.0,
                LinearConstanteMm = 1.5,
                LinearPpm = 2.0,
                CompensadorSegundos = 0.5,
                CentragemInstrumentoMm = 1.5,
                CentragemRefletorMm = 3.7
            };

            var aberto = SalvarEAbrir(new ProjetoTopo { PerfilInstrumento = perfil });

            Assert.Equal(perfil, aberto.PerfilInstrumento);
        }

        [Fact]
        public void ProjetoAntigoSemPerfil_AbreComoNaoInformado()
        {
            var aberto = SalvarEAbrir(new ProjetoTopo());

            Assert.Null(aberto.PerfilInstrumento);
        }
    }
}
