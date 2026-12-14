using System.Globalization;
using TopoGente.Core.Entities;
using TopoGente.PresentationCore.Units;

namespace TopoGente.PresentationCore.Tolerances;

/// <summary>
/// Estado de apresentação do julgamento do fechamento linear.
/// </summary>
public enum SituacaoFechamentoLinear
{
    /// <summary>Nenhum laudo calculado ainda (motor não processou a poligonal).</summary>
    Pendente,

    /// <summary>Laudo existe, mas não há caminhamento (L &lt;= 0) para avaliar o fechamento.</summary>
    Indisponivel,

    /// <summary>Fechamento avaliado e dentro do limite.</summary>
    Aprovado,

    /// <summary>Fechamento avaliado e fora do limite.</summary>
    Reprovado,

    /// <summary>Fechamento calculado apenas para diagnóstico (falha angular: poligonal sem compensação), dentro do limite.</summary>
    DiagnosticoDentroDoLimite,

    /// <summary>Fechamento calculado apenas para diagnóstico (falha angular: poligonal sem compensação), fora do limite.</summary>
    DiagnosticoForaDoLimite
}

/// <summary>
/// Modelo de apresentação (puro, sem WPF) do critério de fechamento linear, compartilhado pela aba
/// "Fechamento e Tolerâncias" e pelo laudo TXT. Não recalcula a aprovação: a decisão vem sempre do
/// <see cref="RelatorioQA"/> gerado pelo motor (estratégia normativa da edição selecionada).
/// </summary>
/// <remarks>
/// NBR 13133:2021 — 5.6.5 b) exige a comparação do erro relativo de fechamento linear após a compensação
/// angular com a tolerância; 5.6.6 b) fixa a tolerância mínima de 1:12 000 (ou outra acordada entre as partes).
/// O limite em comprimento (L / P) é apenas a forma equivalente usada pelo motor (e ≤ L/P ⇔ e/L ≤ 1/P).
/// </remarks>
public sealed record ApresentacaoFechamentoLinear
{
    /// <summary>Denominador usado pela estratégia quando o configurado é inválido (&lt;= 0). Espelha ToleranciaNbr2021Strategy.</summary>
    internal const int DenominadorPadraoNbr2021 = 12000;

    public SituacaoFechamentoLinear Situacao { get; init; }

    /// <summary>True quando a edição aplica um único critério (relativo): NBR 2021 e Personalizado.</summary>
    public bool CriterioRelativoUnico { get; init; }

    public string Rotulo { get; init; } = string.Empty;
    public int DenominadorAplicado { get; init; }
    public string RazaoReferencia { get; init; } = string.Empty;
    public string ErroTexto { get; init; } = "—";
    public string LimiteTexto { get; init; } = "—";
    public string ComprimentoTexto { get; init; } = "—";
    public string RazaoObtidaTexto { get; init; } = "—";
    public string Explicacao { get; init; } = string.Empty;
    public string StatusTela { get; init; } = string.Empty;
    public string StatusLaudo { get; init; } = string.Empty;
    public string NotaSituacao { get; init; } = string.Empty;

    public bool EhDiagnostico => Situacao is SituacaoFechamentoLinear.DiagnosticoDentroDoLimite or SituacaoFechamentoLinear.DiagnosticoForaDoLimite;
    public bool PossuiValores => Situacao is not (SituacaoFechamentoLinear.Pendente or SituacaoFechamentoLinear.Indisponivel);
    public bool PossuiNota => !string.IsNullOrEmpty(NotaSituacao);
    public bool PossuiExplicacao => !string.IsNullOrEmpty(Explicacao);

    public const string RotuloCriterioRelativo = "Fechamento linear relativo";

    private const string NotaDiagnostico =
        "O erro angular excedeu a tolerância: o ajustamento não foi executado e a poligonal ficou sem compensação " +
        "(NBR 13133:2021, 5.6.4 e 5.6.5). O fechamento linear exibido é apenas diagnóstico.";

