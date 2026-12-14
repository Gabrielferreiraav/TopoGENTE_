using System;
using System.IO;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using TopoGente.Core.Entities;
using TopoGente.Core.Domain;
using TopoGente.UI.E2ETests.Builders;
using TopoGente.UI.E2ETests.Infrastructure;
using TopoGente.UI.ViewModels;
using Xunit;

namespace TopoGente.UI.E2ETests;

/// <summary>
/// Capítulo 5 do laudo exportado pela tela: o motivo do MDT não gerado chega ao arquivo (não só à janela de aviso),
/// e "Recalcular malha" segue a mesma regra do processamento (só poligonal compensada).
/// </summary>
public sealed class DashboardRelatorioMdtE2ETests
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

    private static string Exportar(DashboardViewModelTestBuilder builder, DashboardViewModel vm, string saida)
    {
        vm.ExportarRelatorioQaCommand.Execute(null);
        builder.MessageSpy.AssertSemErros();
        try { return File.ReadAllText(saida); }
        finally { File.Delete(saida); }
    }

    private static string Capitulo5(string laudo) => laudo[laudo.IndexOf("5. MODELO DO TERRENO", StringComparison.Ordinal)..];

    private static async Task<(DashboardViewModelTestBuilder, DashboardViewModel, string)> ProcessarFbk(string fbk)
    {
        string saida = Path.Combine(Path.GetTempPath(), $"rel_{Guid.NewGuid():N}.txt");
        var builder = new DashboardViewModelTestBuilder()
            .ComCadernetaEmMemoria(fbk, File.ReadAllLines(ResolverReadme(fbk)))
            .ComArquivoSalvamento(saida);
        var vm = builder.Build();
        await ((AsyncRelayCommand)vm.ImportarCadernetaCommand).ExecuteAsync(null);
        vm.PresetToleranciaSelecionado = PresetToleranciaEnum.PoligonalPrincipalPP;
        await ((AsyncRelayCommand)vm.ProcessarCommand).ExecuteAsync(null);
        builder.MessageSpy.AssertSemErros();
        return (builder, vm, saida);
    }

    [Fact]
    public async Task Caderneta121377_Reprovada_LaudoDizOMotivo_ERecalcularMalhaFicaBloqueado()
    {
        var (builder, vm, saida) = await ProcessarFbk("121377.FBK");

        Assert.Equal(EstadoMotor.ReprovadoNorma, vm.EstadoAtualMotor);
        Assert.False(vm.RecalcularMalhaCommand.CanExecute(null), "sem poligonal compensada não há MDT, nem pelo Recalcular malha");

        string cap5 = Capitulo5(Exportar(builder, vm, saida));
        Assert.Contains("MDT não gerado: a poligonal não foi compensada (erro de fechamento angular fora da tolerância).", cap5);
    }

    [Fact]
    public async Task Caderneta113503_Aprovada_LaudoDizQuantosPontosEntraramNoMdt()
    {
        var (builder, vm, saida) = await ProcessarFbk("113503.FBK");

        Assert.True(vm.TotalTriangulosMdt > 0);
        string cap5 = Capitulo5(Exportar(builder, vm, saida));
        Assert.Contains($"Pontos usados no MDT:                {vm.TotalVerticesMdt}", cap5);
        Assert.Contains("coincidente(s) com outro ponto (ex.: reocupação da partida)", cap5);
        Assert.Contains($"Triângulos do MDT:                   {vm.TotalTriangulosMdt}", cap5);
    }

    [Fact]
    public void FalhaDeRegraDoTerreno_ChegaAoLaudoExportado()
    {
        StaTestRunner.Executar(async () =>
        {
            // Irradiação "2" coincide com a estação P1: o triangulador recusa (regra de domínio).
            var linhas = DashboardViewModelTestBuilder.CadernetaQuadradoSinteticoFbk.ToList();
            linhas.Insert(linhas.IndexOf("AD VA 1 135.0000 20.0000 60.0000 \"POSTE\"") + 1,
                          "AD VA 2 180.0000 100.0000 90.0000 \"MARCO\"");
            string saida = Path.Combine(Path.GetTempPath(), $"rel_{Guid.NewGuid():N}.txt");
            var builder = new DashboardViewModelTestBuilder()
                .ComCadernetaEmMemoria("poligonal_coincidente.fbk", [.. linhas])
                .ComArquivoSalvamento(saida);
            var vm = builder.Build();
            await ((AsyncRelayCommand)vm.ImportarCadernetaCommand).ExecuteAsync(null);
            vm.PresetToleranciaSelecionado = PresetToleranciaEnum.ClasseIVP;
            await ((AsyncRelayCommand)vm.ProcessarCommand).ExecuteAsync(null);

            Assert.Equal(0, vm.TotalTriangulosMdt);
            string cap5 = Capitulo5(Exportar(builder, vm, saida));
            Assert.Contains("MDT não gerado:", cap5);
            Assert.Contains("abaixo da tolerância de coincidência", cap5);
            Assert.DoesNotContain("erro interno", cap5);
        });
    }

    [Fact]
    public void ErroInternoDoTriangulador_TelaMostraErro_ELaudoDizQueAPoligonalNaoFoiAfetada()
    {
        StaTestRunner.Executar(async () =>
        {
            string saida = Path.Combine(Path.GetTempPath(), $"rel_{Guid.NewGuid():N}.txt");
            var builder = new DashboardViewModelTestBuilder()
                .ComTriangulador(() => new TrianguladorQueFalha())
                .ComArquivoSalvamento(saida);
            var vm = builder.Build();
            await ((AsyncRelayCommand)vm.ImportarCadernetaCommand).ExecuteAsync(null);
            vm.PresetToleranciaSelecionado = PresetToleranciaEnum.ClasseIVP;
            await ((AsyncRelayCommand)vm.ProcessarCommand).ExecuteAsync(null);

            // A poligonal foi compensada; só o MDT falhou.
            Assert.Equal(EstadoMotor.Compensado, vm.EstadoAtualMotor);
            Assert.Equal(0, vm.TotalTriangulosMdt);
            var erro = Assert.Single(builder.MessageSpy.Erros, e => e.Titulo == "MDT não gerado");
            Assert.Contains(TrianguladorQueFalha.Mensagem, erro.Mensagem);
            builder.MessageSpy.Erros.Clear();

            vm.ExportarRelatorioQaCommand.Execute(null);
            string laudo = File.ReadAllText(saida);
            File.Delete(saida);

            Assert.Contains("RESULTADO: APROVADO", laudo);
            string cap5 = Capitulo5(laudo);
            Assert.Contains($"MDT não gerado: erro interno do programa ao triangular ({TrianguladorQueFalha.Mensagem}).", cap5);
            Assert.Contains("Os cálculos da poligonal acima não foram afetados", cap5);
        });
    }
}
