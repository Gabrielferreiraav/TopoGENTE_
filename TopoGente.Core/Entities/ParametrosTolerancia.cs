using System;
using TopoGente.Core.Interfaces;
using TopoGente.Core.Strategies;

namespace TopoGente.Core.Entities;

/// <summary>
/// Classes normativas de poligonais planimétricas segundo a ABNT NBR 13.133.
/// </summary>
public enum PresetToleranciaEnum
{
    // NBR 13.133:2021 (Vigente)
    PoligonalPrincipalPP,
    PoligonalSecundariaPS,

    // NBR 13.133:1994 (Legado)
    ClasseIP,
    ClasseIIP,
    ClasseIIIP,
    ClasseIVP,
    ClasseVP,
    PoligonalTrigonometrica,

    // Customizado
    Personalizado
}

/// <summary>
/// Regra que governa o julgamento de conformidade do erro de fechamento linear.
/// </summary>
public enum ModoAvaliacaoLinearEnum
{
    AmbosRigorosoNBR,  // AprovadoRelativo && AprovadoAbsoluto (Padrão NBR 13.133:1994)
    ApenasRelativo,    // el <= perimetro / P (Padrão NBR 13.133:2021)
    ApenasAbsoluto     // el <= TP = c + d * sqrt(L_km)
}

/// <summary>
/// Value Object imutável que encapsula parâmetros normativos de tolerância (NBR 13.133).
/// Delega cálculos específicos para a estratégia correspondente à edição da norma.
/// </summary>
public sealed record ParametrosTolerancia
{
    /// <summary>Edição da ABNT NBR 13.133 aplicada (2021 vigente, 1994 legado ou personalizado).</summary>
    public EdicaoNorma13133Enum EdicaoNorma { get; init; } = EdicaoNorma13133Enum.Nbr13133_2021;

    /// <summary>Precisão nominal do instrumento p em segundos de arco (NBR 2021: p &lt;= 5" para PP, p &lt;= 10" para PS).</summary>
    public double PrecisaoInstrumentoP { get; init; } = 5.0;

    /// <summary>Coeficiente angular b em segundos de arco (NBR 1994: Ta = b * sqrt(n) + Ca; NBR 2021: b = 3*p).</summary>
    public double CoeficienteAngularB { get; init; } = 15.0;

    /// <summary>Fator de segurança angular k (NBR 1994: k=2.0 para 95.4%, k=3.0 para 99.7%; NBR 2021: k=3.0).</summary>
    public double FactorK { get; init; } = 3.0;

    /// <summary>Alias para FactorK para compatibilidade de código.</summary>
    public double K
    {
        get => FactorK;
        init => FactorK = value;
    }

    /// <summary>Desvio padrão nominal do equipamento em segundos de arco (sigma_a = b / k).</summary>
    public double SigmaA { get; init; } = 5.0;

    /// <summary>Termo constante aditivo de centragem em segundos de arco (Ca).</summary>
    public double TermoCentragemCa { get; init; } = 10.0;

    /// <summary>Alias para TermoCentragemCa para compatibilidade de código.</summary>
    public double TermoConstanteAngularSegundos
    {
        get => TermoCentragemCa;
        init => TermoCentragemCa = value;
    }

    /// <summary>Denominador da precisão linear relativa mínima P (ex: 12000 para NBR 2021; 5000 para Classe II P).</summary>
    public int DenominadorPrecisaoLinear { get; init; } = 12000;

    /// <summary>Constante linear c em metros para a tolerância absoluta TP = c + d * sqrt(L_km) (Legado 1994).</summary>
    public double ErroLinearConstanteC { get; init; } = 0.003;

    /// <summary>Coeficiente linear d em m/sqrt(km) para TP = c + d * sqrt(L_km) (Legado 1994).</summary>
    public double CoeficienteLinearD { get; init; } = 0.30;

    /// <summary>Coeficiente altimétrico em mm/sqrt(km) (NBR 2021 Tabela 6: 120 ou 200 mm/√km; NBR 1994 Tabela 8).</summary>
    public double C { get; init; } = 120.0;

    /// <summary>Modo de julgamento de aprovação linear.</summary>
    public ModoAvaliacaoLinearEnum ModoAvaliacaoLinear { get; init; } = ModoAvaliacaoLinearEnum.ApenasRelativo;

