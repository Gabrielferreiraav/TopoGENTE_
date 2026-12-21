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

    /// <summary>Vértices que entraram no MDT (0 se não gerado).</summary>
    public int TotalVerticesMdt { get; init; }

    /// <summary>Pontos deixados fora do MDT por terem sido medidos duas vezes (só a 1ª medida entra).</summary>
    public int MedidosDuasVezesForaDoMdt { get; init; }

    /// <summary>Outros pontos fora do MDT: coincidentes com um ponto já usado (ex.: reocupação da partida).</summary>
    public int CoincidentesForaDoMdt { get; init; }

    /// <summary>Falha registrada na última tentativa de gerar o MDT; nulo se não houve.</summary>
    public FalhaGeracaoMdt? FalhaMdt { get; init; }

    /// <summary>O MDT estava sendo gerado quando o relatório foi montado.</summary>
    public bool MdtEmGeracao { get; init; }
    public double? CotaMinima { get; init; }
    public double? CotaMaxima { get; init; }

    public UnidadeLinearEnum UnidadeLinear { get; init; } = UnidadeLinearEnum.Milimetros;
    public UnidadeAngularEnum UnidadeAngular { get; init; } = UnidadeAngularEnum.Segundos;

    /// <summary>Orientação usada no cálculo (azimute de partida e de onde veio); null se o motor não a informou.</summary>
    public OrientacaoPartida? OrientacaoPartida { get; init; }

    /// <summary>Ângulos medidos em mais de uma série e o valor adotado (D7/D9, 5.2.11).</summary>
    public IReadOnlyList<AnguloCombinadoDto> AngulosCombinados { get; init; } = Array.Empty<AnguloCombinadoDto>();

    /// <summary>Lances medidos mais de uma vez: medições, valor adotado e exclusões (D9).</summary>
    public IReadOnlyList<LanceRedundanteDto> LancesRedundantes { get; init; } = Array.Empty<LanceRedundanteDto>();

    /// <summary>Irradiações com a cota sob suspeita (feitas numa ocupação cujo desnível foi excluído, D9).</summary>
    public int CotasSobSuspeita { get; init; }

    /// <summary>Instrumento usado em campo (D12); null = não informado (o relatório mostra o nominal da classe).</summary>
    public PerfilInstrumento? PerfilInstrumento { get; init; }

    /// <summary>Desvios-padrão dos vértices da rede (5.6.7); null = não calculados.</summary>
    public ResultadoPrecisaoRede? Precisao { get; init; }

    /// <summary>Desvios-padrão das irradiações (5.6.7); null = não calculados.</summary>
    public ResultadoPrecisaoIrradiacoes? PrecisaoIrradiacoes { get; init; }

    /// <summary>T10: situação de cada PS detectada (calculada ou não) e quantos pontos dela entraram no levantamento.</summary>
    public IReadOnlyList<ResumoSecundariaRelatorio> Secundarias { get; init; } = Array.Empty<ResumoSecundariaRelatorio>();
}

/// <summary>Uma linha do bloco POLIGONAIS SECUNDÁRIAS do relatório da PP.</summary>
/// <param name="Situacao">Rótulo de conformidade (calculada) ou o motivo de não estar calculada.</param>
/// <param name="Fechamento">Erros de fechamento da PS calculada; null se não calculada.</param>
public sealed record ResumoSecundariaRelatorio(string Nome, string Sequencia, string Situacao, string? Fechamento, int Vertices, int Irradiacoes);

