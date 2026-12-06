using System;
using TopoGente.Core.Entities;

namespace TopoGente.Core.Interfaces;

/// <summary>
/// Estratégia de avaliação e cálculo de tolerâncias normativas topográficas.
/// </summary>
public interface IToleranciaNormativaStrategy
{
    EdicaoNorma13133Enum EdicaoNorma { get; }
    string NomeExibicao { get; }
    string DescricaoNorma { get; }

    double CalcularToleranciaAngularSegundos(int nEstacoes, ParametrosTolerancia parametros);
    double CalcularToleranciaAngularGraus(int nEstacoes, ParametrosTolerancia parametros);
    string ObterFormulaAngularFormatada(int nEstacoes, ParametrosTolerancia parametros);

    (bool AprovadoGeral, bool AprovadoRelativo, bool AprovadoAbsoluto) AvaliarConformidadeLinear(
        double erroLinearMetros, double perimetroMetros, ParametrosTolerancia parametros);
    double CalcularToleranciaLinearMetros(double perimetroMetros, ParametrosTolerancia parametros);
    string ObterFormulaLinearFormatada(double perimetroMetros, ParametrosTolerancia parametros);

    double CalcularToleranciaAltimetricaMetros(double perimetroMetros, ParametrosTolerancia parametros);
    string ObterFormulaAltimetricaFormatada(double perimetroMetros, ParametrosTolerancia parametros);
}