    /// <summary>Tolerância de checagem planar DeltaXY em metros para visadas de check.</summary>
    public double ToleranciaCheckDeltaXY { get; init; } = 0.01;

    /// <summary>Tolerância de checagem altimétrica DeltaZ em metros para visadas de check.</summary>
    public double ToleranciaCheckDeltaZ { get; init; } = 0.015;

    /// <summary>
    /// Critério do projeto (não da NBR): dois pontos irradiados com o mesmo nome a até esta distância horizontal
    /// são o mesmo ponto medido de novo (só o 1º entra no MDT; o 2º serve de conferência). Acima dela são pontos
    /// diferentes com o mesmo nome. Padrão 0,10 m; faixa aceita 0,01 a 1,00 m.
    /// </summary>
    public double LimiteNomeRepetidoMetros { get; init; } = LimiteNomeRepetidoPadraoMetros;

    public const double LimiteNomeRepetidoPadraoMetros = 0.10;
    public const double LimiteNomeRepetidoMinimoMetros = 0.01;
    public const double LimiteNomeRepetidoMaximoMetros = 1.00;

    /// <summary>Limite efetivo: valores fora da faixa (ou não finitos) caem no padrão.</summary>
    public double LimiteNomeRepetidoEfetivoMetros =>
        LimiteNomeRepetidoValido(LimiteNomeRepetidoMetros) ? LimiteNomeRepetidoMetros : LimiteNomeRepetidoPadraoMetros;

    public static bool LimiteNomeRepetidoValido(double metros) =>
        double.IsFinite(metros) && metros >= LimiteNomeRepetidoMinimoMetros - 1e-12 && metros <= LimiteNomeRepetidoMaximoMetros + 1e-12;

    /// <summary>Preset normativo selecionado.</summary>
    public PresetToleranciaEnum Preset { get; init; } = PresetToleranciaEnum.PoligonalPrincipalPP;

    /// <summary>Precisão linear mínima expressa em valor decimal (1.0 / P).</summary>
    public double PrecisaoLinearMinima => DenominadorPrecisaoLinear > 0 ? 1.0 / DenominadorPrecisaoLinear : 0.0;

    public IToleranciaNormativaStrategy ObterStrategy() => ToleranciaStrategyFactory.ObterStrategy(EdicaoNorma);

    public double CalcularToleranciaAngularSegundos(int nEstacoes) =>
        ObterStrategy().CalcularToleranciaAngularSegundos(nEstacoes, this);

    public double CalcularToleranciaAngularGraus(int nEstacoes) =>
        ObterStrategy().CalcularToleranciaAngularGraus(nEstacoes, this);

    public string ObterFormulaAngularFormatada(int nEstacoes) =>
        ObterStrategy().ObterFormulaAngularFormatada(nEstacoes, this);

    public double CalcularToleranciaLinearAbsolutaMetros(double perimetroTotalMetros)
    {
        if (perimetroTotalMetros <= 0) return 0.0;
        double perimetroKm = perimetroTotalMetros / 1000.0;
        return ErroLinearConstanteC + (CoeficienteLinearD * Math.Sqrt(perimetroKm));
    }

    public double CalcularToleranciaLinearRelativaMetros(double perimetroTotalMetros)
    {
        if (perimetroTotalMetros <= 0 || DenominadorPrecisaoLinear <= 0) return 0.0;
        return perimetroTotalMetros / DenominadorPrecisaoLinear;
    }

    public double CalcularToleranciaLinearMetros(double perimetroTotalMetros) =>
        ObterStrategy().CalcularToleranciaLinearMetros(perimetroTotalMetros, this);

    public string ObterFormulaLinearFormatada(double perimetroTotalMetros) =>
        ObterStrategy().ObterFormulaLinearFormatada(perimetroTotalMetros, this);

    public (bool AprovadoGeral, bool AprovadoRelativo, bool AprovadoAbsoluto) AvaliarConformidadeLinear(
        double erroLinearMetros, double perimetroTotalMetros) =>
        ObterStrategy().AvaliarConformidadeLinear(erroLinearMetros, perimetroTotalMetros, this);

