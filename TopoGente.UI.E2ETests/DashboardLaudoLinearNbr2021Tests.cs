using System;
using System.IO;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using TopoGente.Core.Entities;
using TopoGente.PresentationCore.Tolerances;
using TopoGente.PresentationCore.Units;
using TopoGente.UI.E2ETests.Builders;
using TopoGente.UI.ViewModels;
using Xunit;

namespace TopoGente.UI.E2ETests;

/// <summary>
/// Regressão ponta a ponta (ViewModel → exportação TXT) do fechamento linear na NBR 13133:2021,
/// com a caderneta real readme/121377.FBK e o perfil PP (1:12 000).
/// </summary>
public sealed class DashboardLaudoLinearNbr2021Tests
{
    private static string ResolverReadme(string nome)
    {
        var dir = AppDomain.CurrentDomain.BaseDirectory;
        foreach (var c in new[] { Path.Combine(dir, "..", "..", "..", "..", "readme", nome), Path.Combine(dir, "..", "..", "..", "readme", nome) })
        {
            var full = Path.GetFullPath(c);
            if (File.Exists(full)) return full;
        }
        throw new FileNotFoundException(nome);
    }

    private static async Task<(DashboardViewModel Vm, string Laudo)> ProcessarEExportar(string fbk)
    {
        string saida = Path.Combine(Path.GetTempPath(), $"laudo_{Path.GetFileNameWithoutExtension(fbk)}_{Guid.NewGuid():N}.txt");
        var builder = new DashboardViewModelTestBuilder()
            .ComCadernetaEmMemoria(fbk, File.ReadAllLines(ResolverReadme(fbk)))
            .ComArquivoSalvamento(saida);
        var vm = builder.Build();
        vm.UnidadeLinearSelecionada = UnidadeLinearEnum.Milimetros;
        vm.UnidadeAngularSelecionada = UnidadeAngularEnum.Segundos;

        Assert.Equal("[PENDENTE]", vm.ApresentacaoLinear.StatusTela);

        await ((AsyncRelayCommand)vm.ImportarCadernetaCommand).ExecuteAsync(null);
        vm.PresetToleranciaSelecionado = PresetToleranciaEnum.PoligonalPrincipalPP;
        await ((AsyncRelayCommand)vm.ProcessarCommand).ExecuteAsync(null);
        builder.MessageSpy.AssertSemErros();
        Assert.NotNull(vm.RelatorioQaAtual);

        vm.ExportarRelatorioQaCommand.Execute(null);
        builder.MessageSpy.AssertSemErros();
        try
        {
            return (vm, File.ReadAllText(saida));
        }
        finally
        {
            File.Delete(saida);
        }
    }

    [Fact]
    public async Task Caderneta121377_PP2021_TelaETxtConcordamComReprovacaoDoMotor()
    {
        var (vm, laudo) = await ProcessarEExportar("121377.FBK");
        var rel = vm.RelatorioQaAtual!;

        Assert.Equal(EdicaoNorma13133Enum.Nbr13133_2021, rel.EdicaoNorma);
        Assert.False(rel.AprovadoRelativo);

        // Tela
        Assert.Equal("Fechamento linear relativo", vm.ApresentacaoLinear.Rotulo);
        Assert.StartsWith("[DIAGNÓSTICO", vm.ApresentacaoLinear.StatusTela);
        Assert.Contains("REPROVADO", vm.ApresentacaoLinear.StatusTela);

        // TXT: sem status absoluto legado e sem "CONFORME" no bloco linear
        Assert.DoesNotContain("Erro Linear Absoluto", laudo);
        var blocoLinear = ExtrairBlocoLinear(laudo);
        Assert.DoesNotContain("CONFORME", blocoLinear);
        Assert.Contains("1:12 000", blocoLinear);
        Assert.Contains(vm.ApresentacaoLinear.ErroTexto, blocoLinear);
        Assert.Contains(vm.ApresentacaoLinear.LimiteTexto, blocoLinear);
        Assert.Contains("sem compensação", blocoLinear);
    }

    [Fact]
    public async Task Caderneta113503_PP2021_TelaETxtConcordamComAprovacaoLinear()
    {
        var (vm, laudo) = await ProcessarEExportar("113503.FBK");
        var rel = vm.RelatorioQaAtual!;

        Assert.True(rel.AprovadoRelativo);
        Assert.Equal("[OK]", vm.ApresentacaoLinear.StatusTela);

        var blocoLinear = ExtrairBlocoLinear(laudo);
        Assert.Contains("CONFORME", blocoLinear);
        Assert.Contains(vm.ApresentacaoLinear.ErroTexto, blocoLinear);
        Assert.Contains(vm.ApresentacaoLinear.LimiteTexto, blocoLinear);
        Assert.DoesNotContain("Erro Linear Absoluto", laudo);
    }

    private static string ExtrairBlocoLinear(string laudo)
    {
        var linhas = laudo.Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        int ini = linhas.FindIndex(l => l.Contains("- Fechamento linear relativo"));
        Assert.True(ini >= 0, "Bloco 'Fechamento linear relativo' ausente no TXT.\n" + laudo);
        int fim = linhas.FindIndex(ini + 1, l => l.StartsWith("  - "));
        return string.Join("\n", linhas.Skip(ini).Take((fim < 0 ? linhas.Count : fim) - ini));
    }
}
