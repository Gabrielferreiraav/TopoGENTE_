using System.Windows.Media;
using TopoGente.UI.E2ETests.Builders;
using TopoGente.UI.ViewModels;
using Xunit;

namespace TopoGente.UI.E2ETests;

/// <summary>
/// O desenho passa inteiro pela câmera (metros → pixels): as poligonais têm espessura fixa em pixels para não
/// sumirem entre os pontos com o levantamento inteiro na tela, nem engordarem com zoom.
/// </summary>
public sealed class EspessuraTracoPoligonalTests
{
    [Fact]
    public void Espessura_FixaEmPixels_EmQualquerZoom()
    {
        var vista = new Matrix(1.5, 0, 0, -1.5, 300, 400);   // ~1,5 px por metro: levantamento inteiro
        var zoom = new Matrix(12, 0, 0, -12, 300, 400);      // aproximado

        Assert.Equal(2.5, DashboardViewModel.EspessuraNaTela(vista, 2.5) * 1.5, 9);
        Assert.Equal(2.5, DashboardViewModel.EspessuraNaTela(zoom, 2.5) * 12, 9);
        Assert.Equal(1.5, DashboardViewModel.EspessuraNaTela(Matrix.Identity, 1.5), 9);
    }

    [Fact]
    public void Camera_MudaEAsEspessurasAcompanham()
    {
        var vm = new DashboardViewModelTestBuilder().Build();
        var avisadas = new List<string?>();
        vm.PropertyChanged += (_, e) => avisadas.Add(e.PropertyName);

        vm.CameraMatrix = new Matrix(4, 0, 0, -4, 0, 0);

        Assert.Equal(2.5 / 4, vm.EspessuraPoligonalPrincipal, 9);
        Assert.Equal(2.0 / 4, vm.EspessuraPoligonalSecundaria, 9);
        Assert.Equal(1.5 / 4, vm.EspessuraPoligonalBruta, 9);
        Assert.Contains(nameof(DashboardViewModel.EspessuraPoligonalPrincipal), avisadas);
        Assert.Contains(nameof(DashboardViewModel.EspessuraPoligonalSecundaria), avisadas);
        Assert.Contains(nameof(DashboardViewModel.EspessuraPoligonalBruta), avisadas);
    }
}