    public double CalcularToleranciaAltimetricaMetros(double perimetroTotalMetros) =>
        ObterStrategy().CalcularToleranciaAltimetricaMetros(perimetroTotalMetros, this);

    public string ObterFormulaAltimetricaFormatada(double perimetroTotalMetros) =>
        ObterStrategy().ObterFormulaAltimetricaFormatada(perimetroTotalMetros, this);

    /// <summary>Folga numérica da comparação angular (graus): a mesma usada pelas estratégias de compensação.</summary>
    public const double EpsilonComparacaoAngularGraus = 1e-10;

    /// <summary>
    /// Ponto único de decisão do fechamento angular: |eα| ≤ Tα(n). Usado pelo relatório de QA, com a mesma folga
    /// das estratégias, para que relatório e compensação decidam igual na fronteira.
    /// </summary>
    public bool AvaliarConformidadeAngular(double erroAngularGraus, int nEstacoes) =>
        Math.Abs(erroAngularGraus) <= CalcularToleranciaAngularGraus(nEstacoes) + EpsilonComparacaoAngularGraus;

    /// <summary>
    /// Folga numérica da comparação altimétrica (m). Absorve apenas o ruído de ponto flutuante:
    /// 10⁻⁹ m está várias ordens abaixo da menor resolução exibida no laudo (0,01 mm).
    /// </summary>
    public const double EpsilonComparacaoAltimetricaMetros = 1e-9;

    /// <summary>
    /// Ponto único de decisão do fechamento altimétrico: |fz| ≤ Tz(L), com Tz da norma selecionada
    /// (NBR 13133:2021, Tabela 6: C·√K, K em km). Usado pelas estratégias de compensação, pelo
    /// relatório de QA e pela verificação de linha de base, para que todos decidam igual na fronteira.
    /// </summary>
    /// <param name="erroAltimetricoMetros">Erro de fechamento altimétrico fz (m), com sinal.</param>
    /// <param name="extensaoMetros">Extensão horizontal da linha ou circuito (m).</param>
    public bool AvaliarConformidadeAltimetrica(double erroAltimetricoMetros, double extensaoMetros) =>
        Math.Abs(erroAltimetricoMetros) <= CalcularToleranciaAltimetricaMetros(extensaoMetros) + EpsilonComparacaoAltimetricaMetros;

    // === PRESETS NORMATIVOS NBR 13.133:2021 (VIGENTE) ===

    /// <summary>Poligonal Principal PP (NBR 13.133:2021 — p &lt;= 5", 1:12.000, 120 mm/√km).</summary>
    public static ParametrosTolerancia PoligonalPrincipalPP => new()
    {
        EdicaoNorma = EdicaoNorma13133Enum.Nbr13133_2021,
        PrecisaoInstrumentoP = 5.0,
        CoeficienteAngularB = 15.0,
        FactorK = 3.0,
        SigmaA = 5.0,
        TermoCentragemCa = 10.0,
        DenominadorPrecisaoLinear = 12000,
        ErroLinearConstanteC = 0.0,
        CoeficienteLinearD = 0.0,
        C = 120.0,
        ToleranciaCheckDeltaXY = 0.01,
        ToleranciaCheckDeltaZ = 0.015,
        ModoAvaliacaoLinear = ModoAvaliacaoLinearEnum.ApenasRelativo,
        Preset = PresetToleranciaEnum.PoligonalPrincipalPP
    };

    /// <summary>Poligonal Secundária PS (NBR 13.133:2021 — p &lt;= 10", 1:12.000, 200 mm/√km).</summary>
    public static ParametrosTolerancia PoligonalSecundariaPS => new()
    {
        EdicaoNorma = EdicaoNorma13133Enum.Nbr13133_2021,
        PrecisaoInstrumentoP = 10.0,
        CoeficienteAngularB = 30.0,
        FactorK = 3.0,
        SigmaA = 10.0,
        TermoCentragemCa = 10.0,
        DenominadorPrecisaoLinear = 12000,
        ErroLinearConstanteC = 0.0,
        CoeficienteLinearD = 0.0,
        C = 200.0,
        ToleranciaCheckDeltaXY = 0.02,
        ToleranciaCheckDeltaZ = 0.03,
        ModoAvaliacaoLinear = ModoAvaliacaoLinearEnum.ApenasRelativo,
        Preset = PresetToleranciaEnum.PoligonalSecundariaPS
    };

