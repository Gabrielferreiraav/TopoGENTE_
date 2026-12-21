using System.Globalization;
using System.Text;
using TopoGente.Core.Entities;
using TopoGente.Core.Services;

namespace TopoGente.PresentationCore.Relatorio;

/// <summary>Dados do relatório de uma poligonal secundária (T9). Tudo o que o texto mostra vem daqui.</summary>
public sealed record DadosRelatorioSecundaria
{
    public required PoligonalDetectada Detectada { get; init; }
    public required ResultadoPoligonal Resultado { get; init; }
    public required AvaliacaoConformidadePs Conformidade { get; init; }
    public required ControlesSubstitutos Controles { get; init; }
    public required ParametrosTolerancia Tolerancias { get; init; }
    public required FinalidadeLevantamentoEnum Finalidade { get; init; }

    /// <summary>Irradiações das estações da PS (T8); null enquanto a PS não serve de apoio.</summary>
    public ResultadoIrradiacoesSecundaria? Irradiacoes { get; init; }

    /// <summary>Desvios-padrão dos vértices desta secundária (5.6.7); vazio = não calculados.</summary>
    public IReadOnlyList<SigmaVertice> Precisao { get; init; } = Array.Empty<SigmaVertice>();

    /// <summary>Desvios-padrão das irradiações das estações desta secundária (5.6.7); vazio = não calculados.</summary>
    public IReadOnlyList<PrecisaoIrradiacoesEstacao> PrecisaoIrradiacoes { get; init; } = Array.Empty<PrecisaoIrradiacoesEstacao>();

    public string NomeArquivo { get; init; } = string.Empty;
    public DateTime EmitidoEm { get; init; } = DateTime.Now;
}