/// <summary>Falha ao gerar o MDT. <paramref name="ErroInterno"/>: exceção inesperada do programa, não uma regra do terreno.</summary>
public sealed record FalhaGeracaoMdt(bool ErroInterno, string Mensagem);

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
        if (dados.OrientacaoPartida != null)
        {
            sb.AppendLine(TextoOrientacao(dados.OrientacaoPartida));
        }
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
        FormatarSeriesRepetidas(sb, dados);
        FormatarMedicoesRedundantes(sb, dados);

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

    /// <summary>
    /// Linha do cabeçalho que diz em que se apoia a orientação de toda a poligonal (D8): coordenada da ré,
    /// AZ da caderneta ou valor digitado. O azimute 0° digitado é identificado como sistema local.
    /// </summary>
    public static string TextoOrientacao(OrientacaoPartida orientacao)
    {
        string re = string.IsNullOrWhiteSpace(orientacao.NomeRe) ? "ré" : $"'{orientacao.NomeRe}'";
        string az = FormatadorUnidades.FormatarGms(orientacao.AzimuteGraus);
        string origem = orientacao.Origem switch
        {
            OrigemOrientacaoEnum.CoordenadaRe => "calculado pelas coordenadas da partida e da ré",
            OrigemOrientacaoEnum.AzimuteCaderneta => orientacao.LinhaCaderneta is int linha
                ? $"comando AZ da caderneta, linha {linha}"
                : "comando AZ da caderneta",
            OrigemOrientacaoEnum.AzimuteInformado => Math.Abs(orientacao.AzimuteGraus) < 1e-12
                ? "informado pelo usuário: sistema local, sem orientação geográfica"
                : "informado pelo usuário",
            _ => "origem não informada"
        };
        return $"Orientação da partida: azimute até {re} = {az} ({origem})";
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
        int pendentes = ExclusoesPendentes(dados).Count();
        if (pendentes > 0)
            return $"PENDENTE DE CONFIRMAÇÃO — fechamentos dentro da tolerância, mas {pendentes} exclusão(ões) de medição aguardam a decisão do usuário (ver MEDIÇÕES REDUNDANTES)";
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
            string erroLin = Linear(rel.ErroLinear, dados);
            string tolLin = Linear(rel.ToleranciaLinearAbsolutaMetros, dados);
            sb.AppendLine($"  {"Linear",-26}{erroLin,-14}{tolLin,-14}{Situacao(rel.AprovadoAbsoluto)}");
            string pObtida = rel.PrecisaoLinearObtidaDenominador > 0
                ? ApresentacaoFechamentoLinear.FormatarRazao((long)Math.Round(rel.PrecisaoLinearObtidaDenominador))
                : "erro nulo";
            sb.AppendLine($"  {"Precisão",-26}{pObtida,-14}{ApresentacaoFechamentoLinear.FormatarRazao(tol.DenominadorPrecisaoLinear),-14}{Situacao(rel.AprovadoRelativo)}");
        }

        string erroAlt = Linear(rel.ErroAltimetrico, dados);
        string tolAlt = Linear(rel.ToleranciaAltimetricaAdmissivel, dados);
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
        FormatarSecundarias(sb, dados, tol);
    }

    /// <summary>T10: o que aconteceu com cada PS e quantos pontos dela estão no levantamento (cada PS tem relatório próprio).</summary>
    private static void FormatarSecundarias(StringBuilder sb, DadosRelatorioPoligonal dados, ParametrosTolerancia tol)
    {
        if (dados.Secundarias.Count == 0) return;
        sb.AppendLine("POLIGONAIS SECUNDÁRIAS (apoiadas nesta poligonal; cada uma tem relatório próprio)");
        foreach (var ps in dados.Secundarias)
        {
            sb.AppendLine($"  {ps.Nome} ({ps.Sequencia}): {ps.Situacao}");
            if (ps.Fechamento != null) sb.AppendLine($"    {ps.Fechamento}");
            sb.AppendLine(ps.Vertices + ps.Irradiacoes > 0
                ? $"    No levantamento: {ps.Vertices} vértice(s) compensado(s) e {ps.Irradiacoes} irradiação(ões) das estações dela."
                : "    Nenhum ponto dela no levantamento: as irradiações das estações dela não foram calculadas.");
        }
        int pontosPs = dados.Secundarias.Sum(p => p.Vertices + p.Irradiacoes);
        if (pontosPs > 0)
        {
            sb.AppendLine($"  Pontos do levantamento: {dados.TotalPontos - pontosPs} da principal e {pontosPs} das secundárias; os vértices delas");
            sb.AppendLine("  substituem os mesmos pontos irradiados da principal como provisórios.");
        }
        if (tol.Preset == PresetToleranciaEnum.PoligonalSecundariaPS)
        {
            sb.AppendLine("  ATENÇÃO: esta é a poligonal principal da rede (as secundárias acima se apoiam nela), mas foi avaliada com as");
            sb.AppendLine("  tolerâncias de Poligonal Secundária (PS). Confira a classe escolhida em Fechamento e Tolerâncias (NBR 13133:2021, 3.52).");
        }
        sb.AppendLine();
    }

    // ------------------------------------------------------------------ o que conferir

    /// <summary>
    /// Topo do relatório: detalha só o que pode mudar o resultado (ré e pontos de controle, que validam a
    /// orientação e as coordenadas de partida) e resume o resto numa linha que aponta para os blocos do capítulo 4.
    /// </summary>
    private static void FormatarParaConferir(StringBuilder sb, DadosRelatorioPoligonal dados, RelatorioQA rel)
    {
        var checks = rel.Checks ?? new List<EventoQACheck>();
        var detalhados = checks
            .Where(c => EhConferenciaComReferencia(c) && (c.SemCoordenadaConhecida || c.ExcedeuDeltaXY || c.ExcedeuDeltaZ))
            .Select(c => DescreverConferenciaComReferencia(c, rel, dados))
            .ToList();

        int medidosFora = checks.Count(c => c.Tipo == TipoConferenciaQa.DuplaVisada && (c.ExcedeuDeltaXY || c.ExcedeuDeltaZ));
        int nomesEmPontosDiferentes = checks.Count(c => c.Tipo == TipoConferenciaQa.NomeRepetidoPontosDiferentes);
        int paresMesmoLugar = checks.Count(c => c.Tipo == TipoConferenciaQa.PontosNoMesmoLugar);
        var resto = new List<string>();
        if (medidosFora > 0) resto.Add($"{medidosFora} ponto(s) medido(s) duas vezes com diferença fora da tolerância (4.2)");
        if (nomesEmPontosDiferentes > 0) resto.Add($"{nomesEmPontosDiferentes} nome(s) usado(s) em pontos diferentes, para renomear (4.3)");
        if (paresMesmoLugar > 0) resto.Add($"{paresMesmoLugar} par(es) de pontos de nomes diferentes a menos de {Mm(ClassificadorNomesRepetidos.DistanciaPontoDuplicadoMetros)} (4.4)");

        if (detalhados.Count == 0 && resto.Count == 0)
        {
            sb.AppendLine(checks.Count > 0
                ? $"CONFERÊNCIAS: todas as {checks.Count} dentro da tolerância (detalhes em 4. Conferências)."
                : "CONFERÊNCIAS: nenhuma conferência de ré, ponto de controle ou ponto visado duas vezes nesta caderneta.");
            sb.AppendLine();
            return;
        }

        sb.AppendLine("PARA CONFERIR (não muda o resultado acima; as tolerâncias de conferência são do projeto, não da NBR)");
        foreach (var item in detalhados)
        {
            var linhas = item.Split('\n');
            sb.AppendLine($"  ATENÇÃO: {linhas[0]}");
            for (int i = 1; i < linhas.Length; i++)
            {
                sb.AppendLine($"           {linhas[i]}");
            }
        }
        if (resto.Count > 0)
        {
            sb.AppendLine(detalhados.Count > 0 ? "  Também no capítulo 4:" : "  No capítulo 4:");
            foreach (var r in resto) sb.AppendLine($"    - {r}");
        }
        sb.AppendLine();
    }

    private static bool EhConferenciaComReferencia(EventoQACheck c) =>
        c.Tipo is TipoConferenciaQa.ConferenciaRe or TipoConferenciaQa.PontoControle;

    /// <summary>
    /// A medição da conferência da ré é uma das medições repetidas de um lance que o programa apontou como discordante?
    /// (Ex.: na 1ª ocupação de M01, a distância até a ré M00 é também uma medição do lance M00 → M01.)
    /// </summary>
    private static AvaliacaoGrandezaLanceDto? MedicaoDiscordanteDaConferencia(EventoQACheck c, DadosRelatorioPoligonal dados) =>
        dados.LancesRedundantes
            .Where(l => (Mesmo(l.De, c.EstacaoOcupada) && Mesmo(l.Para, c.TargetPoint)) || (Mesmo(l.De, c.TargetPoint) && Mesmo(l.Para, c.EstacaoOcupada)))
            .Select(l => l.DistanciaHorizontal)
            .FirstOrDefault(g => g.ExclusaoProposta is { } m &&
                                 (m.LinhaArquivo == c.LinhaCaderneta || m.LinhaArquivo == c.LinhaCadernetaRelacionada));

    private static bool Mesmo(string? a, string? b) =>
        a != null && b != null && string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    private static string DescreverConferenciaComReferencia(EventoQACheck c, RelatorioQA rel, DadosRelatorioPoligonal dados)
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

        if (c.Tipo == TipoConferenciaQa.ConferenciaRe)
        {
            string distancia = c.ExcedeuDeltaXY && c.DistanciaMedidaMetros is double med && c.DistanciaCalculadaMetros is double calc
                ? $"a distância medida ({med.ToString("F3", Inv)} m) difere da calculada pelas coordenadas ({calc.ToString("F3", Inv)} m)\nem {Mm(c.DeltaXY ?? 0)} (tolerância {tolH})."
                : "a distância medida confere com a calculada pelas coordenadas.";
            var discordante = MedicaoDiscordanteDaConferencia(c, dados);
            if (discordante != null && discordante.ExclusaoEmVigor)
                return $"conferência da ré {c.EstacaoOcupada} → {c.TargetPoint}: {distancia}{cota}\n" +
                       $"Essa é a medição da linha {discordante.ExclusaoProposta!.LinhaArquivo}, excluída do cálculo por discordar das demais medições do lance\n" +
                       "(ver MEDIÇÕES REDUNDANTES DOS LANCES): a diferença confirma a exclusão e não indica erro na coordenada da ré.";
            if (discordante != null)
                return $"conferência da ré {c.EstacaoOcupada} → {c.TargetPoint}: {distancia}{cota}\n" +
                       $"Essa é a medição da linha {discordante.ExclusaoProposta!.LinhaArquivo}, apontada como discordante e mantida pelo usuário: a diferença\n" +
                       $"provavelmente vem dela (ver MEDIÇÕES REDUNDANTES DOS LANCES), e não da coordenada de '{c.TargetPoint}'.";
            return $"conferência da ré {c.EstacaoOcupada} → {c.TargetPoint}: {distancia}{cota}\n" +
                   $"Verifique a coordenada de '{c.TargetPoint}' e a medição da ré. Se a coordenada de '{c.TargetPoint}' estiver errada,\n" +
                   "o azimute de partida e a orientação de toda a poligonal também estarão.";
        }

        string ctrl = c.ExcedeuDeltaXY ? $"a posição calculada difere da conhecida em {Mm(c.DeltaXY ?? 0)} (tolerância {tolH})." : "a posição confere.";
        return $"ponto de controle '{c.TargetPoint}' visado de '{c.EstacaoOcupada}': {ctrl}{cota}";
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
        string tolLinTexto = Linear(rel.ToleranciaLinearAbsolutaMetros, dados);
        string tolAltTexto = Linear(rel.ToleranciaAltimetricaAdmissivel, dados);
        string tolAngTexto = FormatadorUnidades.FormatarAngular(rel.ToleranciaAngularAdmissivel, dados.UnidadeAngular, 2);

        sb.AppendLine($"TOLERÂNCIAS USADAS — {NomeNorma(tol)}, {NomeClasse(tol)}");
        if (tol.EdicaoNorma == EdicaoNorma13133Enum.Nbr13133_1994)
        {
            sb.AppendLine($"  Angular:     Ta = b · √n + Ca = {Num(tol.CoeficienteAngularB)}\" · √{n} + {Num(tol.TermoCentragemCa)}\" = {tolAngTexto}");
            sb.AppendLine("               b = coeficiente angular da classe; Ca = termo de centragem; n = número de ângulos medidos");
            sb.AppendLine($"  Linear:      T = c + d · √L(km) = {Num(tol.ErroLinearConstanteC)} m + {Num(tol.CoeficienteLinearD)} m · √{lKm} = {tolLinTexto}; precisão mínima 1:{tol.DenominadorPrecisaoLinear}");
        }
        else
        {
            sb.AppendLine($"  Angular:     Ta = 3 · p · √n + Ca = 3 · {Num(tol.PrecisaoInstrumentoP)}\" · √{n} + {Num(tol.TermoCentragemCa)}\" = {tolAngTexto}   (item 5.6.6 a)");
            // D12: o p de 5.6.6 é a precisão exigida para a finalidade (classe da poligonal), não a do instrumento.
            sb.AppendLine("               p = precisão exigida para a classe da poligonal (5.6.6); Ca = termo de centragem; n = número de ângulos medidos");
            if (linear.PossuiValores)
            {
                sb.AppendLine($"  Linear:      L / {ApresentacaoFechamentoLinear.FormatarMilhar(linear.DenominadorAplicado)} = {linear.ComprimentoTexto} / {ApresentacaoFechamentoLinear.FormatarMilhar(linear.DenominadorAplicado)} = {linear.LimiteTexto}   (itens 5.6.5 b e 5.6.6 b)");
                if (linear.EhDiagnostico)
                {
                    // O motor calcula o erro linear com os azimutes corrigidos mesmo quando o angular reprova:
                    // é o valor que a norma julgaria. As coordenadas, porém, ficam sem nenhuma correção (2.2).
                    sb.AppendLine("               o angular reprovou: o erro linear acima foi calculado como se os ângulos tivessem sido corrigidos,");
                    sb.AppendLine("               só para diagnóstico (a poligonal não foi corrigida)");
                    if (FechamentoSemCorrecao(rel) is double f)
                        sb.AppendLine($"               sem nenhuma correção, o fechamento das coordenadas em 2.2 é {Linear(f, dados)}");
                }
                else
                {
                    sb.AppendLine("               o erro linear é medido depois da correção angular");
                }
            }
        }
        sb.AppendLine($"  Altimétrica: Tz = C · √L(km) = {Num(tol.C)} mm · √{lKm} = {tolAltTexto}   (Tabela 6)");
        sb.AppendLine($"  Conferências (definidas no projeto): horizontal {Mm(rel.ToleranciaCheckDeltaXY)}, cota {Mm(rel.ToleranciaCheckDeltaZ)}");
        sb.AppendLine($"  Nome repetido (definido no projeto): mesmo ponto até {Metros(rel.LimiteNomeRepetidoMetros)}; acima disso, pontos diferentes");
        sb.AppendLine($"  Pontos de nomes diferentes a menos de {Mm(ClassificadorNomesRepetidos.DistanciaPontoDuplicadoMetros)} (critério fixo do programa): aviso de possível ponto repetido");
        sb.AppendLine();
        FormatarInstrumento(sb, dados.PerfilInstrumento ?? PerfilInstrumento.NominalPara(tol), tol);
        FormatarPrecisao(sb, dados);
    }

    private static string RazaoTexto(double razao) => $"{razao.ToString("0.0", Inv)}σ";

    /// <summary>
    /// T15: compara a dispersão de campo com a que o instrumento informado explica (Anexo E). Diagnóstico sobre o
    /// perfil do instrumento e o trabalho de campo; não muda aceitação, exclusão nem tolerâncias.
    /// </summary>
    private static void FormatarDispersaoDeCampo(StringBuilder sb, DadosRelatorioPoligonal dados)
    {
        var itens = dados.AngulosCombinados.Where(a => a.SigmaDiferencaPiorParSegundos > 0)
            .Select(a => (Nome: $"ângulo {a.Re} → {a.Estacao} → {a.Vante}", Razao: a.RazaoPiorPar, Mantida: (MedicaoLanceDto?)null))
            .Concat(dados.LancesRedundantes.SelectMany(l => l.Grandezas.Select(g => (
                Nome: $"{l.De} → {l.Para} ({g.NomeGrandeza})",
                Razao: g.RazaoPiorParAdotadas,
                // Medição que a D9 excluiria e o usuário manteve: ela explica a dispersão, não o instrumento.
                Mantida: g.ExclusaoProposta != null && g.Decisao == DecisaoExclusaoEnum.Revertida ? g.ExclusaoProposta : null))))
            .ToList();
        if (itens.Count == 0) return;

        var acima = itens.Where(i => i.Razao > 3).ToList();
        sb.AppendLine($"  Dispersão de campo × instrumento informado: {acima.Count} de {itens.Count} grandezas repetidas têm o pior par acima de 3σ (sem as medições excluídas).");
        if (acima.Count == 0)
        {
            sb.AppendLine("  A repetição das medições está dentro do que o instrumento informado explica.");
            sb.AppendLine();
            return;
        }

        sb.AppendLine($"  Acima de 3σ: {string.Join("; ", acima.Select(i => $"{i.Nome} {RazaoTexto(i.Razao)}"))}.");
        var explicadas = acima.Where(i => i.Mantida != null).ToList();
        if (explicadas.Count > 0)
        {
            var rotulos = explicadas.Select(i => $"{i.Mantida!.Estacao} ocupação {i.Mantida.NumeroOcupacao}").Distinct().ToList();
            sb.AppendLine($"  {explicadas.Count} delas vêm de medição discordante que o programa excluiria e o usuário manteve ({string.Join(", ", rotulos)}): a dispersão é dessa medição, não do instrumento.");
        }

        var restantes = acima.Where(i => i.Mantida == null).ToList();
        int base_ = itens.Count - explicadas.Count;
        if (restantes.Count == 0)
        {
            sb.AppendLine("  Fora isso, a repetição das medições está dentro do que o instrumento informado explica.");
        }
        else if (restantes.Count * 2 >= base_)
        {
            sb.AppendLine("  Metade ou mais passa de 3σ: o instrumento informado é otimista para o que o campo entregou, ou há erro sistemático (altura, constante do prisma, centragem). Revise o perfil do instrumento antes de confiar nos desvios-padrão.");
        }
        else
        {
            sb.AppendLine($"  {(explicadas.Count > 0 ? "Fora isso, são" : "São")} casos isolados: o perfil do instrumento é compatível com o campo; os lances acima merecem conferência.");
        }
    }

    private static IEnumerable<AvaliacaoGrandezaLanceDto> ExclusoesPendentes(DadosRelatorioPoligonal dados) =>
        dados.LancesRedundantes.SelectMany(l => l.Grandezas).Where(g => g.ExclusaoEmVigor && g.Decisao == DecisaoExclusaoEnum.Pendente);

    /// <summary>
    /// Lances medidos mais de uma vez (D9): cada medição (uma por ocupação), o desvio em relação à mediana, a exclusão
    /// proposta com o limite usado e a decisão do usuário (quem e quando), e as cotas que ficaram sob suspeita.
    /// </summary>
    private static void FormatarMedicoesRedundantes(StringBuilder sb, DadosRelatorioPoligonal dados)
    {
        if (dados.LancesRedundantes.Count == 0) return;

        sb.AppendLine("MEDIÇÕES REDUNDANTES DOS LANCES — cada ocupação do aparelho conta como uma medição");
        sb.AppendLine("  Exclusão: a medição mais afastada da mediana sai se ficar além de 3σ da média das demais (σ = desvio-padrão");
        sb.AppendLine("  esperado do instrumento), com as demais concordando entre si, no mínimo 3 ocupações e no máximo 1 exclusão por");
        sb.AppendLine("  lance. Rejeição estatística, sem causa física identificada.");
        foreach (var lance in dados.LancesRedundantes)
        {
            foreach (var g in lance.Grandezas)
            {
                sb.AppendLine($"  {lance.De} → {lance.Para}, {g.NomeGrandeza}: adotado {g.ValorAdotado.ToString("0.0000", Inv)} m (mediana {g.Mediana.ToString("0.0000", Inv)} m)");
                foreach (var m in g.Medicoes)
                {
                    string marca = ReferenceEquals(m, g.ExclusaoProposta) ? (g.ExclusaoEmVigor ? "EXCLUÍDA" : "mantida pelo usuário") : string.Empty;
                    sb.AppendLine($"    {m.Rotulo,-52} {m.Valor.ToString("0.0000", Inv),10} m  {m.DesvioDaMedianaMm.ToString("+0.0;-0.0;0.0", Inv),7} mm  σ {m.SigmaMm.ToString("0.0", Inv)} mm  {marca}".TrimEnd());
                }
                if (g.ExclusaoProposta != null)
                {
                    string decisao = g.Decisao switch
                    {
                        DecisaoExclusaoEnum.Confirmada => $"confirmada por {g.DecisaoUsuario?.Usuario} em {g.DecisaoUsuario?.Data.ToString("dd/MM/yyyy HH:mm", Inv)}",
                        DecisaoExclusaoEnum.Revertida => $"revertida por {g.DecisaoUsuario?.Usuario} em {g.DecisaoUsuario?.Data.ToString("dd/MM/yyyy HH:mm", Inv)} (vale a média de todas)",
                        _ => "PENDENTE: aplicada no cálculo, aguardando a confirmação do usuário"
                    };
                    sb.AppendLine($"    desvio {Math.Abs(g.DesvioPropostaMm).ToString("0.0", Inv)} mm > limite 3σ {g.LimiteMm.ToString("0.0", Inv)} mm — exclusão {decisao}");
                }
                string semExcluida = g.ExclusaoEmVigor ? $"; sem a excluída, {RazaoTexto(g.RazaoPiorParAdotadas)}" : string.Empty;
                sb.AppendLine($"    pior par: {RazaoTexto(g.RazaoPiorPar)} da diferença esperada pelo instrumento{semExcluida}{(g.RazaoPiorParAdotadas > 3 ? " — ACIMA do que o instrumento explica" : string.Empty)}");
                if (g.Aviso != null)
                {
                    sb.AppendLine($"    ATENÇÃO: {g.Aviso}");
                }
            }
        }
        FormatarDispersaoDeCampo(sb, dados);
        if (dados.CotasSobSuspeita > 0)
        {
            sb.AppendLine($"  Cotas sob suspeita: {dados.CotasSobSuspeita} irradiação(ões) feitas numa ocupação cujo desnível foi excluído.");
            sb.AppendLine("  A posição não é afetada; confira a altura do instrumento dessa ocupação antes de usar as cotas.");
        }
        sb.AppendLine();
    }

    /// <summary>
    /// Ângulos medidos em mais de uma série (D7/D9): cada série, o desvio em relação à média adotada e se foi
    /// aceita pelo critério de 5.2.11 (3 × a precisão nominal do instrumento).
    /// </summary>
    private static void FormatarSeriesRepetidas(StringBuilder sb, DadosRelatorioPoligonal dados)
    {
        if (dados.AngulosCombinados.Count == 0) return;

        sb.AppendLine("SÉRIES REPETIDAS — ângulo adotado = média das séries aceitas (NBR 13133:2021, 3.42 e 5.2.11)");
        foreach (var a in dados.AngulosCombinados)
        {
            sb.AppendLine($"  {a.Re} → {a.Estacao} → {a.Vante}   (limite de cada série: 3 × precisão do instrumento = {Num(a.LimiteSegundos)}\")");
            foreach (var serie in a.Series)
            {
                string origem = serie.LinhaArquivo > 0
                    ? $"ocupação {serie.NumeroOcupacao}, linha {serie.LinhaArquivo}"
                    : $"ocupação {serie.NumeroOcupacao}";
                string situacao = serie.Rejeitada ? "REJEITADA (5.2.11)" : "aceita";
                sb.AppendLine($"    {serie.NumeroSerie}ª série ({origem}): {FormatadorUnidades.FormatarGms(serie.AnguloGraus),-16} desvio {serie.DesvioDaMediaSegundos.ToString("+0.0;-0.0;0.0", Inv),6}\"   {situacao}");
            }
            sb.AppendLine($"    adotado: {FormatadorUnidades.FormatarGms(a.AnguloAdotadoGraus)}   (diferença entre séries: {a.AmplitudeSegundos.ToString("0.0", Inv)}\")");
            if (a.SigmaDiferencaPiorParSegundos > 0)
            {
                sb.AppendLine($"    pior par: {RazaoTexto(a.RazaoPiorPar)} da diferença esperada pelo instrumento (σ {a.SigmaDiferencaPiorParSegundos.ToString("0.0", Inv)}\", centragem incluída){(a.RazaoPiorPar > 3 ? " — ACIMA do que o instrumento explica" : string.Empty)}");
            }
            if (a.Aviso != null)
            {
                sb.AppendLine($"    ATENÇÃO: {a.Aviso}");
            }
        }
        sb.AppendLine();
    }

    /// <summary>
    /// Instrumento usado em campo (D12): de onde vieram os valores e o aviso de compatibilidade com a classe.
    /// Os valores alimentam os desvios-padrão a priori (Anexo E) e não mudam as tolerâncias acima.
    /// </summary>
    private static void FormatarInstrumento(StringBuilder sb, PerfilInstrumento perfil, ParametrosTolerancia tol)
    {
        sb.AppendLine("INSTRUMENTO USADO EM CAMPO (desvios-padrão a priori, NBR 13133:2021 Anexo E)");
        sb.AppendLine($"  {perfil.Descricao}");
        sb.AppendLine("  Não altera as tolerâncias acima: serve para os desvios-padrão das observações e das coordenadas.");
        if (perfil.AvisoCompatibilidade(tol) is string aviso)
        {
            sb.AppendLine($"  ATENÇÃO: {aviso}");
        }
        sb.AppendLine();
    }

    /// <summary>NBR 13133:2021, 5.6.7: σ das coordenadas de cada vértice da principal e das secundárias calculadas.</summary>
    private static void FormatarPrecisao(StringBuilder sb, DadosRelatorioPoligonal dados)
    {
        var p = dados.Precisao;
        if (p == null || (p.Principal.Count == 0 && p.Avisos.Count == 0)) return;
        sb.AppendLine("PRECISÃO DAS COORDENADAS DOS VÉRTICES (NBR 13133:2021, 5.6.7; propagação simplificada dos Anexos E, F e L)");
        if (p.Principal.Count > 0)
        {
            sb.AppendLine($"  Referência: {p.TextoReferencia} (partida e orientação do levantamento). Cada vértice é propagado");
            sb.AppendLine("  a partir da partida e, quando há orientação, da chegada; vale o menor σ (L.1.5). As secundárias partem dos");
            sb.AppendLine("  vértices da principal com o σ deles (5.3.2). Sem covariâncias: valores conservadores.");
            var linhas = p.Principal.Select(v => ((string?)"principal", v))
                .Concat(p.Secundarias.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase).SelectMany(kv => kv.Value.Select(v => ((string?)kv.Key, v))));
            FormatadorPrecisaoVertices.Tabela(sb, linhas);
        }
        foreach (var a in p.Avisos) sb.AppendLine($"  ATENÇÃO: {a}");
        sb.AppendLine();
        FormatarPrecisaoIrradiacoes(sb, dados.PrecisaoIrradiacoes);
    }

    /// <summary>5.6.7 nas irradiações da principal (as das secundárias estão no relatório de cada uma).</summary>
    private static void FormatarPrecisaoIrradiacoes(StringBuilder sb, ResultadoPrecisaoIrradiacoes? irr)
    {
        if (irr == null || irr.ComPrecisao + irr.SemPrecisao == 0) return;
        var daPrincipal = irr.PorEstacao.Where(e => e.Poligonal == null).ToList();
        sb.AppendLine("PRECISÃO DAS IRRADIAÇÕES (NBR 13133:2021, 5.6.7; Anexo E.1 e F.3, uma medição por ponto, somado o σ da estação)");
        if (daPrincipal.Count > 0) FormatadorPrecisaoVertices.TabelaIrradiacoes(sb, daPrincipal);
        if (irr.MaiorSigma2D?.Precisao is { } m2)
            sb.AppendLine($"  Maior σ horizontal do levantamento: {irr.MaiorSigma2D.NomeExibicao}, {m2.Sigma2DMm.ToString("0.0", CultureInfo.InvariantCulture)} mm" +
                (irr.MaiorSigmaZ?.Precisao is { } mz ? $"; maior σ de cota: {irr.MaiorSigmaZ.NomeExibicao}, {mz.SigmaZMm.ToString("0.0", CultureInfo.InvariantCulture)} mm." : "."));
        if (irr.SemPrecisao > 0)
            sb.AppendLine($"  {irr.SemPrecisao} irradiação(ões) sem desvio-padrão: não há visada de ré que as oriente.");
        sb.AppendLine("  O σ de cada ponto está na lista de pontos exportada (colunas Sigma Horizontal e Sigma Cota).");
        sb.AppendLine();
    }

    // ------------------------------------------------------------------ capítulos 4 e 5

    private static void FormatarConferencias(StringBuilder sb, RelatorioQA rel)
    {
        sb.AppendLine(Regua);
        sb.AppendLine("4. CONFERÊNCIAS");
        sb.AppendLine(Regua);

        var checks = (rel.Checks ?? new List<EventoQACheck>()).ToList();
        if (checks.Count == 0)
        {
            sb.AppendLine("  (Nenhuma conferência nesta caderneta.)");
            sb.AppendLine();
            return;
        }

        sb.AppendLine("Cada bloco só aparece quando há o que mostrar; as linhas seguem a ordem da caderneta.");
        sb.AppendLine("Distâncias até 1 m em mm; acima disso, em m.");
        sb.AppendLine();

        Bloco41ComReferencia(sb, rel, checks.Where(EhConferenciaComReferencia).ToList());
        Bloco42MedidoDuasVezes(sb, rel, OrdemCaderneta(checks.Where(c => c.Tipo == TipoConferenciaQa.DuplaVisada)));
        Bloco43NomeEmPontosDiferentes(sb, rel, OrdemCaderneta(checks.Where(c => c.Tipo == TipoConferenciaQa.NomeRepetidoPontosDiferentes)));
        Bloco44MesmoLugar(sb, rel, OrdemCaderneta(checks.Where(c => c.Tipo == TipoConferenciaQa.PontosNoMesmoLugar)));
    }

    private static List<EventoQACheck> OrdemCaderneta(IEnumerable<EventoQACheck> checks) =>
        checks.OrderBy(c => c.LinhaCaderneta > 0 ? c.LinhaCaderneta : int.MaxValue).ToList();

    private static void Bloco41ComReferencia(StringBuilder sb, RelatorioQA rel, List<EventoQACheck> linhas)
    {
        if (linhas.Count == 0) return;
        sb.AppendLine("4.1 Conferência com coordenada conhecida (ré e pontos de controle)");
        sb.AppendLine("    Ré: diferença entre a DISTÂNCIA medida até a ré e a calculada pelas coordenadas.");
        sb.AppendLine("    Ponto de controle: distância entre a posição calculada e a conhecida.");
        var t = new TabelaTexto(("Conferência", 18, false), ("Ponto", 10, false), ("Estação", 8, false),
            ("Dif. horiz.", 11, true), ("Tol.", 7, true), ("Dif. cota", 10, true), ("Tol.", 7, true), ("Situação", 26, false));
        foreach (var c in linhas)
        {
            t.Linha(c.Tipo == TipoConferenciaQa.ConferenciaRe ? "Ré (distância)" : "Ponto de controle",
                c.TargetPoint, c.EstacaoOcupada,
                c.SemCoordenadaConhecida ? "---" : Med(c.DeltaXY ?? 0), Mm(rel.ToleranciaCheckDeltaXY),
                c.SemCoordenadaConhecida || c.DeltaZ is null ? "---" : Med(c.DeltaZ.Value), Mm(rel.ToleranciaCheckDeltaZ),
                c.SemCoordenadaConhecida ? "não feita (sem coordenada)" : SituacaoPosicaoCota(c));
        }
        t.Escrever(sb);
        sb.AppendLine();
    }

    private static void Bloco42MedidoDuasVezes(StringBuilder sb, RelatorioQA rel, List<EventoQACheck> linhas)
    {
        if (linhas.Count == 0) return;
        sb.AppendLine($"4.2 Ponto medido duas vezes (mesmo nome a até {Metros(rel.LimiteNomeRepetidoMetros)}: é o mesmo ponto)");
        sb.AppendLine("    Só a 1ª medida entra no MDT. Diferença fora da tolerância indica erro numa das visadas");
        sb.AppendLine("    (altura do prisma, ponto trocado ou digitação).");
        var t = new TabelaTexto(("Ponto", 8, false), ("1ª visada", 14, false), ("2ª visada", 14, false),
            ("Dif. horiz.", 11, true), ("Tol.", 7, true), ("Dif. cota", 10, true), ("Tol.", 7, true), ("Situação", 26, false));
        foreach (var c in linhas)
        {
            t.Linha(c.TargetPoint, Visada(c.PontoRelacionado, c.LinhaCadernetaRelacionada), Visada(c.EstacaoOcupada, c.LinhaCaderneta),
                Med(c.DeltaXY ?? 0), Mm(rel.ToleranciaCheckDeltaXY), Med(c.DeltaZ ?? 0), Mm(rel.ToleranciaCheckDeltaZ),
                SituacaoPosicaoCota(c));
        }
        t.Escrever(sb);
        sb.AppendLine();
    }

    private static void Bloco43NomeEmPontosDiferentes(StringBuilder sb, RelatorioQA rel, List<EventoQACheck> linhas)
    {
        if (linhas.Count == 0) return;
        sb.AppendLine($"4.3 Mesmo nome em pontos diferentes (a mais de {Metros(rel.LimiteNomeRepetidoMetros)} um do outro): renomeie um deles na caderneta");
        sb.AppendLine("    Os dois entram no MDT. No desenho, o 2º aparece com o número entre parênteses.");
        var t = new TabelaTexto(("Nome", 8, false), ("1º ponto", 14, false), ("2º ponto", 14, false), ("No desenho", 12, false),
            ("Distância entre eles", 20, true), ("Dif. cota", 10, true));
        foreach (var c in linhas)
        {
            t.Linha(c.TargetPoint, Visada(c.PontoRelacionado, c.LinhaCadernetaRelacionada), Visada(c.EstacaoOcupada, c.LinhaCaderneta),
                string.IsNullOrWhiteSpace(c.NomeExibicao) ? c.TargetPoint : c.NomeExibicao,
                Med(c.DeltaXY ?? 0), Med(c.DeltaZ ?? 0));
        }
        t.Escrever(sb);
        sb.AppendLine("    1º/2º ponto = estação de onde foi visado / linha da caderneta.");
        sb.AppendLine();
    }

    private static void Bloco44MesmoLugar(StringBuilder sb, RelatorioQA rel, List<EventoQACheck> linhas)
    {
        if (linhas.Count == 0) return;
        sb.AppendLine($"4.4 Pontos de nomes diferentes a menos de {Mm(ClassificadorNomesRepetidos.DistanciaPontoDuplicadoMetros)} um do outro (critério fixo do programa)");
        sb.AppendLine($"    Cotas iguais (diferença até {Mm(rel.ToleranciaCheckDeltaZ)}): provavelmente o mesmo ponto medido com dois nomes; apague uma visada.");
        sb.AppendLine("    Cotas diferentes: pontos na mesma vertical (ex.: topo e pé de meio-fio). Os dois entram no MDT e formam");
        sb.AppendLine("    um degrau quase vertical; nesse caso, represente o meio-fio com linha de quebra.");
        var t = new TabelaTexto(("Pontos", 20, false), ("Linhas", 12, false), ("Distância", 10, true), ("Dif. cota", 10, true),
            ("Provável situação", 36, false));
        foreach (var c in linhas)
        {
            double dz = c.DeltaZ ?? 0;
            string linhasCad = c.LinhaCadernetaRelacionada > 0 && c.LinhaCaderneta > 0
                ? $"{c.LinhaCadernetaRelacionada} e {c.LinhaCaderneta}"
                : "---";
            t.Linha($"{c.PontoRelacionado} e {c.TargetPoint}", linhasCad, Med(c.DeltaXY ?? 0), Med(dz),
                dz > rel.ToleranciaCheckDeltaZ ? "mesma vertical (cotas diferentes)" : "mesmo ponto com dois nomes");
        }
        t.Escrever(sb);
        sb.AppendLine();
    }

    private static string SituacaoPosicaoCota(EventoQACheck c) => (c.ExcedeuDeltaXY, c.ExcedeuDeltaZ) switch
    {
        (true, true) => "ATENÇÃO: fora posição e cota",
        (true, false) => "ATENÇÃO: fora na posição",
        (false, true) => "ATENÇÃO: fora na cota",
        _ => "dentro"
    };

    private static string Visada(string? estacao, int linha) =>
        linha > 0 ? $"{estacao} / {linha}" : (estacao ?? string.Empty);

    private static void FormatarMdt(StringBuilder sb, DadosRelatorioPoligonal dados)
    {
        sb.AppendLine(Regua);
        sb.AppendLine("5. MODELO DO TERRENO (MDT)");
        sb.AppendLine(Regua);
        sb.AppendLine($"  Pontos do levantamento:              {dados.TotalPontos}");

        if (dados.TotalTriangulosMdt > 0)
        {
            if (dados.TotalVerticesMdt > 0)
            {
                sb.AppendLine($"  Pontos usados no MDT:                {dados.TotalVerticesMdt}");
                var fora = new List<string>();
                if (dados.MedidosDuasVezesForaDoMdt > 0) fora.Add($"{dados.MedidosDuasVezesForaDoMdt} medido(s) duas vezes (4.2)");
                if (dados.CoincidentesForaDoMdt > 0) fora.Add($"{dados.CoincidentesForaDoMdt} coincidente(s) com outro ponto (ex.: reocupação da partida)");
                if (fora.Count > 0) sb.AppendLine($"  Fora do MDT:                         {string.Join("; ", fora)}");
            }
            sb.AppendLine($"  Triângulos do MDT:                   {dados.TotalTriangulosMdt}");
        }
        else
        {
            var motivo = MotivoMdtNaoGerado(dados);
            sb.AppendLine($"  MDT não gerado: {motivo[0]}");
            for (int i = 1; i < motivo.Count; i++) sb.AppendLine($"                  {motivo[i]}");
        }

        if (dados.CotaMinima is double min && dados.CotaMaxima is double max)
        {
            string origem = dados.TotalTriangulosMdt > 0 ? "do MDT" : "dos pontos";
            sb.AppendLine($"  Menor cota ({origem}):{new string(' ', Math.Max(1, 23 - origem.Length))}{min.ToString("F3", Inv)} m");
            sb.AppendLine($"  Maior cota ({origem}):{new string(' ', Math.Max(1, 23 - origem.Length))}{max.ToString("F3", Inv)} m");
            sb.AppendLine($"  Diferença entre maior e menor cota:  {(max - min).ToString("F3", Inv)} m");
        }
    }

    /// <summary>
    /// Motivo de o MDT não existir, do mais específico para o mais geral: falha registrada na geração,
    /// geração em andamento, ausência de pontos e poligonal não compensada (decisão do motor, lida do <see cref="RelatorioQA"/>).
    /// </summary>
    private static List<string> MotivoMdtNaoGerado(DadosRelatorioPoligonal dados)
    {
        var rel = dados.Relatorio;
        if (dados.FalhaMdt is { } falha)
        {
            return falha.ErroInterno
                ? new List<string>
                {
                    $"erro interno do programa ao triangular ({falha.Mensagem}).",
                    "Os cálculos da poligonal acima não foram afetados. Tente \"Recalcular malha\"; se o erro continuar, informe o suporte."
                }
                : new List<string> { $"{falha.Mensagem}" };
        }
        if (dados.MdtEmGeracao)
            return new List<string> { "o MDT ainda estava sendo gerado quando o relatório foi exportado. Exporte de novo." };
        if (dados.TotalPontos == 0)
            return new List<string> { "não há pontos calculados." };

        if (dados.Cenario != TipoCenarioPoligonal.AbertaOrientada)
        {
            if (!rel.AngularConforme)
                return new List<string> { "a poligonal não foi compensada (erro de fechamento angular fora da tolerância).", "Corrija a poligonal para gerar o MDT." };
            if (!rel.AprovadoRelativo && !rel.AprovadoLinearGeral)
                return new List<string> { "a poligonal não foi compensada (erro de fechamento linear fora da tolerância).", "Corrija a poligonal para gerar o MDT." };
        }
        return new List<string> { "motivo não registrado. Use \"Recalcular malha\" e exporte de novo." };
    }

    /// <summary>Fechamento das coordenadas sem nenhuma correção (soma dos ΔE e ΔN brutos de 2.2), só em poligonal fechada.</summary>
    private static double? FechamentoSemCorrecao(RelatorioQA rel)
    {
        var lances = rel.MemorialRastreabilidade?.Lances?.Lances;
        if (lances == null || lances.Count == 0) return null;
        if (rel.MemorialRastreabilidade?.Ajustamento?.CenarioTopologico is not TipoCenarioPoligonal.Fechada) return null;
        double de = lances.Sum(l => l.DeltaEBruto);
        double dn = lances.Sum(l => l.DeltaNBruto);
        return Math.Sqrt(de * de + dn * dn);
    }

    /// <summary>Tabela de texto com bordas; largura de cada coluna fixa e alinhamento à direita para números.</summary>
    private sealed class TabelaTexto
    {
        private readonly (string Titulo, int Largura, bool Direita)[] _colunas;
        private readonly List<string[]> _linhas = new();

        public TabelaTexto(params (string Titulo, int Largura, bool Direita)[] colunas) => _colunas = colunas;

        public void Linha(params string?[] celulas) => _linhas.Add(celulas.Select(c => c ?? string.Empty).ToArray());

        public void Escrever(StringBuilder sb)
        {
            string borda = "+" + string.Join("+", _colunas.Select(c => new string('-', c.Largura + 2))) + "+";
            sb.AppendLine(borda);
            sb.AppendLine("|" + string.Join("|", _colunas.Select(c => $" {c.Titulo.PadRight(c.Largura)} ")) + "|");
            sb.AppendLine(borda);
            foreach (var l in _linhas)
            {
                sb.AppendLine("|" + string.Join("|", _colunas.Select((c, i) =>
                {
                    string v = Truncar(i < l.Length ? l[i] : string.Empty, c.Largura);
                    return $" {(c.Direita ? v.PadLeft(c.Largura) : v.PadRight(c.Largura))} ";
                })) + "|");
            }
            sb.AppendLine(borda);
        }
    }

    // ------------------------------------------------------------------ utilitários

    private static string Situacao(bool dentro) => dentro ? "dentro" : "FORA";

    private static string Linear(double metros, DadosRelatorioPoligonal dados) =>
        FormatadorUnidades.FormatarLinear(metros, dados.UnidadeLinear, ApresentacaoFechamentoLinear.CasasDecimais(dados.UnidadeLinear));

    private static string Metros(double metros) => $"{metros.ToString("F2", Inv)} m";

    /// <summary>Até 1 m em milímetros; acima, em metros (41.207 m em vez de 41206.8 mm).</summary>
    private static string Mm(double metros) => Math.Abs(metros) >= 1.0
        ? $"{metros.ToString("F3", Inv)} m"
        : $"{(metros * 1000.0).ToString("0.#", Inv)} mm";

    /// <summary>Valor medido em tabela: até 1 m em mm com 1 casa fixa (49.0 mm, não 49 mm); acima, em m com 3 casas.</summary>
    private static string Med(double metros) => Math.Abs(metros) >= 1.0
        ? $"{metros.ToString("F3", Inv)} m"
        : $"{(metros * 1000.0).ToString("F1", Inv)} mm";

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
