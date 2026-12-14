using System.Globalization;
using System.Text;
using TopoGente.Core.Entities;
using TopoGente.Core.Interfaces;
using TopoGente.Core.Services;
using TopoGente.PresentationCore.Tolerances;
using TopoGente.PresentationCore.Units;

namespace TopoGente.PresentationCore.Relatorio;

/// <summary>Dados de entrada do relatório da poligonal. Tudo o que o texto mostra vem daqui: nada é lido da tela.</summary>
public sealed record DadosRelatorioPoligonal
{
    public required RelatorioQA Relatorio { get; init; }
    public string NomeArquivo { get; init; } = string.Empty;
    public TipoCenarioPoligonal Cenario { get; init; } = TipoCenarioPoligonal.Fechada;

    /// <summary>Mensagens do cálculo (reprovação e avisos das condições da norma), como vieram do processamento.</summary>
    public IReadOnlyList<string> MensagensCalculo { get; init; } = Array.Empty<string>();

    public int TotalPontos { get; init; }
    public int TotalTriangulosMdt { get; init; }
    public double? CotaMinima { get; init; }
    public double? CotaMaxima { get; init; }

    public UnidadeLinearEnum UnidadeLinear { get; init; } = UnidadeLinearEnum.Milimetros;
    public UnidadeAngularEnum UnidadeAngular { get; init; } = UnidadeAngularEnum.Segundos;
}

