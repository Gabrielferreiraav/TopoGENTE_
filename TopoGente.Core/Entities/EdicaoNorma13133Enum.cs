namespace TopoGente.Core.Entities;

/// <summary>
/// Edições normativas da ABNT NBR 13.133 suportadas para controle de tolerâncias.
/// </summary>
public enum EdicaoNorma13133Enum
{
    /// <summary>ABNT NBR 13.133:2021 (Vigente — Estação Total e GNSS).</summary>
    Nbr13133_2021,

    /// <summary>ABNT NBR 13.133:1994 (Legado histórico — Teodolito e trena).</summary>
    Nbr13133_1994,

    /// <summary>Parâmetros customizados baseados na estrutura matemática da norma vigente.</summary>
    Personalizado
}