/// <summary>
/// T9: relatório de cálculo e conformidade de uma PS, no formato do relatório da PP: resultado, requisito não atendido
/// (D2), tipo da PS (laço × enquadrada), fechamentos e tolerâncias da classe PS, controles substitutos (D2 d), lances,
/// coordenadas e irradiações.
/// </summary>
public static class FormatadorRelatorioSecundaria
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private const string Regua = "========================================================================================================================";

    public static string Formatar(DadosRelatorioSecundaria d)
    {
        ArgumentNullException.ThrowIfNull(d);
        var r = d.Resultado;
        var ps = d.Detectada;
        var c = d.Conformidade;
        var sb = new StringBuilder();

        sb.AppendLine(Regua);
        sb.AppendLine($"RELATÓRIO DE CÁLCULO E CONFORMIDADE DA POLIGONAL SECUNDÁRIA {r.Nome}");
        sb.AppendLine(Regua);
        sb.AppendLine($"RESULTADO: {c.Rotulo}");
        sb.AppendLine($"Norma: NBR 13133:2021 · Classe: Poligonal Secundária (PS) · Finalidade: {Finalidade(d.Finalidade)}");
        if (!string.IsNullOrWhiteSpace(d.NomeArquivo))
            sb.AppendLine($"Caderneta: {d.NomeArquivo} · Emitido em {d.EmitidoEm.ToString("dd/MM/yyyy HH:mm", Inv)}");
        sb.AppendLine($"Tipo: {Tipo(ps)}");
        sb.AppendLine($"Sequência: {string.Join(" → ", ps.Estacoes)}   (ré na partida: {ps.Re})");
        sb.AppendLine("Apoio: vértices compensados da poligonal principal deste cálculo (NBR 13133:2021, 3.52 e 5.3.3)");
        sb.AppendLine($"Orientação da partida: azimute {ps.Partida} → {ps.Re} = {Gms(r.AzimutePartidaReGraus)} ({r.OrigemAzimute})");

        if (c.RequisitoNaoAtendido != null || c.Observacao != null || c.Aceite != null)
        {
            sb.AppendLine();
            sb.AppendLine("CONFORMIDADE");
            if (c.RequisitoNaoAtendido != null) Paragrafo(sb, c.RequisitoNaoAtendido, "  ");
            if (c.Observacao != null) Paragrafo(sb, c.Observacao, "  ");
            if (c.Aceite != null)
            {
                sb.AppendLine($"  Aceite do responsável técnico: {c.Aceite.Nome}, {c.Aceite.Data.ToString("dd/MM/yyyy HH:mm", Inv)}.");
                Paragrafo(sb, $"Justificativa: {c.Aceite.Justificativa}", "  ");
            }
            else if (c.Situacao == SituacaoConformidadePsEnum.PendenteAceiteRt)
            {
                Paragrafo(sb, "Sem aceite do responsável técnico: a secundária não serve de apoio e as irradiações das estações dela não são calculadas.", "  ");
            }
            if (!c.PodeExportarComoConforme && c.Situacao == SituacaoConformidadePsEnum.NaoConformeMtgir)
                Paragrafo(sb, "Exportação como conforme bloqueada (finalidade INCRA).", "  ");
        }

        sb.AppendLine();
        sb.AppendLine("ERROS DE FECHAMENTO");
        sb.AppendLine("                            Erro          Tolerância    Situação");
        if (r.FechamentoAngularVerificavel)
            sb.AppendLine($"  Angular                   {Seg(r.ErroAngularSegundos!.Value),-13} {Seg(r.ToleranciaAngularSegundos!.Value),-13} {Situacao(r.AngularDentro)}");
        else
            sb.AppendLine("  Angular                   —             —             não verificável (sem orientação na chegada)");
        sb.AppendLine($"  Linear                    {Mm(r.ErroLinear),-13} {Mm(r.ToleranciaLinear),-13} {Situacao(r.LinearDentro)}");
        sb.AppendLine($"                            precisão 1:{Milhar(r.PrecisaoDenominador)} (mínimo exigido 1:{Milhar(d.Tolerancias.DenominadorPrecisaoLinear)})");
        sb.AppendLine($"  Altimétrico (cota)        {MmSinal(r.ErroCota),-13} {Mm(r.ToleranciaCota),-13} {Situacao(r.CotaDentro)}");
        sb.AppendLine($"  (perímetro L = {r.Perimetro.ToString("F2", Inv)} m; ΔE = {MmSinal(r.ErroE)}, ΔN = {MmSinal(r.ErroN)}, calculado − fixo)");
        sb.AppendLine(r.Compensada
            ? (r.FechamentoAngularVerificavel
                ? "  Compensação: erro angular dividido igualmente; linear (Bowditch) e cota proporcionais à distância acumulada."
                : "  Compensação: só linear (Bowditch) e cota, proporcionais à distância acumulada; sem correção angular.")
            : "  Compensação: NÃO aplicada (fechamento fora da tolerância); os vértices abaixo são os calculados.");

        sb.AppendLine();
        sb.AppendLine("CONTROLES SUBSTITUTOS NA PARTIDA (conferem a ocupação e a orientação da partida, não o resto da PS)");
        if (d.Controles.Vazio)
        {
            sb.AppendLine("  Nenhum: a partida não mediu distância nem ângulo a outro vértice da poligonal principal.");
        }
        else
        {
            foreach (var x in d.Controles.Distancias)
                sb.AppendLine($"  Distância {x.Estacao} → {x.Ponto} (linha {x.Linha}): medida {x.MedidaM.ToString("F4", Inv)} m × coordenadas {x.PelasCoordenadasM.ToString("F4", Inv)} m"
                              + $" = {Sinal(x.DiferencaMm, "0.0")} mm   (σ {x.SigmaMm.ToString("0.0", Inv)} mm; {Razao(x.RazaoSigma)})");
            foreach (var a in d.Controles.Angulos)
                sb.AppendLine($"  Ângulo {a.Re} → {a.Estacao} → {a.Ponto}: medido {Gms(a.MedidoGraus)} × coordenadas {Gms(a.PelasCoordenadasGraus)}"
                              + $" = {Sinal(a.DiferencaSegundos, "0.0")}\"   (σ {a.SigmaSegundos.ToString("0.0", Inv)}\"; {Razao(a.RazaoSigma)})");
            if (d.Controles.Angulos.Count == 0)
                sb.AppendLine("  Sem ângulo de controle: a partida visou só um vértice da poligonal principal (a ré).");
            sb.AppendLine("  σ a priori do instrumento (NBR 13133:2021, Anexo E), uma medição; até 3σ a diferença é compatível com o instrumento.");
        }

        if (r.Avisos.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("MENSAGENS DO CÁLCULO");
            foreach (var a in r.Avisos) Paragrafo(sb, "- " + a, "  ", "    ");
        }

        sb.AppendLine();
        sb.AppendLine("TOLERÂNCIAS USADAS — NBR 13133:2021, Poligonal Secundária (PS)");
        if (r.FechamentoAngularVerificavel)
            sb.AppendLine($"  Angular:     {Seg(r.ToleranciaAngularSegundos!.Value)} para n = {r.Lances.Count + 1} ângulos (item 5.6.6 a)");
        else
            sb.AppendLine("  Angular:     não aplicada (sem fechamento angular)");
        sb.AppendLine($"  Linear:      L / {d.Tolerancias.DenominadorPrecisaoLinear.ToString(Inv)} = {r.Perimetro.ToString("F2", Inv)} m / {Milhar(d.Tolerancias.DenominadorPrecisaoLinear)} = {Mm(r.ToleranciaLinear)}   (itens 5.6.5 b e 5.6.6 b)");
        sb.AppendLine($"  Altimétrica: Tz = {d.Tolerancias.C.ToString("0", Inv)} mm · √L(km) = {d.Tolerancias.C.ToString("0", Inv)} mm · √{(r.Perimetro / 1000.0).ToString("0.#####", Inv)} = {Mm(r.ToleranciaCota)}   (Tabela 6)");

        sb.AppendLine();
        sb.AppendLine(Regua);
        sb.AppendLine("1. LANCES (OBSERVAÇÕES ADOTADAS)");
        sb.AppendLine(Regua);
        const string borda1 = "+----+----------------+---------+--------------+------------+------------+---------------------------------------------+";
        sb.AppendLine(borda1);
        sb.AppendLine("| N° | De → Para      | Ré      | Ângulo       | DH (m)     | DN (m)     | Origem                                      |");
        sb.AppendLine(borda1);
        for (int k = 0; k < r.Lances.Count; k++)
        {
            var l = r.Lances[k];
            string re = k == 0 ? ps.Re ?? "" : r.Lances[k - 1].De;
            sb.AppendLine($"| {k + 1,2} | {Truncar($"{l.De} → {l.Para}", 14),-14} | {Truncar(re, 7),-7} | {Gms(l.AnguloHorizontalGraus),12} | {l.DistanciaHorizontalM.ToString("F4", Inv),10} | {Sinal(l.DesnivelM, "0.0000"),10} | {Truncar(l.Origem, 43),-43} |");
        }
        sb.AppendLine(borda1);
        sb.AppendLine("Ângulo: horário, da ré para a vante (média das séries, quando houver).");
        sb.AppendLine("DH/DN: média das medições do lance, sem as excluídas por discordarem das demais.");

        sb.AppendLine();
        sb.AppendLine(Regua);
        sb.AppendLine("2. COORDENADAS");
        sb.AppendLine(Regua);
        const string borda2 = "+---------+--------------+---------------+------------+--------------+---------------+------------+------------------+";
        sb.AppendLine(borda2);
        sb.AppendLine("| Vértice | Este calc.   | Norte calc.   | Cota calc. | Este comp.   | Norte comp.   | Cota comp. | Observação       |");
        sb.AppendLine(borda2);
        for (int k = 0; k < r.PontosCompensados.Count; k++)
        {
            var b = r.PontosBrutos[k];
            var p = r.PontosCompensados[k];
            string obs = k == 0 ? "partida (fixo)" : k == r.PontosCompensados.Count - 1 ? "chegada (fixo)" : string.Empty;
            sb.AppendLine($"| {Truncar(p.Nome, 7),-7} | {b.X.ToString("F4", Inv),12} | {b.Y.ToString("F4", Inv),13} | {b.Z.ToString("F4", Inv),10} | {p.X.ToString("F4", Inv),12} | {p.Y.ToString("F4", Inv),13} | {p.Z.ToString("F4", Inv),10} | {obs,-16} |");
        }
        sb.AppendLine(borda2);
        sb.AppendLine("Calc. = calculado sem compensação (na chegada, a diferença para o fixo é o erro de fechamento). Comp. = compensado.");
        if (d.Precisao.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("Precisão das coordenadas (NBR 13133:2021, 5.6.7; Anexos E, F e L), a partir dos vértices da principal com o σ deles:");
            FormatadorPrecisaoVertices.Tabela(sb, d.Precisao.Select(v => ((string?)null, v)), string.Empty);
        }

        sb.AppendLine();
        sb.AppendLine(Regua);
        sb.AppendLine("3. IRRADIAÇÕES DAS ESTAÇÕES DA SECUNDÁRIA");
        sb.AppendLine(Regua);
        if (d.Irradiacoes == null)
        {
            sb.AppendLine(c.PodeServirDeApoio
                ? "  Ainda não calculadas."
                : "  Não calculadas: a secundária só serve de apoio aprovada ou aceita pelo responsável técnico.");
        }
        else
        {
            var i = d.Irradiacoes;
            sb.AppendLine($"  Pontos calculados: {i.Pontos.Count}, de {i.OcupacoesUsadas} ocupação(ões), cada uma orientada pela própria ré com as coordenadas compensadas.");
            foreach (var estacao in ps.Estacoes.Skip(1).Take(ps.Estacoes.Count - 2))
                sb.AppendLine($"    {estacao}: {i.Pontos.Count(p => string.Equals(p.LeituraOrigem?.EstacaoOcupada, estacao, StringComparison.OrdinalIgnoreCase))} ponto(s)");
            sb.AppendLine($"  Visadas a vértices da rede (não viram irradiação): {i.VisadasAVertices}.");
            foreach (var a in i.Avisos) Paragrafo(sb, "ATENÇÃO: " + a, "  ");
            if (d.PrecisaoIrradiacoes.Count > 0)
            {
                sb.AppendLine("  Precisão (NBR 13133:2021, 5.6.7; Anexo E.1 e F.3, uma medição por ponto, somado o σ da estação):");
                FormatadorPrecisaoVertices.TabelaIrradiacoes(sb, d.PrecisaoIrradiacoes, "    ");
                sb.AppendLine("  O σ de cada ponto está na lista de pontos exportada.");
            }
        }
        sb.AppendLine(Regua);
        return sb.ToString().TrimEnd();
    }

    private static string Tipo(PoligonalDetectada ps) => ps.Tipo switch
    {
        TipoPoligonalDetectadaEnum.FechadaNoMesmoPonto => ps.OrientacaoChegada == null
            ? $"laço que volta a {ps.Partida}, sem o ângulo de fechamento"
            : $"laço que volta a {ps.Partida}, com ângulo de fechamento em {ps.OrientacaoChegada}",
        TipoPoligonalDetectadaEnum.ApoiadaEmDoisPontos => ps.OrientacaoChegada == null
            ? $"enquadrada de {ps.Partida} a {ps.Chegada}, sem orientação na chegada"
            : $"enquadrada de {ps.Partida} a {ps.Chegada}, orientada na chegada por {ps.OrientacaoChegada}",
        TipoPoligonalDetectadaEnum.Fechada => "fechada",
        _ => "aberta"
    };

    private static string Finalidade(FinalidadeLevantamentoEnum f) => f == FinalidadeLevantamentoEnum.GeorreferenciamentoIncra
        ? "georreferenciamento de imóvel rural (INCRA)"
        : "levantamento topográfico (NBR 13133)";

    private static void Paragrafo(StringBuilder sb, string texto, string recuo, string? recuoSeguinte = null)
    {
        const int largura = 116;
        var linha = new StringBuilder(recuo);
        bool inicio = true;
        foreach (var palavra in texto.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!inicio && linha.Length + 1 + palavra.Length > largura)
            {
                sb.AppendLine(linha.ToString());
                linha.Clear().Append(recuoSeguinte ?? recuo);
                inicio = true;
            }
            if (!inicio) linha.Append(' ');
            linha.Append(palavra);
            inicio = false;
        }
        if (linha.Length > 0) sb.AppendLine(linha.ToString());
    }

    private static string Situacao(bool dentro) => dentro ? "dentro" : "FORA";
    private static string Razao(double r) => r > 3.0 ? $"{r.ToString("0.0", Inv)}σ — ACIMA de 3σ, conferir" : $"{r.ToString("0.0", Inv)}σ";
    private static string Mm(double metros) => $"{(Math.Abs(metros) * 1000.0).ToString("0.00", Inv)} mm";
    private static string MmSinal(double metros) => $"{Sinal(metros * 1000.0, "0.00")} mm";
    private static string Seg(double s) => $"{s.ToString("0.00", Inv)}\"";
    private static string Sinal(double v, string formato) => (v >= 0 ? "+" : "-") + Math.Abs(v).ToString(formato, Inv);
    private static string Milhar(double v) => double.IsInfinity(v) ? "∞" : Math.Round(v).ToString("#,0", Inv).Replace(',', ' ');
    private static string Truncar(string? t, int n) => t == null ? string.Empty : t.Length <= n ? t : t[..(n - 1)] + "…";

    private static string Gms(double graus)
    {
        graus = ((graus % 360.0) + 360.0) % 360.0;
        double totalSeg = Math.Round(graus * 3600.0, 1);
        int g = (int)(totalSeg / 3600.0);
        int m = (int)((totalSeg - g * 3600.0) / 60.0);
        double s = totalSeg - g * 3600.0 - m * 60.0;
        return $"{g}°{m:00}'{s.ToString("00.0", Inv)}\"";
    }
}
