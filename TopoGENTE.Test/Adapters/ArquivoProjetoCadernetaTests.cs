using System;
using System.IO;
using System.Linq;
using TopoGente.Core.Entities;
using TopoGente.Infrastructure.Adapters.Leitores;
using TopoGente.Infrastructure.Adapters.Storage;
using TopoGente.Test.Builders;
using Xunit;

namespace TopoGente.Test.Adapters;

/// <summary>
/// O projeto (.topogente) reaberto precisa trazer a caderneta inteira: antes, as visadas de cada estação eram gravadas
/// mas não lidas de volta (coleção somente leitura) e o papel de cada visada (ré, vante, irradiação) se perdia.
/// </summary>
public sealed class ArquivoProjetoCadernetaTests
{
    [Fact]
    public void Projeto_ReabertoTrazTodasAsVisadasComOPapelDeCada()
    {
        var estacoes = new LeitorFbk().Ler(CadernetasReais.Linhas("cadernetadecampo.FBK"));
        estacoes[0].Leituras.First().Tipo = TipoLeitura.Re; // o classificador define o papel ao processar
        var caminho = Path.Combine(Path.GetTempPath(), $"caderneta_{Guid.NewGuid():N}.topogente");
        try
        {
            var servico = new ArquivoProjetoService();
            servico.SalvarProjeto(new ProjetoTopo { Estacoes = estacoes }, caminho);
            var lido = servico.CarregarProjeto(caminho);

            Assert.Equal(estacoes.Count, lido.Estacoes.Count);
            var antes = estacoes.SelectMany(e => e.Leituras).ToList();
            var depois = lido.Estacoes.SelectMany(e => e.Leituras).ToList();
            Assert.True(antes.Count > 1000);
            Assert.Equal(antes.Count, depois.Count);
            Assert.Equal(
                antes.Select(l => (l.EstacaoOcupada, l.PontoVisado, l.Tipo, l.Purpose, l.OrdemArquivo, l.DistanciaInclinada)),
                depois.Select(l => (l.EstacaoOcupada, l.PontoVisado, l.Tipo, l.Purpose, l.OrdemArquivo, l.DistanciaInclinada)));
            Assert.Equal(TipoLeitura.Re, lido.Estacoes[0].Leituras.First().Tipo); // não volta como o padrão (irradiação)
            Assert.Contains(depois, l => !string.IsNullOrEmpty(l.Purpose));
        }
        finally
        {
            if (File.Exists(caminho)) File.Delete(caminho);
        }
    }

    [Fact]
    public void ProjetoAntigo_SemSequenciasNemDecisoes_AbreComListasVazias()
    {
        var caminho = Path.Combine(Path.GetTempPath(), $"antigo_{Guid.NewGuid():N}.topogente");
        try
        {
            File.WriteAllText(caminho, "{ \"Estacoes\": [ { \"Nome\": \"E1\", \"Leituras\": [ { \"PontoVisado\": \"P1\", \"OrdemArquivo\": 7 } ] } ] }");
            var lido = new ArquivoProjetoService().CarregarProjeto(caminho);

            Assert.Empty(lido.Sequencias);
            Assert.Empty(lido.DecisoesExclusao);
            var l = Assert.Single(Assert.Single(lido.Estacoes).Leituras);
            Assert.Equal(("P1", 7), (l.PontoVisado, l.OrdemArquivo));
        }
        finally
        {
            if (File.Exists(caminho)) File.Delete(caminho);
        }
    }
}
