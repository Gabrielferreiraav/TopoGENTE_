using System;
using TopoGente.Core.Entities;
using TopoGente.Core.Interfaces;

namespace TopoGente.Core.Strategies;

/// <summary>
/// Avaliação de tolerâncias customizadas com base na formulação matemática da NBR 13.133:2021.
/// </summary>
public sealed class ToleranciaPersonalizadaStrategy : IToleranciaNormativaStrategy
{
    public EdicaoNorma13133Enum EdicaoNorma => EdicaoNorma13133Enum.Personalizado;
    public string NomeExibicao => "Personalizado (Editais / INCRA)";
    public string DescricaoNorma => "Parâmetros configurados pelo operador com base na formulação da norma vigente.";

    public double CalcularToleranciaAngularSegundos(int nEstacoes, ParametrosTolerancia parametros)
    {
        if (nEstacoes <= 0) return 0.0;
        double p = parametros.PrecisaoInstrumentoP > 0 ? parametros.PrecisaoInstrumentoP : (parametros.CoeficienteAngularB / 3.0);
        return (3.0 * p * Math.Sqrt(nEstacoes)) + parametros.TermoCentragemCa;
    }

    public double CalcularToleranciaAngularGraus(int nEstacoes, ParametrosTolerancia parametros)
    {
        return CalcularToleranciaAngularSegundos(nEstacoes, parametros) / 3600.0;
    }

    public string ObterFormulaAngularFormatada(int nEstacoes, ParametrosTolerancia parametros)
    {
        double p = parametros.PrecisaoInstrumentoP > 0 ? parametros.PrecisaoInstrumentoP : (parametros.CoeficienteAngularB / 3.0);
        return $"Ta = (3 × {p:F1}\" × √{nEstacoes}) + {parametros.TermoCentragemCa:F1}\"";
    }

    public (bool AprovadoGeral, bool AprovadoRelativo, bool AprovadoAbsoluto) AvaliarConformidadeLinear(
        double erroLinearMetros, double perimetroMetros, ParametrosTolerancia parametros)
    {
        if (perimetroMetros <= 0) return (true, true, true);

        int denom = parametros.DenominadorPrecisaoLinear > 0 ? parametros.DenominadorPrecisaoLinear : 12000;
        double tolRelativa = perimetroMetros / denom;
        bool aprovadoRelativo = erroLinearMetros <= tolRelativa + 1e-6;

        return (aprovadoRelativo, aprovadoRelativo, true);
    }

    public double CalcularToleranciaLinearMetros(double perimetroMetros, ParametrosTolerancia parametros)
    {
        if (perimetroMetros <= 0) return 0.0;
        int denom = parametros.DenominadorPrecisaoLinear > 0 ? parametros.DenominadorPrecisaoLinear : 12000;
        return perimetroMetros / denom;
    }

    public string ObterFormulaLinearFormatada(double perimetroMetros, ParametrosTolerancia parametros)
    {
        int denom = parametros.DenominadorPrecisaoLinear > 0 ? parametros.DenominadorPrecisaoLinear : 12000;
        return $"Tl = L / {denom:N0} (Critério Personalizado)";
    }

    public double CalcularToleranciaAltimetricaMetros(double perimetroMetros, ParametrosTolerancia parametros)
    {
        if (perimetroMetros <= 0) return 0.0;
        double perimetroKm = perimetroMetros / 1000.0;
        double coefC = parametros.C > 0 ? parametros.C : 120.0;
        return (coefC / 1000.0) * Math.Sqrt(perimetroKm);
    }

    public string ObterFormulaAltimetricaFormatada(double perimetroMetros, ParametrosTolerancia parametros)
    {
        double coefC = parametros.C > 0 ? parametros.C : 120.0;
        return $"Tz = ({coefC:F1} mm / 1000) × √L(km)";
    }
}
