using System;
using System.Collections.Generic;

namespace TopoGente.Core.Entities;

/// <summary>
/// Azimute de uma direção entre dois pontos, informado na caderneta (comando <c>AZ</c> do FBK).
/// É o dado de orientação da poligonal quando a ré não tem coordenada conhecida.
/// </summary>
/// <param name="De">Ponto de origem da direção (normalmente a estação de partida).</param>
/// <param name="Para">Ponto visado (normalmente a ré de partida).</param>
/// <param name="AzimuteGraus">Azimute em graus decimais, em [0, 360).</param>
/// <param name="LinhaArquivo">Linha da caderneta onde o azimute foi declarado (rastreabilidade).</param>
public sealed record AzimuteConhecido(string De, string Para, double AzimuteGraus, int LinhaArquivo)
{
    /// <summary>
    /// Procura o azimute da direção <paramref name="de"/> → <paramref name="para"/>.
    /// Aceita a direção declarada no sentido inverso (Para → De), somando 180°.
    /// Retorna null quando a caderneta não declara essa direção.
    /// </summary>
    public static AzimuteConhecido? Resolver(IEnumerable<AzimuteConhecido>? azimutes, string? de, string? para)
    {
        if (azimutes == null || string.IsNullOrWhiteSpace(de) || string.IsNullOrWhiteSpace(para))
            return null;

        AzimuteConhecido? inverso = null;
        foreach (var az in azimutes)
        {
            if (Mesmo(az.De, de) && Mesmo(az.Para, para))
                return az;

            if (inverso == null && Mesmo(az.De, para) && Mesmo(az.Para, de))
                inverso = az;
        }

        return inverso == null
            ? null
            : inverso with { De = de, Para = para, AzimuteGraus = (inverso.AzimuteGraus + 180.0) % 360.0 };
    }

    private static bool Mesmo(string a, string b) =>
        string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);
}
