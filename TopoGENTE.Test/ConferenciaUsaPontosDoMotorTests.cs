using System;
using System.Linq;
using FluentAssertions;
using TopoGente.Core.Entities;
using Xunit;

namespace TopoGente.Test
{
    /// <summary>
    /// A conferência só compara resultados do motor: a distância que ela relata entre dois pontos de mesmo
    /// nome tem de ser a distância entre os pontos que o motor calculou e desenhou, nunca a de um recálculo próprio.
    /// </summary>
    public class ConferenciaUsaPontosDoMotorTests
    {
        [Theory]
        [InlineData("113503.FBK", true, 0.0)]
        [InlineData("121377.FBK", false, 340.0)]
        public void NomeRepetido_DistanciaDaConferencia_IgualADistanciaEntreOsPontosDoMotor(string arquivo, bool usarRe, double az)
        {
            var (resultado, rel) = FormatadorRelatorioPoligonalTests.Processar(arquivo, "E1", "E4", usarRe, az);

            var checks = rel.Checks.Where(c => c.Tipo is TipoConferenciaQa.DuplaVisada or TipoConferenciaQa.NomeRepetidoPontosDiferentes).ToList();
            if (arquivo == "121377.FBK") checks.Should().HaveCount(9);

            foreach (var c in checks)
            {
                var pontos = resultado.Irradiacoes
                    .Where(p => string.Equals(p.Nome, c.TargetPoint, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                pontos.Should().HaveCountGreaterThan(1, $"'{c.TargetPoint}' é um nome repetido entre as irradiações do motor");

                var primeiro = pontos[0];
                pontos.Skip(1).Select(p => Math.Sqrt(Math.Pow(p.X - primeiro.X, 2) + Math.Pow(p.Y - primeiro.Y, 2)))
                    .Should().Contain(d => Math.Abs(d - c.DeltaXY!.Value) < 1e-9,
                        $"a distância relatada para '{c.TargetPoint}' ({c.DeltaXY:F6} m) deve ser a dos pontos do motor");
                pontos.Skip(1).Select(p => Math.Abs(p.Z - primeiro.Z))
                    .Should().Contain(dz => Math.Abs(dz - c.DeltaZ!.Value) < 1e-9);
            }
        }

        [Fact]
        public void PontoIrradiado_GuardaALeituraDeOrigem()
        {
            var (resultado, _) = FormatadorRelatorioPoligonalTests.Processar("121377.FBK", "E1", "E4", false, 340.0);

            resultado.Irradiacoes.Should().OnlyContain(p => p.LeituraOrigem != null);
            resultado.Irradiacoes.Should().OnlyContain(p =>
                string.Equals(p.LeituraOrigem!.PontoVisado, p.Nome, StringComparison.OrdinalIgnoreCase));
        }
    }
}