    public static ApresentacaoFechamentoLinear Criar(RelatorioQA? relatorio, UnidadeLinearEnum unidade)
    {
        var tol = relatorio?.ToleranciasAplicadas;
        bool relativoUnico = tol == null || tol.EdicaoNorma != EdicaoNorma13133Enum.Nbr13133_1994;
        int denom = tol != null && tol.DenominadorPrecisaoLinear > 0 ? tol.DenominadorPrecisaoLinear : DenominadorPadraoNbr2021;
        string razaoRef = FormatarRazao(denom);
        string rotulo = relativoUnico ? RotuloCriterioRelativo : "Linear (Plani)";

        if (relatorio == null)
        {
            return new ApresentacaoFechamentoLinear
            {
                Situacao = SituacaoFechamentoLinear.Pendente,
                CriterioRelativoUnico = relativoUnico,
                Rotulo = rotulo,
                DenominadorAplicado = denom,
                RazaoReferencia = razaoRef,
                StatusTela = "[PENDENTE]",
                StatusLaudo = "PENDENTE",
                NotaSituacao = "Fechamento ainda não calculado: processe a poligonal para avaliar."
            };
        }

        double limite = relatorio.ToleranciaLinearAdmissivel;
        if (limite <= 0.0)
        {
            return new ApresentacaoFechamentoLinear
            {
                Situacao = SituacaoFechamentoLinear.Indisponivel,
                CriterioRelativoUnico = relativoUnico,
                Rotulo = rotulo,
                DenominadorAplicado = denom,
                RazaoReferencia = razaoRef,
                StatusTela = "[INDISPONÍVEL]",
                StatusLaudo = "INDISPONÍVEL",
                NotaSituacao = "Resultado indisponível: não há comprimento de caminhamento para avaliar o fechamento linear."
            };
        }

        // Decisão do motor: no critério relativo único (2021/Personalizado) é AprovadoRelativo; no legado 1994, o modo configurado (Geral).
        bool aprovado = relativoUnico ? relatorio.AprovadoRelativo : relatorio.AprovadoLinearGeral;
        bool angularReprovado = !relatorio.AngularConforme ||
            (relatorio.MemorialRastreabilidade?.Ajustamento is { ToleranciaAngularSegundos: > 0, AngularAprovado: false });

        SituacaoFechamentoLinear situacao = (angularReprovado, aprovado) switch
        {
            (true, true) => SituacaoFechamentoLinear.DiagnosticoDentroDoLimite,
            (true, false) => SituacaoFechamentoLinear.DiagnosticoForaDoLimite,
            (false, true) => SituacaoFechamentoLinear.Aprovado,
            _ => SituacaoFechamentoLinear.Reprovado
        };

        // L derivado apenas para exibição (o motor já forneceu o limite L/P); não participa da decisão.
        double comprimento = relativoUnico ? limite * denom : 0.0;
        // Erro e limite com o mesmo número de casas (6.20 mm e 8.12 mm, nunca 6.2 mm ao lado de 8.12 mm).
        int casas = CasasDecimais(unidade);
        string limiteTexto = FormatadorUnidades.FormatarLinear(limite, unidade, casas);
        string comprimentoTexto = comprimento > 0 ? $"{comprimento.ToString("F2", CultureInfo.InvariantCulture)} m" : "—";
        double pObtido = relatorio.PrecisaoLinearObtidaDenominador;
        string razaoObtida = pObtido > 0 ? FormatarRazao((long)Math.Round(pObtido, MidpointRounding.AwayFromZero)) : "erro nulo";

        string explicacao = relativoUnico
            ? $"Razão de referência {razaoRef}: limite = L / {FormatarMilhar(denom)} = {comprimentoTexto} / {FormatarMilhar(denom)} = {limiteTexto}."
            : string.Empty;

        return new ApresentacaoFechamentoLinear
        {
            Situacao = situacao,
            CriterioRelativoUnico = relativoUnico,
            Rotulo = rotulo,
            DenominadorAplicado = denom,
            RazaoReferencia = razaoRef,
            ErroTexto = FormatadorUnidades.FormatarLinear(relatorio.ErroLinear, unidade, casas),
            LimiteTexto = limiteTexto,
            ComprimentoTexto = comprimentoTexto,
            RazaoObtidaTexto = razaoObtida,
            Explicacao = explicacao,
            StatusTela = situacao switch
            {
                SituacaoFechamentoLinear.Aprovado => "[OK]",
                SituacaoFechamentoLinear.Reprovado => "[REPROVADO]",
                SituacaoFechamentoLinear.DiagnosticoDentroDoLimite => "[DIAGNÓSTICO: DENTRO DO LIMITE]",
                _ => "[DIAGNÓSTICO: REPROVADO]"
            },
            StatusLaudo = situacao switch
            {
                SituacaoFechamentoLinear.Aprovado => "CONFORME",
                SituacaoFechamentoLinear.Reprovado => "REPROVADO",
                SituacaoFechamentoLinear.DiagnosticoDentroDoLimite => "DENTRO DO LIMITE (DIAGNÓSTICO – POLIGONAL SEM COMPENSAÇÃO)",
                _ => "REPROVADO (DIAGNÓSTICO – POLIGONAL SEM COMPENSAÇÃO)"
            },
            NotaSituacao = angularReprovado ? NotaDiagnostico : string.Empty
        };
    }

    /// <summary>
    /// Linhas do bloco de fechamento linear do laudo TXT para o critério relativo único (NBR 2021 / Personalizado).
    /// </summary>
    public IReadOnlyList<string> GerarLinhasLaudo()
    {
        var linhas = new List<string>
        {
            $"  - {Rotulo} (razão de referência {RazaoReferencia}):"
        };

        if (PossuiValores)
        {
            linhas.Add($"      Erro linear de fechamento:  {ErroTexto}");
            linhas.Add($"      Limite (L / {FormatarMilhar(DenominadorAplicado)}):        {LimiteTexto}  [L = {ComprimentoTexto}]");
            linhas.Add($"      Razão obtida:               {RazaoObtidaTexto}");
        }

        linhas.Add($"      Status:                     {StatusLaudo}");
        if (PossuiNota)
        {
            linhas.Add($"      Observação: {NotaSituacao}");
        }

        return linhas;
    }

    /// <summary>Formata uma razão 1:P com espaço como separador de milhar (ex.: 1:12 000).</summary>
    public static string FormatarRazao(long denominador) => $"1:{FormatarMilhar(denominador)}";

    public static string FormatarMilhar(long valor)
    {
        var nfi = new NumberFormatInfo { NumberGroupSeparator = " ", NumberGroupSizes = new[] { 3 } };
        return valor.ToString("#,0", nfi);
    }

    /// <summary>Casas decimais dos textos lineares: mm com 2, cm com 3, m com 4 (todas ≈ 0,01 mm).</summary>
    public static int CasasDecimais(UnidadeLinearEnum unidade) => unidade switch
    {
        UnidadeLinearEnum.Milimetros => 2,
        UnidadeLinearEnum.Centimetros => 3,
        _ => 4
    };
}
