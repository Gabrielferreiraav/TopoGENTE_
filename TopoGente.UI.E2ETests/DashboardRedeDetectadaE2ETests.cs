using System;
using System.IO;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using TopoGente.Core.Entities;
using TopoGente.Core.Services;
using TopoGente.UI.E2ETests.Builders;
using TopoGente.UI.ViewModels;
using Xunit;

namespace TopoGente.UI.E2ETests;

/// <summary>T5: a importação roda o detector (T4), mostra as poligonais e sugere a PP pela topologia.</summary>
public sealed class DashboardRedeDetectadaE2ETests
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

    private static async Task<(DashboardViewModel Vm, DashboardViewModelTestBuilder Builder)> Importar(string fbk)
    {
        var builder = new DashboardViewModelTestBuilder().ComCadernetaEmMemoria(fbk, File.ReadAllLines(ResolverReadme(fbk)));
        var vm = builder.Build();
        await ((AsyncRelayCommand)vm.ImportarCadernetaCommand).ExecuteAsync(null);
        return (vm, builder);
    }

    [Fact]
    public async Task CadernetaDeCampo_MostraPpEDuasPsBloqueadas_ESugereAPp()
    {
        var (vm, _) = await Importar("cadernetadecampo.FBK");

        Assert.Equal(new[] { "PP", "PS-1", "PS-2" }, vm.PoligonaisDetectadas.Select(p => p.Nome));
        Assert.Equal("M01 → M02 → M03 → M00 → M01", vm.PoligonaisDetectadas[0].Sequencia);
        Assert.StartsWith("Principal", vm.PoligonaisDetectadas[0].Situacao);
        Assert.Contains("séries repetidas em M01 (2), M02 (2)", vm.PoligonaisDetectadas[0].Detalhe);
        Assert.Equal("laço que volta a M00, sem o ângulo de fechamento; ré M03", vm.PoligonaisDetectadas[1].Detalhe);
        Assert.Equal("de M01 a M02, sem orientação na chegada; ré M00 (sai da 3ª ocupação de M01)", vm.PoligonaisDetectadas[2].Detalhe);
        Assert.All(vm.PoligonaisDetectadas.Skip(1), p => Assert.Equal("Secundária: bloqueada até a poligonal principal ser aprovada.", p.Situacao));
        Assert.Contains(vm.AvisosRedeDetectada, a => a.Contains("\"AUX3\""));
        Assert.True(vm.PossuiPoligonaisDetectadas);

        Assert.Equal(new[] { "M01", "M02", "M03", "M00", "M01" }, vm.Poligonais[0].Estacoes);
        Assert.Equal("M00", vm.Poligonais[0].NomeRe);
    }

    [Fact]
    public async Task CadernetaDeCampo_CalculaPpSemRuptura_EB00SaiComoIrradiacaoProvisoria()
    {
        var (vm, builder) = await Importar("cadernetadecampo.FBK");
        builder.MessageSpy.RespostaPadrao = null;
        await ((AsyncRelayCommand)vm.ProcessarCommand).ExecuteAsync(null);

        builder.MessageSpy.AssertSemErros();
        Assert.DoesNotContain(builder.MessageSpy.Avisos, a => a.Mensagem.Contains("Caderneta inconsistente"));
        // Antes do T5 eram 904 pontos: a vante M01 → B00 da PS-2 ("V") era tomada como lance de poligonal e B00
        // não saía. Agora B00 sai como irradiação provisória, como A00 (vante "AUX3"), até a PS-2 ser calculada.
        Assert.Equal(905, vm.TotalPontos);
        Assert.Equal(6.92, vm.RelatorioQaAtual!.ErroLinear * 1000.0, 2);
    }

    [Fact]
    public async Task T6_PpPendente_PsContinuamBloqueadas()
    {
        var (vm, builder) = await Importar("cadernetadecampo.FBK");
        builder.MessageSpy.RespostaPadrao = null; // decide depois: PP sem aprovação
        await ((AsyncRelayCommand)vm.ProcessarCommand).ExecuteAsync(null);

        Assert.Equal(EstadoPoligonalEnum.NaoAprovada, vm.CalculoRede.EstadoPrincipal);
        Assert.Equal("Principal: calculada, mas não aprovada — as secundárias continuam bloqueadas.", vm.PoligonaisDetectadas[0].Situacao);
        Assert.All(vm.PoligonaisDetectadas.Skip(1), p => Assert.False(p.Liberada));
    }

    [Fact]
    public async Task T6_PpAprovada_LiberaAsPs_ENovaCadernetaZeraOEstado()
    {
        var (vm, builder) = await Importar("cadernetadecampo.FBK");
        builder.MessageSpy.RespostaPadrao = true; // confirma as exclusões D9: PP aprovada
        await ((AsyncRelayCommand)vm.ProcessarCommand).ExecuteAsync(null);

        Assert.Equal(EstadoPoligonalEnum.Aprovada, vm.CalculoRede.EstadoPrincipal);
        Assert.NotNull(vm.CalculoRede.VersaoPrincipal);
        Assert.Equal("Principal: aprovada — é o apoio das secundárias.", vm.PoligonaisDetectadas[0].Situacao);
        Assert.All(vm.PoligonaisDetectadas.Skip(1), p =>
        {
            Assert.True(p.Liberada);
            Assert.StartsWith("Secundária: liberada (poligonal principal aprovada).", p.Situacao);
        });

        await ((AsyncRelayCommand)vm.ImportarCadernetaCommand).ExecuteAsync(null);
        Assert.Equal(EstadoPoligonalEnum.NaoCalculada, vm.CalculoRede.EstadoPrincipal);
        Assert.All(vm.PoligonaisDetectadas.Skip(1), p => Assert.False(p.Liberada));
    }

    [Theory]
    [InlineData("121377.FBK")]
    [InlineData("113503.FBK")]
    public async Task Regressao_E1P1P2E1_SoAPrincipal(string fbk)
    {
        var (vm, _) = await Importar(fbk);

        Assert.Equal("PP", Assert.Single(vm.PoligonaisDetectadas).Nome);
        Assert.Equal(new[] { "E1", "P1", "P2", "E1" }, vm.Poligonais[0].Estacoes);
        Assert.Empty(vm.AvisosRedeDetectada);
    }
}