/// <summary>
/// Monta o relatório de cálculo e conformidade da poligonal num único lugar (antes o início era montado na
/// ViewModel e os capítulos no Core, com vocabulário e largura diferentes).
/// Ordem (revelação progressiva): resultado → fechamentos → o que conferir → tolerâncias usadas → capítulos de detalhe.
/// O resultado é derivado do <see cref="RelatorioQA"/>, a mesma decisão do motor, e não do texto da barra de status.
/// </summary>
public sealed class FormatadorRelatorioPoligonal
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly string Regua = new('=', FormatadorMemorialPericialService.LarguraRelatorio);

    private readonly IFormatadorMemorialPericialService _capitulos;

    public FormatadorRelatorioPoligonal(IFormatadorMemorialPericialService? capitulos = null)
    {
        _capitulos = capitulos ?? new FormatadorMemorialPericialService();
    }

    public string Formatar(DadosRelatorioPoligonal dados)
    {
        ArgumentNullException.ThrowIfNull(dados);
        var rel = dados.Relatorio;
        var tol = rel.ToleranciasAplicadas ?? ParametrosTolerancia.Padrao;
        var linear = ApresentacaoFechamentoLinear.Criar(rel, dados.UnidadeLinear);
        bool temFechamento = dados.Cenario != TipoCenarioPoligonal.AbertaOrientada;

        var sb = new StringBuilder();
        sb.AppendLine(Regua);
        sb.AppendLine("RELATÓRIO DE CÁLCULO E CONFORMIDADE DA POLIGONAL");
        sb.AppendLine(Regua);
        sb.AppendLine($"RESULTADO: {Veredito(dados, rel, linear)}");
        sb.AppendLine($"Norma: {NomeNorma(tol)} · Classe: {NomeClasse(tol)}");
        sb.AppendLine($"Caderneta: {dados.NomeArquivo} · Emitido em {rel.GeradoEm.ToString("dd/MM/yyyy HH:mm", Inv)}");
        sb.AppendLine();

        if (temFechamento)
        {
            FormatarFechamentos(sb, dados, rel, tol, linear);
        }
        else
        {
            sb.AppendLine("Poligonal aberta: não há ponto de chegada conhecido, então os erros de fechamento não podem ser medidos");
            sb.AppendLine("e as coordenadas não são conferidas nem compensadas.");
            sb.AppendLine();
        }

        FormatarParaConferir(sb, dados, rel);
        FormatarMensagensCalculo(sb, dados);

        if (temFechamento)
        {
            FormatarToleranciasUsadas(sb, dados, rel, tol, linear);
        }

        if (rel.MemorialRastreabilidade != null)
        {
            sb.AppendLine(_capitulos.FormatarMemorialCompleto(rel.MemorialRastreabilidade).TrimEnd());
            sb.AppendLine();
        }

        FormatarConferencias(sb, rel);
        FormatarMdt(sb, dados);
        sb.AppendLine(Regua);
        return sb.ToString();
    }

    // ------------------------------------------------------------------ resultado

    private static string Veredito(DadosRelatorioPoligonal dados, RelatorioQA rel, ApresentacaoFechamentoLinear linear)
    {
        if (dados.Cenario == TipoCenarioPoligonal.AbertaOrientada)
        {
            return "SEM VERIFICAÇÃO — poligonal aberta (coordenadas não conferidas)";
        }

        bool angular = rel.AngularConforme;
        bool linearOk = LinearDentro(rel, linear);
        bool altimetrico = rel.AltimetricoConforme;

        if (dados.Cenario == TipoCenarioPoligonal.VerificacaoLinhaBase)
        {
            return angular && linearOk
                ? "LINHA DE BASE DENTRO DA TOLERÂNCIA"
                : "LINHA DE BASE FORA DA TOLERÂNCIA — verifique as observações e as coordenadas dos marcos";
        }

        if (!angular) return "REPROVADO — erro de fechamento angular fora da tolerância; poligonal não compensada";
        if (!linearOk) return "REPROVADO — erro de fechamento linear fora da tolerância; poligonal não compensada";
        if (!altimetrico) return "REPROVADO NA ALTIMETRIA — planimetria compensada; cotas não compensadas";
        return "APROVADO — poligonal compensada";
    }

    private static bool LinearDentro(RelatorioQA rel, ApresentacaoFechamentoLinear linear) =>
        linear.CriterioRelativoUnico
            ? linear.Situacao is SituacaoFechamentoLinear.Aprovado or SituacaoFechamentoLinear.DiagnosticoDentroDoLimite
            : rel.AprovadoLinearGeral;

    // ------------------------------------------------------------------ fechamentos

    private static void FormatarFechamentos(StringBuilder sb, DadosRelatorioPoligonal dados, RelatorioQA rel,
        ParametrosTolerancia tol, ApresentacaoFechamentoLinear linear)
    {
        sb.AppendLine("ERROS DE FECHAMENTO");
        sb.AppendLine($"  {"",-26}{"Erro",-14}{"Tolerância",-14}Situação");

        string erroAng = FormatadorUnidades.FormatarAngular(rel.ErroAngular, dados.UnidadeAngular, 2);
        string tolAng = FormatadorUnidades.FormatarAngular(rel.ToleranciaAngularAdmissivel, dados.UnidadeAngular, 2);
        sb.AppendLine($"  {"Angular",-26}{erroAng,-14}{tolAng,-14}{Situacao(rel.AngularConforme)}");

        if (linear.CriterioRelativoUnico)
        {
            if (linear.PossuiValores)
            {
                string situacaoLinear = linear.EhDiagnostico
                    ? $"{Situacao(LinearDentro(rel, linear))} (só diagnóstico: a poligonal não foi compensada)"
                    : Situacao(LinearDentro(rel, linear));
                sb.AppendLine($"  {"Linear",-26}{linear.ErroTexto,-14}{linear.LimiteTexto,-14}{situacaoLinear}");
                sb.AppendLine($"  {"",-26}precisão {linear.RazaoObtidaTexto} (mínimo exigido {linear.RazaoReferencia})");
            }
            else
            {
                sb.AppendLine($"  {"Linear",-26}{linear.NotaSituacao}");
            }
        }
        else
        {
            string erroLin = FormatadorUnidades.FormatarLinear(rel.ErroLinear, dados.UnidadeLinear);
            string tolLin = FormatadorUnidades.FormatarLinear(rel.ToleranciaLinearAbsolutaMetros, dados.UnidadeLinear);
            sb.AppendLine($"  {"Linear",-26}{erroLin,-14}{tolLin,-14}{Situacao(rel.AprovadoAbsoluto)}");
            string pObtida = rel.PrecisaoLinearObtidaDenominador > 0
                ? ApresentacaoFechamentoLinear.FormatarRazao((long)Math.Round(rel.PrecisaoLinearObtidaDenominador))
                : "erro nulo";
            sb.AppendLine($"  {"Precisão",-26}{pObtida,-14}{ApresentacaoFechamentoLinear.FormatarRazao(tol.DenominadorPrecisaoLinear),-14}{Situacao(rel.AprovadoRelativo)}");
        }

        string erroAlt = FormatadorUnidades.FormatarLinear(rel.ErroAltimetrico, dados.UnidadeLinear);
        string tolAlt = FormatadorUnidades.FormatarLinear(rel.ToleranciaAltimetricaAdmissivel, dados.UnidadeLinear);
        sb.AppendLine($"  {"Altimétrico (cota)",-26}{erroAlt,-14}{tolAlt,-14}{Situacao(rel.AltimetricoConforme)}");

        var partes = new List<string>();
        if (rel.PerimetroMetros > 0) partes.Add($"perímetro L = {rel.PerimetroMetros.ToString("F2", Inv)} m");
        if (rel.NumeroEstacoesAngulares > 0)
        {
            int lances = rel.MemorialRastreabilidade?.Lances?.Lances?.Count ?? 0;
            partes.Add(lances > 0 && rel.NumeroEstacoesAngulares == lances + 1
                ? $"n = {rel.NumeroEstacoesAngulares} ângulos medidos: {lances} nos vértices + o de fechamento na reocupação"
                : $"n = {rel.NumeroEstacoesAngulares} ângulos medidos");
        }
        if (partes.Count > 0) sb.AppendLine($"  ({string.Join("; ", partes)})");
        sb.AppendLine();
    }

    // ------------------------------------------------------------------ o que conferir

    private static void FormatarParaConferir(StringBuilder sb, DadosRelatorioPoligonal dados, RelatorioQA rel)
    {
        var itens = (rel.Checks ?? new List<EventoQACheck>())
            .Where(c => c.SemCoordenadaConhecida || c.ExcedeuDeltaXY || c.ExcedeuDeltaZ)
            .Select(c => DescreverItemParaConferir(c, rel))
            .ToList();

        if (itens.Count == 0)
        {
            sb.AppendLine(rel.Checks is { Count: > 0 }
                ? $"CONFERÊNCIAS: todas as {rel.Checks.Count} dentro da tolerância (detalhes em 4. Conferências)."
                : "CONFERÊNCIAS: nenhuma conferência de ré, ponto de controle ou ponto visado duas vezes nesta caderneta.");
            sb.AppendLine();
            return;
        }

        sb.AppendLine("PARA CONFERIR (não muda o resultado acima; as tolerâncias de conferência são do projeto, não da NBR)");
        foreach (var item in itens)
        {
            var linhas = item.Split('\n');
            sb.AppendLine($"  ATENÇÃO: {linhas[0]}");
            for (int i = 1; i < linhas.Length; i++)
            {
                sb.AppendLine($"           {linhas[i]}");
            }
        }
        sb.AppendLine();
    }

    private static string DescreverItemParaConferir(EventoQACheck c, RelatorioQA rel)
    {
        string tolH = Mm(rel.ToleranciaCheckDeltaXY);
        string tolZ = Mm(rel.ToleranciaCheckDeltaZ);
        string cota = c.ExcedeuDeltaZ && c.DeltaZ is double dz
            ? $" A cota difere em {Mm(dz)} (tolerância {tolZ})."
            : string.Empty;

        if (c.SemCoordenadaConhecida)
        {
            return $"ponto de controle '{c.TargetPoint}' sem coordenada conhecida: a conferência não foi feita.";
        }

        switch (c.Tipo)
        {
            case TipoConferenciaQa.ConferenciaRe:
                string distancia = c.ExcedeuDeltaXY && c.DistanciaMedidaMetros is double med && c.DistanciaCalculadaMetros is double calc
                    ? $"a distância medida ({med.ToString("F3", Inv)} m) difere da calculada pelas coordenadas ({calc.ToString("F3", Inv)} m) em {Mm(c.DeltaXY ?? 0)} (tolerância {tolH})."
                    : "a distância medida confere com a calculada pelas coordenadas.";
                return $"conferência da ré {c.EstacaoOcupada} → {c.TargetPoint}: {distancia}{cota}\n" +
                       $"Verifique a coordenada de '{c.TargetPoint}' e a medição da ré. Se a coordenada de '{c.TargetPoint}' estiver errada,\n" +
                       "o azimute de partida e a orientação de toda a poligonal também estarão.";

            case TipoConferenciaQa.DuplaVisada:
                // O sistema só sabe que há dois pontos com o mesmo nome; não afirma qual é o caso.
                string posicao = c.ExcedeuDeltaXY ? $"estão a {Mm(c.DeltaXY ?? 0)} um do outro (tolerância {tolH})." : "estão na mesma posição.";
                return $"dois pontos com o nome '{c.TargetPoint}' (o 2º visado de '{c.EstacaoOcupada}') {posicao}{cota}\n" +
                       "Se forem pontos diferentes, renomeie um deles na caderneta: hoje só o 1º entra no MDT e no desenho.\n" +
                       "Se for o mesmo ponto, uma das visadas tem erro (ponto trocado, altura do prisma ou digitação).";

            default:
                string ctrl = c.ExcedeuDeltaXY ? $"a posição calculada difere da conhecida em {Mm(c.DeltaXY ?? 0)} (tolerância {tolH})." : "a posição confere.";
                return $"ponto de controle '{c.TargetPoint}' visado de '{c.EstacaoOcupada}': {ctrl}{cota}";
        }
    }

    private static void FormatarMensagensCalculo(StringBuilder sb, DadosRelatorioPoligonal dados)
    {
        var mensagens = dados.MensagensCalculo.Where(m => !string.IsNullOrWhiteSpace(m)).ToList();
        if (mensagens.Count == 0) return;

        sb.AppendLine("MENSAGENS DO CÁLCULO");
        foreach (var m in mensagens)
        {
            sb.AppendLine($"  - {m}");
        }
        sb.AppendLine();
    }

    // ------------------------------------------------------------------ tolerâncias usadas

    private static void FormatarToleranciasUsadas(StringBuilder sb, DadosRelatorioPoligonal dados, RelatorioQA rel, ParametrosTolerancia tol, ApresentacaoFechamentoLinear linear)
    {
        string n = rel.NumeroEstacoesAngulares > 0 ? rel.NumeroEstacoesAngulares.ToString(Inv) : "n";
        string lKm = rel.PerimetroMetros > 0 ? (rel.PerimetroMetros / 1000.0).ToString("0.#####", Inv) : "L";

        // Mesmos valores e mesma unidade da tabela de erros: nada de 37.46 mm lá e 37.5 mm aqui.
        string tolLinTexto = FormatadorUnidades.FormatarLinear(rel.ToleranciaLinearAbsolutaMetros, dados.UnidadeLinear);
        string tolAltTexto = FormatadorUnidades.FormatarLinear(rel.ToleranciaAltimetricaAdmissivel, dados.UnidadeLinear);
        string tolAngTexto = FormatadorUnidades.FormatarAngular(rel.ToleranciaAngularAdmissivel, dados.UnidadeAngular, 2);

        sb.AppendLine($"TOLERÂNCIAS USADAS — {NomeNorma(tol)}, {NomeClasse(tol)}");
        if (tol.EdicaoNorma == EdicaoNorma13133Enum.Nbr13133_1994)
        {
            sb.AppendLine($"  Angular:     Ta = b · √n + Ca = {Num(tol.CoeficienteAngularB)}\" · √{n} + {Num(tol.TermoCentragemCa)}\" = {tolAngTexto}");
            sb.AppendLine($"  Linear:      T = c + d · √L(km) = {Num(tol.ErroLinearConstanteC)} m + {Num(tol.CoeficienteLinearD)} m · √{lKm} = {tolLinTexto}; precisão mínima 1:{tol.DenominadorPrecisaoLinear}");
        }
        else
        {
            sb.AppendLine($"  Angular:     Ta = 3 · p · √n + Ca = 3 · {Num(tol.PrecisaoInstrumentoP)}\" · √{n} + {Num(tol.TermoCentragemCa)}\" = {tolAngTexto}   (item 5.6.6 a)");
            if (linear.PossuiValores)
            {
                sb.AppendLine($"  Linear:      L / {ApresentacaoFechamentoLinear.FormatarMilhar(linear.DenominadorAplicado)} = {linear.ComprimentoTexto} / {ApresentacaoFechamentoLinear.FormatarMilhar(linear.DenominadorAplicado)} = {linear.LimiteTexto}   (itens 5.6.5 b e 5.6.6 b)");
                sb.AppendLine(linear.EhDiagnostico
                    ? "               como o angular reprovou, não houve correção angular: o erro linear acima é o da poligonal sem correção"
                    : "               o erro linear é medido depois da correção angular");
            }
        }
        sb.AppendLine($"  Altimétrica: Tz = C · √L(km) = {Num(tol.C)} mm · √{lKm} = {tolAltTexto}   (Tabela 6)");
        sb.AppendLine($"  Conferências (definidas no projeto): horizontal {Mm(rel.ToleranciaCheckDeltaXY)}, cota {Mm(rel.ToleranciaCheckDeltaZ)}");
        sb.AppendLine();
    }

    // ------------------------------------------------------------------ capítulos 4 e 5

    private static void FormatarConferencias(StringBuilder sb, RelatorioQA rel)
    {
        sb.AppendLine(Regua);
        sb.AppendLine("4. CONFERÊNCIAS");
        sb.AppendLine(Regua);
        sb.AppendLine($"Tolerâncias do projeto (não da NBR): horizontal {Mm(rel.ToleranciaCheckDeltaXY)}, cota {Mm(rel.ToleranciaCheckDeltaZ)}.");
        sb.AppendLine("Na conferência da ré, a diferença horizontal é entre a DISTÂNCIA medida até a ré e a calculada pelas coordenadas.");
        sb.AppendLine("Nos pontos de controle, é a distância entre a posição calculada e a conhecida; nos nomes repetidos, entre os dois pontos.");
        sb.AppendLine();

        if (rel.Checks == null || rel.Checks.Count == 0)
        {
            sb.AppendLine("  (Nenhuma conferência nesta caderneta.)");
            sb.AppendLine();
            return;
        }

        const string borda = "+----------------------+----------+----------+--------------------+--------------------+------------------------+";
        sb.AppendLine(borda);
        sb.AppendLine("| Conferência          | Ponto    | Estação  | Dif. horizontal mm | Dif. de cota mm    | Situação               |");
        sb.AppendLine(borda);
        foreach (var c in rel.Checks)
        {
            string tipo = c.Tipo switch
            {
                TipoConferenciaQa.ConferenciaRe => "Ré (distância)",
                TipoConferenciaQa.DuplaVisada => "Nome repetido",
                _ => "Ponto de controle"
            };
            string dh = c.DeltaXY is double h ? (h * 1000.0).ToString("F1", Inv) : "---";
            string dz = c.DeltaZ is double z ? (z * 1000.0).ToString("F1", Inv) : "---";
            string situacao = c.SemCoordenadaConhecida ? "não feita"
                : (c.ExcedeuDeltaXY || c.ExcedeuDeltaZ) ? "ATENÇÃO: fora" : "dentro";
            sb.AppendLine($"| {tipo,-20} | {Truncar(c.TargetPoint, 8),-8} | {Truncar(c.EstacaoOcupada, 8),-8} | {dh,18} | {dz,18} | {situacao,-22} |");
        }
        sb.AppendLine(borda);
        sb.AppendLine();
    }

    private static void FormatarMdt(StringBuilder sb, DadosRelatorioPoligonal dados)
    {
        sb.AppendLine(Regua);
        sb.AppendLine("5. MODELO DO TERRENO (MDT)");
        sb.AppendLine(Regua);
        sb.AppendLine($"  Pontos do levantamento:              {dados.TotalPontos}");
        sb.AppendLine(dados.TotalTriangulosMdt > 0
            ? $"  Triângulos do MDT:                   {dados.TotalTriangulosMdt}"
            : "  Triângulos do MDT:                   MDT não gerado");
        if (dados.CotaMinima is double min && dados.CotaMaxima is double max)
        {
            sb.AppendLine($"  Menor cota:                          {min.ToString("F3", Inv)} m");
            sb.AppendLine($"  Maior cota:                          {max.ToString("F3", Inv)} m");
            sb.AppendLine($"  Diferença entre maior e menor cota:  {(max - min).ToString("F3", Inv)} m");
        }
    }

    // ------------------------------------------------------------------ utilitários

    private static string Situacao(bool dentro) => dentro ? "dentro" : "FORA";

    /// <summary>Até 1 m em milímetros; acima, em metros (41.207 m em vez de 41206.8 mm).</summary>
    private static string Mm(double metros) => Math.Abs(metros) >= 1.0
        ? $"{metros.ToString("F3", Inv)} m"
        : $"{(metros * 1000.0).ToString("0.#", Inv)} mm";

    private static string Num(double v) => v.ToString("0.####", Inv);

    private static string NomeNorma(ParametrosTolerancia tol) => tol.EdicaoNorma switch
    {
        EdicaoNorma13133Enum.Nbr13133_1994 => "NBR 13133:1994",
        EdicaoNorma13133Enum.Personalizado => "personalizada, com base na NBR 13133:2021",
        _ => "NBR 13133:2021"
    };

    private static string NomeClasse(ParametrosTolerancia tol) =>
        ToleranciaInfoHelper.ObterInfo(tol.Preset)?.NomeExibicao ?? tol.Preset.ToString();

    private static string Truncar(string? texto, int limite)
    {
        if (string.IsNullOrEmpty(texto)) return string.Empty;
        return texto.Length <= limite ? texto : texto[..(limite - 1)] + "…";
    }
}
