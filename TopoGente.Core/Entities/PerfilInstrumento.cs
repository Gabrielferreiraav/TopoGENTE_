using System;
using System.Globalization;

namespace TopoGente.Core.Entities;

/// <summary>De onde vieram os valores do perfil de instrumento.</summary>
public enum OrigemPerfilInstrumentoEnum
{
    /// <summary>O usuário não informou o instrumento: perfil nominal da classe compatível com a poligonal (D12).</summary>
    NominalNaoInformado,

    /// <summary>Classe 1 da NBR 13133:2021, Tabela 2 (≤ 2″; 1 mm + 1 ppm).</summary>
    NbrClasse1,

    /// <summary>Classe 2 da NBR 13133:2021, Tabela 2 (≤ 5″; 2 mm + 2 ppm).</summary>
    NbrClasse2,

    /// <summary>Classe 3 da NBR 13133:2021, Tabela 2 (≤ 10″; 3 mm + 3 ppm).</summary>
    NbrClasse3,

    /// <summary>Valores da ficha técnica do instrumento, digitados pelo usuário.</summary>
    Personalizado
}

/// <summary>
/// Perfil do instrumento usado em campo (D12): os parâmetros a priori do modelo de erro do Anexo E da
/// NBR 13133:2021. É separado de <see cref="ParametrosTolerancia"/>: o <c>p</c> de 5.6.6 é a precisão exigida
/// para a finalidade do trabalho (PP 5″, PS 10″), e não a do instrumento; o perfil não altera tolerâncias.
/// </summary>
/// <remarks>
/// Os presets da Tabela 2 fixam só a direção e a distância; a centragem depende do prumo e do suporte do
/// refletor, que a Tabela 2 não define, e é escolhida à parte. O número de leituras (n) não faz parte do
/// perfil: sai da caderneta, por observação.
/// </remarks>
public sealed record PerfilInstrumento
{
    /// <summary>Centragem de estação em tripé com base nivelante e prumo óptico: 1 mm/m × 1,5 m (NBR, E.2).</summary>
    public const double CentragemBaseNivelanteMm = 1.5;

    /// <summary>Centragem de prisma em bastão com bolha circular: 2,3 mm/m × 1,6 m (NBR, E.2).</summary>
    public const double CentragemBastaoMm = 3.7;

    /// <summary>Desvio-padrão da medição de altura do instrumento e do sinal (NBR, F.3).</summary>
    public const double AlturaPadraoMm = 2.0;

    public OrigemPerfilInstrumentoEnum Origem { get; init; } = OrigemPerfilInstrumentoEnum.NominalNaoInformado;

    /// <summary>Nome livre do instrumento (ex.: modelo da ficha técnica). Opcional.</summary>
    public string? NomeInstrumento { get; init; }

    /// <summary>Desvio-padrão da direção, PNang (″), ISO 17123-3: direção medida numa série (PD e PI).</summary>
    public double DesvioDirecaoSegundos { get; init; } = 5.0;

    /// <summary>Parte constante do desvio-padrão linear, PNlin = a + b·D (mm).</summary>
    public double LinearConstanteMm { get; init; } = 2.0;

    /// <summary>Parte proporcional do desvio-padrão linear, b (ppm = mm/km).</summary>
    public double LinearPpm { get; init; } = 2.0;

    /// <summary>Precisão nominal do compensador vertical, σcomp (″). Sem ficha técnica, o padrão é PNang (D12).</summary>
    public double CompensadorSegundos { get; init; } = 5.0;

    /// <summary>Erro de centragem do instrumento, εi (mm).</summary>
    public double CentragemInstrumentoMm { get; init; } = CentragemBaseNivelanteMm;

    /// <summary>Erro de centragem do refletor, εr (mm).</summary>
    public double CentragemRefletorMm { get; init; } = CentragemBaseNivelanteMm;

