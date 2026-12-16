using TopoGente.Core.Entities;
using TopoGente.UI.ViewModels;
using Xunit;

namespace TopoGente.UI.E2ETests;

/// <summary>T14/D12 na tela: presets da Tabela 2, ficha técnica e perfil nominal quando não informado.</summary>
public class PerfilInstrumentoViewModelTests
{
    private static ParametrosTolerancia _tolerancias = ParametrosTolerancia.PoligonalPrincipalPP;
    private static PerfilInstrumentoViewModel Novo() => new(() => _tolerancias);

    [Fact]
    public void Novo_NaoInformado_MostraNominalDaClasseESalvaNulo()
    {
        _tolerancias = ParametrosTolerancia.PoligonalPrincipalPP;
        var vm = Novo();

        Assert.Equal(PerfilInstrumentoViewModel.IndiceNaoInformado, vm.PresetIndex);
        Assert.False(vm.CamposDoInstrumentoEditaveis);
        Assert.Equal("5", vm.DirecaoSegundos);
        Assert.Null(vm.PerfilInformado);
        Assert.Equal(2, vm.PerfilEfetivo.ClasseNbr2021);
        Assert.Contains("instrumento não informado", vm.Resumo);
    }

    [Fact]
    public void PresetClasse1_PreencheTabela2_EditarPassaAPersonalizado()
    {
        var vm = Novo();

        vm.PresetIndex = 1;
        Assert.Equal("2", vm.DirecaoSegundos);
        Assert.Equal("1", vm.LinearConstanteMm);
        Assert.Equal(OrigemPerfilInstrumentoEnum.NbrClasse1, vm.PerfilInformado!.Origem);

        vm.DirecaoSegundos = "1";

        Assert.Equal(PerfilInstrumentoViewModel.IndicePersonalizado, vm.PresetIndex);
        Assert.Equal(OrigemPerfilInstrumentoEnum.Personalizado, vm.PerfilInformado!.Origem);
        Assert.Equal(1.0, vm.PerfilInformado.DesvioDirecaoSegundos);
    }

    [Fact]
    public void Centragem_EditadaNaoMudaOPreset()
    {
        var vm = Novo();
        vm.PresetIndex = 2;

        vm.CentragemRefletorMm = "3,7";

        Assert.Equal(2, vm.PresetIndex);
        Assert.Equal(3.7, vm.PerfilInformado!.CentragemRefletorMm);
    }

    [Fact]
    public void ValorInvalido_MostraErroESalvaNulo()
    {
        var vm = Novo();
        vm.PresetIndex = PerfilInstrumentoViewModel.IndicePersonalizado;

        vm.DirecaoSegundos = "abc";

        Assert.False(vm.PerfilValido);
        Assert.Contains("Desvio-padrão da direção", vm.MensagemErro);
        Assert.Null(vm.PerfilInformado);
    }

    [Fact]
    public void Classe3EmPP_AvisaCompatibilidade()
    {
        _tolerancias = ParametrosTolerancia.PoligonalPrincipalPP;
        var vm = Novo();

        vm.PresetIndex = 3;

        Assert.NotNull(vm.AvisoCompatibilidade);
    }

    [Fact]
    public void Carregar_PerfilSalvo_RestauraSemMarcarProjetoModificado()
    {
        var vm = Novo();
        int alteracoes = 0;
        vm.PerfilAlterado += (_, _) => alteracoes++;
        var salvo = PerfilInstrumento.ClasseNbr(1, centragemRefletorMm: 3.7);

        vm.Carregar(salvo);

        Assert.Equal(1, vm.PresetIndex);
        Assert.Equal(salvo, vm.PerfilInformado);
        Assert.Equal(0, alteracoes);
    }

    [Fact]
    public void NaoInformado_ClasseDaPoligonalMuda_NominalAcompanha()
    {
        _tolerancias = ParametrosTolerancia.PoligonalPrincipalPP;
        var vm = Novo();

        _tolerancias = ParametrosTolerancia.PoligonalSecundariaPS;
        vm.NotificarToleranciasAlteradas();

        Assert.Equal("10", vm.DirecaoSegundos);
        Assert.Equal(3, vm.PerfilEfetivo.ClasseNbr2021);
        _tolerancias = ParametrosTolerancia.PoligonalPrincipalPP;
    }
}