    /// <summary>Preset Padrão de Inicialização (NBR 13.133:2021 — Poligonal Principal).</summary>
    public static ParametrosTolerancia Padrao => PoligonalPrincipalPP;

    // === PRESETS NORMATIVOS NBR 13.133:1994 (LEGADO HISTÓRICO) ===

    /// <summary>Classe I P (NBR 1994: b=6", 1/P=1:10000, c=1.5mm, d=0.10 m/√km).</summary>
    public static ParametrosTolerancia ClasseIP => new()
    {
        EdicaoNorma = EdicaoNorma13133Enum.Nbr13133_1994,
        PrecisaoInstrumentoP = 2.0,
        CoeficienteAngularB = 6.0,
        FactorK = 2.0,
        SigmaA = 3.0,
        TermoCentragemCa = 0.0,
        DenominadorPrecisaoLinear = 10000,
        ErroLinearConstanteC = 0.0015,
        CoeficienteLinearD = 0.10,
        C = 1.5,
        ToleranciaCheckDeltaXY = 0.01,
        ToleranciaCheckDeltaZ = 0.015,
        ModoAvaliacaoLinear = ModoAvaliacaoLinearEnum.AmbosRigorosoNBR,
        Preset = PresetToleranciaEnum.ClasseIP
    };

    /// <summary>Classe II P (NBR 1994: b=15", 1/P=1:5000, c=3.0mm, d=0.30 m/√km).</summary>
    public static ParametrosTolerancia ClasseIIP => new()
    {
        EdicaoNorma = EdicaoNorma13133Enum.Nbr13133_1994,
        PrecisaoInstrumentoP = 5.0,
        CoeficienteAngularB = 15.0,
        FactorK = 2.0,
        SigmaA = 7.5,
        TermoCentragemCa = 0.0,
        DenominadorPrecisaoLinear = 5000,
        ErroLinearConstanteC = 0.0030,
        CoeficienteLinearD = 0.30,
        C = 3.0,
        ToleranciaCheckDeltaXY = 0.01,
        ToleranciaCheckDeltaZ = 0.02,
        ModoAvaliacaoLinear = ModoAvaliacaoLinearEnum.AmbosRigorosoNBR,
        Preset = PresetToleranciaEnum.ClasseIIP
    };

    /// <summary>Classe III P (NBR 1994: b=30", 1/P=1:3000, c=5.0mm, d=0.42 m/√km).</summary>
    public static ParametrosTolerancia ClasseIIIP => new()
    {
        EdicaoNorma = EdicaoNorma13133Enum.Nbr13133_1994,
        PrecisaoInstrumentoP = 10.0,
        CoeficienteAngularB = 30.0,
        FactorK = 2.0,
        SigmaA = 15.0,
        TermoCentragemCa = 0.0,
        DenominadorPrecisaoLinear = 3000,
        ErroLinearConstanteC = 0.0050,
        CoeficienteLinearD = 0.42,
        C = 5.0,
        ToleranciaCheckDeltaXY = 0.02,
        ToleranciaCheckDeltaZ = 0.03,
        ModoAvaliacaoLinear = ModoAvaliacaoLinearEnum.AmbosRigorosoNBR,
        Preset = PresetToleranciaEnum.ClasseIIIP
    };

    /// <summary>Classe IV P (NBR 1994: b=60", 1/P=1:1000, c=10.0mm, d=0.50 m/√km).</summary>
    public static ParametrosTolerancia ClasseIVP => new()
    {
        EdicaoNorma = EdicaoNorma13133Enum.Nbr13133_1994,
        PrecisaoInstrumentoP = 20.0,
        CoeficienteAngularB = 60.0,
        FactorK = 2.0,
        SigmaA = 30.0,
        TermoCentragemCa = 0.0,
        DenominadorPrecisaoLinear = 1000,
        ErroLinearConstanteC = 0.0100,
        CoeficienteLinearD = 0.50,
        C = 10.0,
        ToleranciaCheckDeltaXY = 0.03,
        ToleranciaCheckDeltaZ = 0.05,
        ModoAvaliacaoLinear = ModoAvaliacaoLinearEnum.AmbosRigorosoNBR,
        Preset = PresetToleranciaEnum.ClasseIVP
    };

