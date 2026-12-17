using System;
using System.IO;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using TopoGente.Core.Entities;
using TopoGente.Core.Domain;
using TopoGente.PresentationCore.Tolerances;
using TopoGente.UI.E2ETests.Builders;
using TopoGente.UI.ViewModels;
using Xunit;

namespace TopoGente.UI.E2ETests;

/// <summary>
/// T2b (D9): ao calcular a caderneta real (readme/cadernetadecampo.FBK), a 1ª ocupação de M01 discorda das demais em
/// M01→M02 e M00→M01. A tela pergunta cada exclusão (Sim = excluir, Não = manter, Cancelar = decidir depois).
/// </summary>
public sealed class DashboardExclusaoMedicaoE2ETests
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

    private static async Task<(DashboardViewModel Vm, DashboardViewModelTestBuilder Builder)> Calcular(bool? resposta)
    {
        var builder = new DashboardViewModelTestBuilder()
            .ComCadernetaEmMemoria("cadernetadecampo.FBK", File.ReadAllLines(ResolverReadme("cadernetadecampo.FBK")));
        builder.MessageSpy.RespostaPadrao = resposta;
        var vm = builder.Build();
        await ((AsyncRelayCommand)vm.ImportarCadernetaCommand).ExecuteAsync(null);
        vm.PresetToleranciaSelecionado = PresetToleranciaEnum.PoligonalPrincipalPP;
        await ((AsyncRelayCommand)vm.ProcessarCommand).ExecuteAsync(null);
        builder.MessageSpy.AssertSemErros();
        return (vm, builder);
    }

    [Fact]
    public async Task Cancelar_FicaPendenteSemAprovacao()
    {
        var (vm, builder) = await Calcular(resposta: null);

        Assert.Equal(4, builder.MessageSpy.Perguntas.Count);
        Assert.All(builder.MessageSpy.Perguntas, p => Assert.Equal("Medição discordante (D9)", p.Titulo));
        Assert.Contains("M01 ocupação 1 (linha 8)", builder.MessageSpy.Perguntas[0].Mensagem);
        Assert.Contains(builder.MessageSpy.Avisos, a => a.Titulo == "Exclusão pendente");
        Assert.Equal(EstadoMotor.PendenteConfirmacao, vm.EstadoAtualMotor);
        Assert.StartsWith("Pendente de confirmação", vm.TextoStatusBar);
    }

    [Fact]
    public async Task Pendente_RecalculoAutomaticoNaoRepeteAsPerguntas()
    {
        var (vm, builder) = await Calcular(resposta: null);
        builder.MessageSpy.Perguntas.Clear();

        int pendentesAntes = builder.MessageSpy.Avisos.Count(x => x.Titulo == "Exclusão pendente");

        // Trocar o modo de cálculo dispara o recálculo automático (ida e volta: duas rodadas).
        vm.ModoCalculo = ModoCalculoPoligonal.VerificacaoLinhaBase;
        await EsperarFimDoCalculo(vm);
        vm.ModoCalculo = ModoCalculoPoligonal.CompensacaoBowditch;
        var limite = DateTime.UtcNow.AddSeconds(30);
        while (builder.MessageSpy.Avisos.Count(x => x.Titulo == "Exclusão pendente") == pendentesAntes && DateTime.UtcNow < limite)
            await Task.Delay(50);
        await EsperarFimDoCalculo(vm);

        Assert.True(builder.MessageSpy.Avisos.Count(x => x.Titulo == "Exclusão pendente") > pendentesAntes, "o recálculo automático deveria ter rodado");
        Assert.Empty(builder.MessageSpy.Perguntas);
        Assert.Equal(EstadoMotor.PendenteConfirmacao, vm.EstadoAtualMotor);
    }

    private static async Task EsperarFimDoCalculo(DashboardViewModel vm)
    {
        await Task.Delay(100);
        var limite = DateTime.UtcNow.AddSeconds(30);
        while (vm.EstadoAtualMotor == EstadoMotor.Calculando && DateTime.UtcNow < limite) await Task.Delay(50);
    }

    [Fact]
    public async Task Sim_ConfirmaRecalculaEAprova()
    {
        var (vm, builder) = await Calcular(resposta: true);

        Assert.Equal(4, builder.MessageSpy.Perguntas.Count);
        Assert.DoesNotContain(builder.MessageSpy.Avisos, a => a.Titulo == "Exclusão pendente");
        Assert.Equal(EstadoMotor.Compensado, vm.EstadoAtualMotor);
        Assert.True(vm.RelatorioQaAtual!.AngularConforme);
    }

    [Fact]
    public async Task Nao_MantemAMedicaoESeguePelaMediaDeTodas()
    {
        var (_, builder) = await Calcular(resposta: false);

        Assert.Equal(4, builder.MessageSpy.Perguntas.Count);
        Assert.DoesNotContain(builder.MessageSpy.Avisos, a => a.Titulo == "Exclusão pendente");
    }
}
