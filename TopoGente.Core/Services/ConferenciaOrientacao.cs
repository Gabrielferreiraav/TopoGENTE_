using System;
using System.Globalization;
using TopoGente.Core.Entities;
using TopoGente.Core.Utilities;

namespace TopoGente.Core.Services;

/// <summary>
/// Conferência da orientação da partida quando há duas fontes: a coordenada da ré (que prevalece, porque é o
/// georreferenciamento) e o azimute AZ da caderneta (D11/A3).
/// </summary>
public static class ConferenciaOrientacao
{
    /// <summary>
    /// Compara o AZ da caderneta com o azimute calculado pelas coordenadas partida → ré.
    /// Retorna a mensagem de aviso quando a diferença passa da tolerância, ou null quando concordam.
    /// </summary>
    /// <param name="azimuteCaderneta">AZ da caderneta já resolvido para a direção partida → ré.</param>
    /// <param name="toleranciaSegundos">Tolerância angular de uma estação da classe (ex.: PP 2021: 3·5″·√1 + 10″ = 25″).</param>
    public static string? CompararAzimuteComCoordenadas(
        AzimuteConhecido azimuteCaderneta,
        double partidaX, double partidaY, double reX, double reY,
        double toleranciaSegundos)
    {
        ArgumentNullException.ThrowIfNull(azimuteCaderneta);

        double azCoordenadas = GeometriaTopograficaHelper.CalcularAzimutePorCoordenadas(partidaX, partidaY, reX, reY);
        double diferenca = Math.Abs(azimuteCaderneta.AzimuteGraus - azCoordenadas) % 360.0;
        diferenca = Math.Min(diferenca, 360.0 - diferenca);
        double diferencaSegundos = diferenca * 3600.0;

        if (diferencaSegundos <= toleranciaSegundos)
            return null;

        return string.Format(CultureInfo.InvariantCulture,
            "O azimute AZ da caderneta ({0} → {1}, linha {2}) difere {3:F1}\" do azimute calculado pelas coordenadas " +
            "da partida e da ré (tolerância de uma estação: {4:F1}\"). Foi usada a coordenada da ré; confira a coordenada " +
            "de '{1}' e o AZ da caderneta.",
            azimuteCaderneta.De, azimuteCaderneta.Para, azimuteCaderneta.LinhaArquivo, diferencaSegundos, toleranciaSegundos);
    }
}