    /// <summary>Classe V P (NBR 1994: b=180", 1/P=1:500, c=20.0mm, d=1.00 m/√km).</summary>
    public static ParametrosTolerancia ClasseVP => new()
    {
        EdicaoNorma = EdicaoNorma13133Enum.Nbr13133_1994,
        PrecisaoInstrumentoP = 30.0,
        CoeficienteAngularB = 180.0,
        FactorK = 2.0,
        SigmaA = 90.0,
        TermoCentragemCa = 0.0,
        DenominadorPrecisaoLinear = 500,
        ErroLinearConstanteC = 0.0200,
        CoeficienteLinearD = 1.00,
        C = 20.0,
        ToleranciaCheckDeltaXY = 0.05,
        ToleranciaCheckDeltaZ = 0.10,
        ModoAvaliacaoLinear = ModoAvaliacaoLinearEnum.AmbosRigorosoNBR,
        Preset = PresetToleranciaEnum.ClasseVP
    };

    /// <summary>Poligonal trigonométrica legada (NBR 1994: C = 200 mm/√km).</summary>
    public static ParametrosTolerancia PoligonalTrigonometrica => new()
    {
        EdicaoNorma = EdicaoNorma13133Enum.Nbr13133_1994,
        PrecisaoInstrumentoP = 20.0,
        CoeficienteAngularB = 60.0,
        FactorK = 2.0,
        SigmaA = 30.0,
        TermoCentragemCa = 10.0,
        DenominadorPrecisaoLinear = 5000,
        ErroLinearConstanteC = 0.0050,
        CoeficienteLinearD = 0.40,
        C = 200.0,
        ToleranciaCheckDeltaXY = 0.03,
        ToleranciaCheckDeltaZ = 0.08,
        ModoAvaliacaoLinear = ModoAvaliacaoLinearEnum.AmbosRigorosoNBR,
        Preset = PresetToleranciaEnum.PoligonalTrigonometrica
    };

    /// <summary>Cria uma instância personalizada configurada pelo operador com base na NBR vigente.</summary>
    public static ParametrosTolerancia CriarPersonalizado(
        double b,
        double ca,
        int denominadorPrecisao,
        double cLinear,
        double dLinear,
        double cAltimetrico,
        ModoAvaliacaoLinearEnum modoLinear = ModoAvaliacaoLinearEnum.ApenasRelativo,
        double checkXY = 0.01,
        double checkZ = 0.02,
        double k = 3.0,
        EdicaoNorma13133Enum edicao = EdicaoNorma13133Enum.Personalizado,
        double p = 5.0)
    {
        return new ParametrosTolerancia
        {
            EdicaoNorma = edicao,
            PrecisaoInstrumentoP = p,
            CoeficienteAngularB = b,
            FactorK = k,
            SigmaA = k > 0 ? b / k : 0,
            TermoCentragemCa = ca,
            DenominadorPrecisaoLinear = Math.Max(1, denominadorPrecisao),
            ErroLinearConstanteC = cLinear,
            CoeficienteLinearD = dLinear,
            C = cAltimetrico,
            ModoAvaliacaoLinear = modoLinear,
            ToleranciaCheckDeltaXY = checkXY,
            ToleranciaCheckDeltaZ = checkZ,
            Preset = PresetToleranciaEnum.Personalizado
        };
    }

    /// <summary>Sobrecarga para compatibilidade legada.</summary>
    public static ParametrosTolerancia CriarPersonalizado(
        double k,
        double sigmaA,
        int denominadorPrecisao,
        double c,
        double checkXY = 0.01,
        double checkZ = 0.02,
        double termoConstanteAngular = 0.0)
    {
        return CriarPersonalizado(
            b: k * sigmaA,
            ca: termoConstanteAngular,
            denominadorPrecisao: denominadorPrecisao,
            cLinear: 0.003,
            dLinear: 0.30,
            cAltimetrico: c,
            modoLinear: ModoAvaliacaoLinearEnum.AmbosRigorosoNBR,
            checkXY: checkXY,
            checkZ: checkZ,
            k: k,
            edicao: EdicaoNorma13133Enum.Nbr13133_1994);
    }
}
