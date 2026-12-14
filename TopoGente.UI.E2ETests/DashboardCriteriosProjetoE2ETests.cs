using System;
using System.IO;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using TopoGente.Core.Entities;
using TopoGente.UI.E2ETests.Builders;
using TopoGente.UI.ViewModels;
using Xunit;

namespace TopoGente.UI.E2ETests;

/// <summary>
/// Critérios do projeto (conferências e nome repetido) não são parâmetros da NBR: editá-los não troca a norma,
/// trocar a norma não os altera, e o limite de nome repetido é validado e refletido no laudo e no resumo do painel.
/// </summary>
public sealed class DashboardCriteriosProjetoE2ETests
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

    [Fact]
    public void EditarConferencias_NaoTrocaANormaParaPersonalizado()
    {
        var vm = new DashboardViewModelTestBuilder().Build();
        vm.PresetToleranciaSelecionado = PresetToleranciaEnum.PoligonalPrincipalPP;

        vm.ToleranciaCheckDeltaXY = 0.02;
        vm.ToleranciaCheckDeltaZ = 0.03;
        vm.LimiteNomeRepetidoMetros = 0.25;

        Assert.Equal(PresetToleranciaEnum.PoligonalPrincipalPP, vm.PresetToleranciaSelecionado);
        Assert.Equal(EdicaoNorma13133Enum.Nbr13133_2021, vm.EdicaoNormaSelecionada);
        Assert.Equal(0.25, vm.ToleranciasAtuais.LimiteNomeRepetidoMetros);
    }

    [Fact]
    public void TrocarNormaOuClasse_MantemOsCriteriosDoProjeto()
    {
        var vm = new DashboardViewModelTestBuilder().Build();
        vm.PresetToleranciaSelecionado = PresetToleranciaEnum.PoligonalPrincipalPP;
        vm.ToleranciaCheckDeltaXY = 0.005;
        vm.LimiteNomeRepetidoMetros = 0.20;

        vm.PresetToleranciaSelecionado = PresetToleranciaEnum.PoligonalSecundariaPS;
        vm.PresetToleranciaSelecionado = PresetToleranciaEnum.ClasseIIP;

        Assert.Equal(0.005, vm.ToleranciaCheckDeltaXY);
        Assert.Equal(0.20, vm.LimiteNomeRepetidoMetros);
    }

    [Fact]
    public void LimiteForaDaFaixa_EhRecusado_MantemOUltimoValidoEMostraOErro()
    {
        var vm = new DashboardViewModelTestBuilder().Build();
        vm.LimiteNomeRepetidoMetros = 0.15;

        vm.LimiteNomeRepetidoMetros = 0.0;
        Assert.Equal(0.15, vm.LimiteNomeRepetidoMetros);
        Assert.False(string.IsNullOrWhiteSpace(vm.ErroLimiteNomeRepetido));

        vm.LimiteNomeRepetidoMetros = 5.0;
        Assert.Equal(0.15, vm.LimiteNomeRepetidoMetros);

        vm.LimiteNomeRepetidoMetros = 0.05;
        Assert.Equal(0.05, vm.LimiteNomeRepetidoMetros);
        Assert.Null(vm.ErroLimiteNomeRepetido);
    }

    [Fact]
    public async Task Caderneta121377_ResumoELaudoSeguemOLimite()
    {
        var builder = new DashboardViewModelTestBuilder()
            .ComCadernetaEmMemoria("121377.FBK", File.ReadAllLines(ResolverReadme("121377.FBK")));
        var vm = builder.Build();

        await ((AsyncRelayCommand)vm.ImportarCadernetaCommand).ExecuteAsync(null);
        vm.PresetToleranciaSelecionado = PresetToleranciaEnum.PoligonalPrincipalPP;
        await ((AsyncRelayCommand)vm.ProcessarCommand).ExecuteAsync(null);
        builder.MessageSpy.AssertSemErros();

        Assert.Equal("Neste levantamento: 2 medido(s) de novo, 7 ponto(s) diferente(s) com o mesmo nome.", vm.ResumoNomesRepetidos);
        Assert.Equal(2, vm.RelatorioQaAtual!.Checks.Count(c => c.Tipo == TipoConferenciaQa.DuplaVisada));

        // 86 (4,9 cm) e 106 (4,5 cm) passam do limite de 4 cm: viram pontos diferentes.
        vm.LimiteNomeRepetidoMetros = 0.04;

        Assert.Equal("Neste levantamento: 0 medido(s) de novo, 9 ponto(s) diferente(s) com o mesmo nome.", vm.ResumoNomesRepetidos);
        Assert.Equal(0, vm.RelatorioQaAtual!.Checks.Count(c => c.Tipo == TipoConferenciaQa.DuplaVisada));
        Assert.Equal(0.04, vm.RelatorioQaAtual.LimiteNomeRepetidoMetros);
        Assert.Equal(PresetToleranciaEnum.PoligonalPrincipalPP, vm.PresetToleranciaSelecionado);
    }
}