    /// <summary>Desvio-padrão da altura do instrumento (mm).</summary>
    public double AlturaInstrumentoMm { get; init; } = AlturaPadraoMm;

    /// <summary>Desvio-padrão da altura do sinal (mm).</summary>
    public double AlturaSinalMm { get; init; } = AlturaPadraoMm;

    /// <summary>Preset de uma classe da Tabela 2 (1, 2 ou 3), com a centragem escolhida à parte.</summary>
    public static PerfilInstrumento ClasseNbr(int classe,
        double centragemInstrumentoMm = CentragemBaseNivelanteMm,
        double centragemRefletorMm = CentragemBaseNivelanteMm,
        bool informadoPeloUsuario = true)
    {
        (double pnAng, double linear, OrigemPerfilInstrumentoEnum origem) = classe switch
        {
            1 => (2.0, 1.0, OrigemPerfilInstrumentoEnum.NbrClasse1),
            2 => (5.0, 2.0, OrigemPerfilInstrumentoEnum.NbrClasse2),
            3 => (10.0, 3.0, OrigemPerfilInstrumentoEnum.NbrClasse3),
            _ => throw new ArgumentOutOfRangeException(nameof(classe), classe, "A Tabela 2 da NBR 13133:2021 tem as classes 1, 2 e 3.")
        };

        return new PerfilInstrumento
        {
            Origem = informadoPeloUsuario ? origem : OrigemPerfilInstrumentoEnum.NominalNaoInformado,
            DesvioDirecaoSegundos = pnAng,
            LinearConstanteMm = linear,
            LinearPpm = linear,
            CompensadorSegundos = pnAng,
            CentragemInstrumentoMm = centragemInstrumentoMm,
            CentragemRefletorMm = centragemRefletorMm
        }.Validar();
    }

    /// <summary>
    /// Perfil usado quando o instrumento não foi informado (D12): a classe da Tabela 2 compatível com a precisão
    /// exigida para a poligonal (p de 5.6.6: PP 5″ → classe 2; PS 10″ → classe 3).
    /// </summary>
    public static PerfilInstrumento NominalPara(ParametrosTolerancia? tolerancias)
    {
        double p = tolerancias?.PrecisaoInstrumentoP ?? 5.0;
        return ClasseNbr(ClasseDaDirecao(p) ?? 3, informadoPeloUsuario: false);
    }

    /// <summary>Classe da Tabela 2 em que o desvio da direção se enquadra; null se pior que 10″.</summary>
    public static int? ClasseDaDirecao(double desvioDirecaoSegundos) => desvioDirecaoSegundos switch
    {
        <= 2.0 => 1,
        <= 5.0 => 2,
        <= 10.0 => 3,
        _ => null
    };

    /// <summary>Classe da Tabela 2 do instrumento: a pior entre a da direção e a da distância; null se fora da tabela.</summary>
    public int? ClasseNbr2021
    {
        get
        {
            int? direcao = ClasseDaDirecao(DesvioDirecaoSegundos);
            int? linear = (LinearConstanteMm, LinearPpm) switch
            {
                ( <= 1.0, <= 1.0) => 1,
                ( <= 2.0, <= 2.0) => 2,
                ( <= 3.0, <= 3.0) => 3,
                _ => null
            };
            return direcao is null || linear is null ? null : Math.Max(direcao.Value, linear.Value);
        }
    }

    /// <summary>
    /// Precisão nominal linear de uma distância, PNlin = a + b·D (mm), soma direta como no exemplo E.2 da NBR 13133:2021.
    /// O exemplo C.2 da mesma norma soma em quadratura (√(a² + (b·D)²)); a soma direta dá σ igual ou maior (lado seguro).
    /// </summary>
    public double PrecisaoNominalLinearMm(double distanciaMetros) =>
        LinearConstanteMm + LinearPpm * distanciaMetros / 1000.0;

