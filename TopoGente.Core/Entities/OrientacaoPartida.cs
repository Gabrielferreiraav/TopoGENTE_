namespace TopoGente.Core.Entities;

/// <summary>De onde veio a orientação (azimute de partida) da poligonal.</summary>
public enum OrigemOrientacaoEnum
{
    /// <summary>Nada foi informado: a poligonal não pode ser calculada (D8).</summary>
    NaoInformada,

    /// <summary>Azimute calculado pelas coordenadas da partida e da ré.</summary>
    CoordenadaRe,

    /// <summary>Azimute declarado na caderneta (comando AZ do FBK).</summary>
    AzimuteCaderneta,

    /// <summary>Azimute digitado pelo usuário (inclusive 0° para sistema local).</summary>
    AzimuteInformado
}

/// <summary>
/// Orientação efetivamente usada no cálculo: o azimute partida → ré e a sua origem, para o relatório dizer
/// em que se apoiou a orientação de toda a poligonal.
/// </summary>
/// <param name="Origem">De onde veio o azimute.</param>
/// <param name="AzimuteGraus">Azimute partida → ré em graus decimais, em [0, 360).</param>
/// <param name="NomeRe">Nome da ré de partida, quando conhecido.</param>
/// <param name="LinhaCaderneta">Linha do comando AZ na caderneta, quando a origem é a caderneta.</param>
public sealed record OrientacaoPartida(OrigemOrientacaoEnum Origem, double AzimuteGraus, string? NomeRe, int? LinhaCaderneta);
