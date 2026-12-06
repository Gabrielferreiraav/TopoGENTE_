using System;
using TopoGente.Core.Entities;
using TopoGente.Core.Interfaces;

namespace TopoGente.Core.Strategies;

/// <summary>
/// Avaliação de tolerâncias conforme ABNT NBR 13.133:2021 (Segunda edição).
/// </summary>
public sealed class ToleranciaNbr2021Strategy : IToleranciaNormativaStrategy
{
    public EdicaoNorma13133Enum EdicaoNorma => EdicaoNorma13133Enum.Nbr13133_2021;
    public string NomeExibicao => "NBR 13.133:2021 (Vigente)";
    public string DescricaoNorma => "Poligonais planimétricas PP e PS medidas com Estação Total ou GNSS (Item 5.6.6).";

    public double CalcularToleranciaAngularSegundos(int nEstacoes, ParametrosTolerancia parametros)
    {
        if (nEstacoes <= 0) return 0.0;
        double p = parametros.PrecisaoInstrumentoP > 0 ? parametros.PrecisaoInstrumentoP : (parametros.CoeficienteAngularB / 3.0);
        double constanteSeguranca = parametros.TermoCentragemCa > 0 ? parametros.TermoCentragemCa : 10.0;
        return (3.0 * p * Math.Sqrt(nEstacoes)) + constanteSeguranca;
    }

    public double CalcularToleranciaAngularGraus(int nEstacoes, ParametrosTolerancia parametros)
    {
        return CalcularToleranciaAngularSegundos(nEstacoes, parametros) / 3600.0;
    }

    public string ObterFormulaAngularFormatada(int nEstacoes, ParametrosTolerancia parametros)
    {
        double p = parametros.PrecisaoInstrumentoP > 0 ? parametros.PrecisaoInstrumentoP : (parametros.CoeficienteAngularB / 3.0);
        double c = parametros.TermoCentragemCa > 0 ? parametros.TermoCentragemCa : 10.0;
        return $"Ta = (3 × {p:F0}\" × √{nEstacoes}) + {c:F0}\"";
    }

    public (bool AprovadoGeral, bool AprovadoRelativo, bool AprovadoAbsoluto) AvaliarConformidadeLinear(
        double erroLinearMetros, double perimetroMetros, ParametrosTolerancia parametros)
    {
        if (perimetroMetros <= 0) return (true, true, true);

        int denom = parametros.DenominadorPrecisaoLinear > 0 ? parametros.DenominadorPrecisaoLinear : 12000;
        double tolRelativa = perimetroMetros / denom;
        bool aprovadoRelativo = erroLinearMetros <= tolRelativa + 1e-6;

        // Na NBR 2021 a tolerância linear é dada pela precisão relativa mínima (1:12.000).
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
        return $"Tl = L / {denom:N0} (NBR 13.133:2021 - Item 5.6.6 b)";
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
        return $"Tz = ({coefC:F0} mm / 1000) × √L(km) (Tabela 6 - Classe II N)";
    }
}
