using System;
using TopoGente.Core.Entities;
using TopoGente.Core.Interfaces;

namespace TopoGente.Core.Strategies;

/// <summary>
/// Avaliação de tolerâncias conforme ABNT NBR 13.133:1994 (Primeira edição).
/// </summary>
public sealed class ToleranciaNbr1994Strategy : IToleranciaNormativaStrategy
{
    public EdicaoNorma13133Enum EdicaoNorma => EdicaoNorma13133Enum.Nbr13133_1994;
    public string NomeExibicao => "NBR 13.133:1994 (Legado)";
    public string DescricaoNorma => "Poligonais planimétricas Classes I P a V P medidas com Teodolito e trena/MED (Tabela 7).";

    public double CalcularToleranciaAngularSegundos(int nEstacoes, ParametrosTolerancia parametros)
    {
        if (nEstacoes <= 0) return 0.0;
        double b = parametros.CoeficienteAngularB > 0 ? parametros.CoeficienteAngularB : (parametros.FactorK * parametros.SigmaA);
        return (b * Math.Sqrt(nEstacoes)) + parametros.TermoCentragemCa;
    }

    public double CalcularToleranciaAngularGraus(int nEstacoes, ParametrosTolerancia parametros)
    {
        return CalcularToleranciaAngularSegundos(nEstacoes, parametros) / 3600.0;
    }

    public string ObterFormulaAngularFormatada(int nEstacoes, ParametrosTolerancia parametros)
    {
        double b = parametros.CoeficienteAngularB > 0 ? parametros.CoeficienteAngularB : (parametros.FactorK * parametros.SigmaA);
        return $"Ta = {b:F0}\"·√{nEstacoes} + {parametros.TermoCentragemCa:F0}\" (NBR 13.133:1994 - Item 6.5.7 a)";
    }

    public (bool AprovadoGeral, bool AprovadoRelativo, bool AprovadoAbsoluto) AvaliarConformidadeLinear(
        double erroLinearMetros, double perimetroMetros, ParametrosTolerancia parametros)
    {
        if (perimetroMetros <= 0) return (true, true, true);

        double perimetroKm = perimetroMetros / 1000.0;
        double tolAbsoluta = parametros.ErroLinearConstanteC + (parametros.CoeficienteLinearD * Math.Sqrt(perimetroKm));
        double tolRelativa = parametros.DenominadorPrecisaoLinear > 0 ? perimetroMetros / parametros.DenominadorPrecisaoLinear : 0.0;

        bool aprovadoAbsoluto = erroLinearMetros <= tolAbsoluta + 1e-6;
        bool aprovadoRelativo = erroLinearMetros <= tolRelativa + 1e-6;

        bool aprovadoGeral = parametros.ModoAvaliacaoLinear switch
        {
            ModoAvaliacaoLinearEnum.AmbosRigorosoNBR => aprovadoRelativo && aprovadoAbsoluto,
            ModoAvaliacaoLinearEnum.ApenasRelativo   => aprovadoRelativo,
            ModoAvaliacaoLinearEnum.ApenasAbsoluto   => aprovadoAbsoluto,
            _ => aprovadoRelativo && aprovadoAbsoluto
        };

        return (aprovadoGeral, aprovadoRelativo, aprovadoAbsoluto);
    }

    public double CalcularToleranciaLinearMetros(double perimetroMetros, ParametrosTolerancia parametros)
    {
        if (perimetroMetros <= 0) return 0.0;
        double perimetroKm = perimetroMetros / 1000.0;
        double tolAbsoluta = parametros.ErroLinearConstanteC + (parametros.CoeficienteLinearD * Math.Sqrt(perimetroKm));
        double tolRelativa = parametros.DenominadorPrecisaoLinear > 0 ? perimetroMetros / parametros.DenominadorPrecisaoLinear : 0.0;

        return parametros.ModoAvaliacaoLinear switch
        {
            ModoAvaliacaoLinearEnum.ApenasAbsoluto => tolAbsoluta,
            ModoAvaliacaoLinearEnum.ApenasRelativo => tolRelativa,
            ModoAvaliacaoLinearEnum.AmbosRigorosoNBR => Math.Min(tolRelativa, tolAbsoluta),
            _ => Math.Min(tolRelativa, tolAbsoluta)
        };
    }

    public string ObterFormulaLinearFormatada(double perimetroMetros, ParametrosTolerancia parametros)
    {
        return $"Tp = {parametros.ErroLinearConstanteC * 1000.0:F1}mm + {parametros.CoeficienteLinearD:F2}m·√L(km) e 1/{parametros.DenominadorPrecisaoLinear:N0}";
    }

    public double CalcularToleranciaAltimetricaMetros(double perimetroMetros, ParametrosTolerancia parametros)
    {
        if (perimetroMetros <= 0) return 0.0;
        double perimetroKm = perimetroMetros / 1000.0;
        double coefC = parametros.C > 0 ? parametros.C : 150.0;
        return (coefC / 1000.0) * Math.Sqrt(perimetroKm);
    }

    public string ObterFormulaAltimetricaFormatada(double perimetroMetros, ParametrosTolerancia parametros)
    {
        double coefC = parametros.C > 0 ? parametros.C : 150.0;
        return $"Tz = ({coefC:F0} mm / 1000) × √L(km) (Tabela 8 - Classe III N)";
    }
}