    /// <summary>
    /// Aviso quando o instrumento é menos preciso que a precisão exigida para a poligonal (p de 5.6.6),
    /// por exemplo uma estação de 10″ numa PP, que pede 5″ (Tabela 4 e 5.2.2). Null quando é compatível.
    /// </summary>
    public string? AvisoCompatibilidade(ParametrosTolerancia? tolerancias)
    {
        if (tolerancias is null) return null;
        double p = tolerancias.PrecisaoInstrumentoP;
        if (DesvioDirecaoSegundos <= p + 1e-9) return null;
        return string.Format(CultureInfo.InvariantCulture,
            "O instrumento informado ({0:0.#}\" na direção) é menos preciso que o exigido para esta poligonal (p = {1:0.#}\", NBR 13133:2021 5.6.6 e Tabela 4). " +
            "As tolerâncias não mudam, mas o levantamento pode não alcançá-las.",
            DesvioDirecaoSegundos, p);
    }

    /// <summary>Descrição curta para o relatório (o que foi usado e de onde veio).</summary>
    public string Descricao
    {
        get
        {
            string valores = string.Format(CultureInfo.InvariantCulture,
                "direção {0:0.##}\"; distância {1:0.##} mm + {2:0.##} ppm; compensador {3:0.##}\"; centragem instrumento {4:0.##} mm, refletor {5:0.##} mm",
                DesvioDirecaoSegundos, LinearConstanteMm, LinearPpm, CompensadorSegundos, CentragemInstrumentoMm, CentragemRefletorMm);
            string origem = Origem switch
            {
                OrigemPerfilInstrumentoEnum.NominalNaoInformado =>
                    $"perfil nominal da classe {ClasseNbr2021?.ToString(CultureInfo.InvariantCulture) ?? "?"} (instrumento não informado)",
                OrigemPerfilInstrumentoEnum.NbrClasse1 => "NBR 13133:2021 Tabela 2, classe 1",
                OrigemPerfilInstrumentoEnum.NbrClasse2 => "NBR 13133:2021 Tabela 2, classe 2",
                OrigemPerfilInstrumentoEnum.NbrClasse3 => "NBR 13133:2021 Tabela 2, classe 3",
                _ => string.IsNullOrWhiteSpace(NomeInstrumento) ? "ficha técnica informada pelo usuário" : $"ficha técnica: {NomeInstrumento}"
            };
            return $"{origem} — {valores}";
        }
    }

    /// <summary>Confere os valores: todos finitos; desvios de direção e distância positivos; os demais, não negativos.</summary>
    /// <exception cref="ArgumentException">Valor inválido, com o nome do campo.</exception>
    public PerfilInstrumento Validar()
    {
        Exigir(DesvioDirecaoSegundos, "Desvio-padrão da direção", positivo: true);
        Exigir(LinearConstanteMm, "Desvio-padrão linear (parte constante)", positivo: true);
        Exigir(LinearPpm, "Desvio-padrão linear (ppm)", positivo: false);
        Exigir(CompensadorSegundos, "Compensador", positivo: false);
        Exigir(CentragemInstrumentoMm, "Centragem do instrumento", positivo: false);
        Exigir(CentragemRefletorMm, "Centragem do refletor", positivo: false);
        Exigir(AlturaInstrumentoMm, "Altura do instrumento", positivo: false);
        Exigir(AlturaSinalMm, "Altura do sinal", positivo: false);
        return this;
    }

    private static void Exigir(double valor, string campo, bool positivo)
    {
        if (!double.IsFinite(valor) || valor < 0 || (positivo && valor == 0))
        {
            throw new ArgumentException(positivo
                ? $"Perfil do instrumento: '{campo}' deve ser maior que zero (valor: {valor.ToString(CultureInfo.InvariantCulture)})."
                : $"Perfil do instrumento: '{campo}' não pode ser negativo (valor: {valor.ToString(CultureInfo.InvariantCulture)}).");
        }
    }
}
