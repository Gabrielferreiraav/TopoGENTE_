using TopoGente.Core.Entities;
using TopoGente.Core.Interfaces;

namespace TopoGente.Core.Strategies;

/// <summary>
/// Provedor de instâncias de estratégias normativas de tolerância.
/// </summary>
public static class ToleranciaStrategyFactory
{
    private static readonly IToleranciaNormativaStrategy Strategy2021 = new ToleranciaNbr2021Strategy();
    private static readonly IToleranciaNormativaStrategy Strategy1994 = new ToleranciaNbr1994Strategy();
    private static readonly IToleranciaNormativaStrategy StrategyCustom = new ToleranciaPersonalizadaStrategy();

    public static IToleranciaNormativaStrategy ObterStrategy(EdicaoNorma13133Enum edicao) => edicao switch
    {
        EdicaoNorma13133Enum.Nbr13133_2021 => Strategy2021,
        EdicaoNorma13133Enum.Nbr13133_1994 => Strategy1994,
        EdicaoNorma13133Enum.Personalizado => StrategyCustom,
        _ => Strategy2021
    };
}
