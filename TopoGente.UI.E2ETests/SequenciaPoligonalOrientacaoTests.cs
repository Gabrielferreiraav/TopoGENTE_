using TopoGente.Core.Entities;
using TopoGente.UI.ViewModels;
using Xunit;

namespace TopoGente.UI.E2ETests;

/// <summary>
/// D8/T13 na tela: a poligonal nasce sem orientação (Calcular bloqueado) e a origem do azimute chega ao domínio.
/// </summary>
public class SequenciaPoligonalOrientacaoTests
{
    [Fact]
    public void NovaPoligonal_NasceSemOrientacao_EBloqueiaOCalculo()
    {
        var vm = new SequenciaPoligonalViewModel();

        Assert.False(vm.OrientacaoInformada);
        Assert.Contains("não informada", vm.MensagemOrientacao);
        Assert.Equal("não informado", vm.AzimutePreview);
        Assert.Null(vm.ToEntity().Metadados.AzimutePartida);
        Assert.Equal(OrigemOrientacaoEnum.NaoInformada, vm.ToEntity().Metadados.OrigemOrientacao);
    }

    [Fact]
    public void AzimuteZeroDigitado_LiberaOCalculo_ComoInformadoPeloUsuario()
    {
        var vm = new SequenciaPoligonalViewModel { Azimute = "0" };

        Assert.True(vm.OrientacaoInformada);
        var meta = vm.ToEntity().Metadados;
        Assert.Equal(0.0, meta.AzimutePartida);
        Assert.Equal(OrigemOrientacaoEnum.AzimuteInformado, meta.OrigemOrientacao);
    }

    [Fact]
    public void AzimuteDaCaderneta_ChegaAoDominioComOrigemELinha()
    {
        var vm = new SequenciaPoligonalViewModel();

        vm.DefinirAzimuteDaCaderneta("344.341268", 3);

        Assert.True(vm.OrientacaoInformada);
        Assert.Equal("AZ da caderneta (linha 3)", vm.OrigemAzimuteTexto);
        var meta = vm.ToEntity().Metadados;
        Assert.Equal(OrigemOrientacaoEnum.AzimuteCaderneta, meta.OrigemOrientacao);
        Assert.Equal(3, meta.LinhaAzimuteCaderneta);
        Assert.Equal(344.5701889, meta.AzimutePartida!.Value, 6);
    }

    [Fact]
    public void AzimuteDaCaderneta_EditadoPeloUsuario_PassaAInformado()
    {
        var vm = new SequenciaPoligonalViewModel();
        vm.DefinirAzimuteDaCaderneta("344.341268", 3);

        vm.Azimute = "344.3500";

        Assert.Equal("informado pelo usuário", vm.OrigemAzimuteTexto);
        Assert.Equal(OrigemOrientacaoEnum.AzimuteInformado, vm.ToEntity().Metadados.OrigemOrientacao);
    }

    [Fact]
    public void CoordenadaDaRe_IgualAPartida_BloqueiaOCalculo()
    {
        var vm = new SequenciaPoligonalViewModel { UsarCoordenadaRe = true };
        vm.ReX = vm.PartidaX;
        vm.ReY = vm.PartidaY;

        Assert.False(vm.OrientacaoInformada);
        Assert.Contains("coincide", vm.MensagemOrientacao);
    }

    [Fact]
    public void CoordenadaDaRe_Distinta_LiberaOCalculo_EPreencheOAzimute()
    {
        var vm = new SequenciaPoligonalViewModel { UsarCoordenadaRe = true };
        vm.ReX = "1100,000";
        vm.ReY = "1000,000";

        Assert.True(vm.OrientacaoInformada);
        Assert.Equal(OrigemOrientacaoEnum.CoordenadaRe, vm.ToEntity().Metadados.OrigemOrientacao);
        Assert.StartsWith("90.0000", vm.Azimute);
    }

    [Fact]
    public void ModoAzimute_EditarPartida_NaoInventaAzimutePelaReZero()
    {
        var vm = new SequenciaPoligonalViewModel();

        vm.PartidaX = "2000,000"; // antes recalculava o azimute contra a ré (0,0), que nem é usada neste modo

        Assert.Equal(string.Empty, vm.Azimute);
        Assert.False(vm.OrientacaoInformada);
    }

    [Fact]
    public void LimparOrientacao_DescartaAzimuteDaCadernetaAnterior()
    {
        var vm = new SequenciaPoligonalViewModel();
        vm.DefinirAzimuteDaCaderneta("344.341268", 3);

        vm.LimparOrientacao();

        Assert.False(vm.OrientacaoInformada);
        Assert.Equal("não informado", vm.OrigemAzimuteTexto);
        Assert.Equal(OrigemOrientacaoEnum.NaoInformada, vm.ToEntity().Metadados.OrigemOrientacao);
    }
}
