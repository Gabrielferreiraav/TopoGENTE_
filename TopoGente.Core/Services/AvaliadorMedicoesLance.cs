using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Serialization;
using TopoGente.Core.Entities;
using TopoGente.Core.Utilities;

namespace TopoGente.Core.Services;

/// <summary>Grandeza de um lance avaliada pelas medições redundantes.</summary>
public enum GrandezaLanceEnum
{
    DistanciaHorizontal,
    Desnivel
}

/// <summary>Situação de uma exclusão proposta (D9): só a confirmada pelo usuário libera a aprovação.</summary>
public enum DecisaoExclusaoEnum
{
    /// <summary>Proposta pelo programa e já aplicada no cálculo, à espera do usuário: a poligonal não é aprovada.</summary>
    Pendente,

    /// <summary>O usuário confirmou: a medição fica fora da média.</summary>
    Confirmada,

    /// <summary>O usuário manteve a medição: vale a média de todas.</summary>
    Revertida
}

/// <summary>Decisão do usuário sobre uma exclusão proposta, guardada para o relatório (quem e quando).</summary>
public sealed record DecisaoExclusaoMedicao(string Chave, DecisaoExclusaoEnum Decisao, string Usuario, DateTime Data);

/// <summary>
/// Uma medição de um lance feita numa ocupação: a última visada dessa ocupação ao outro extremo (vante De → Para,
/// ou recíproca Para → De com o desnível invertido). A unidade é a ocupação, e não a linha da caderneta: leituras da
/// mesma montagem compartilham altura do instrumento e centragem e não são independentes entre si.
/// </summary>
public sealed record MedicaoLanceDto
{
    public required string Estacao { get; init; }
    public required int NumeroOcupacao { get; init; }
    /// <summary>Linha da visada usada (a última da ocupação ao outro extremo).</summary>
    public required int LinhaArquivo { get; init; }

    /// <summary>Quantas vezes a ocupação visou o outro extremo; só a última vale (reobservação substitui).</summary>
    public int Leituras { get; init; } = 1;

    /// <summary>Medida a partir do fim do lance (visada recíproca).</summary>
    public required bool Reciproca { get; init; }

    /// <summary>Valor no sentido De → Para (m).</summary>
    public required double Valor { get; init; }

    /// <summary>Desvio-padrão a priori da medição (mm), pelo perfil do instrumento.</summary>
    public required double SigmaMm { get; init; }

    /// <summary>Valor − mediana (mm).</summary>
    public double DesvioDaMedianaMm { get; init; }

    /// <summary>Ocupação de onde vem a medição (para marcar as irradiações dela). Não é serializada.</summary>
    [JsonIgnore]
    public Estacao? Ocupacao { get; init; }

    public string Rotulo => $"{Estacao} ocupação {NumeroOcupacao} (linha {LinhaArquivo}{(Leituras > 1 ? $", última de {Leituras} visadas" : string.Empty)}{(Reciproca ? ", recíproca" : string.Empty)})";
}

/// <summary>Avaliação de uma grandeza de um lance (D9): medições, valor adotado e a exclusão proposta, se houver.</summary>
public sealed record AvaliacaoGrandezaLanceDto
{
    public required GrandezaLanceEnum Grandeza { get; init; }
    public required IReadOnlyList<MedicaoLanceDto> Medicoes { get; init; }
    public double Mediana { get; init; }

    /// <summary>Valor usado no cálculo (m): média das restantes se há exclusão em vigor; senão, média de todas.</summary>
    public double ValorAdotado { get; init; }

    /// <summary>Medição apontada pela mediana e afastada além de 3σ das demais; null se nenhuma.</summary>
    public MedicaoLanceDto? ExclusaoProposta { get; init; }

    /// <summary>Desvio da proposta em relação à média das demais (mm) e limite 3σ desse desvio (mm).</summary>
    public double DesvioPropostaMm { get; init; }
    public double LimiteMm { get; init; }

    /// <summary>Situação da exclusão proposta (sem proposta: <see cref="DecisaoExclusaoEnum.Revertida"/> não se aplica; veja <see cref="ExclusaoProposta"/>).</summary>
    public DecisaoExclusaoEnum Decisao { get; init; }
    public DecisaoExclusaoMedicao? DecisaoUsuario { get; init; }

    /// <summary>Chave da exclusão proposta, para guardar a decisão do usuário.</summary>
    public string? ChaveExclusao { get; init; }

    /// <summary>A exclusão está em vigor no cálculo (pendente ou confirmada).</summary>
    public bool ExclusaoEmVigor => ExclusaoProposta != null && Decisao != DecisaoExclusaoEnum.Revertida;

    /// <summary>
    /// T15: pior par de medições (antes de qualquer exclusão) — diferença dividida pelo σ esperado da diferença,
    /// √(σi² + σj²). Até 3 a dispersão é a que o instrumento informado explica.
    /// </summary>
    public double RazaoPiorPar { get; init; }

    /// <summary>Como <see cref="RazaoPiorPar"/>, só com as medições que entram no valor adotado (sem a excluída em vigor).</summary>
    public double RazaoPiorParAdotadas { get; init; }

    /// <summary>Aviso de medições discordantes sem exclusão possível (recomenda reobservar).</summary>
    public string? Aviso { get; init; }

    public string NomeGrandeza => Grandeza == GrandezaLanceEnum.DistanciaHorizontal ? "distância horizontal" : "desnível";
}

/// <summary>Um lance da poligonal medido mais de uma vez (ida, volta, séries).</summary>
public sealed record LanceRedundanteDto
{
    public required string De { get; init; }
    public required string Para { get; init; }
    public required AvaliacaoGrandezaLanceDto DistanciaHorizontal { get; init; }
    public required AvaliacaoGrandezaLanceDto Desnivel { get; init; }

    public IEnumerable<AvaliacaoGrandezaLanceDto> Grandezas => new[] { DistanciaHorizontal, Desnivel };
    public bool PossuiPendencia => Grandezas.Any(g => g.ExclusaoEmVigor && g.Decisao == DecisaoExclusaoEnum.Pendente);
}

/// <summary>
/// D9 (escolha de implementação; a norma não tem critério para distâncias e desníveis repetidos):
/// (0) cada ocupação conta como uma medição (a última visada dela ao outro extremo); (1) a mediana só <b>identifica</b> a medição candidata (a mais afastada); (2) ela é comparada com a média das
/// demais, com limite de 3σ do desvio, σ a priori pelo perfil do instrumento (Anexo E, centragem incluída);
/// (3) a exclusão só é proposta com n ≥ 3, as demais concordando entre si (3σ da diferença) e no máximo uma por
/// lance e grandeza; (4) adotado = média das restantes; (5) sem exclusão possível e medições discordantes:
/// média de todas e aviso para reobservar. A exclusão entra pré-aplicada e a poligonal só é aprovada depois que
/// o usuário a confirma (ou reverte).
/// </summary>
public static class AvaliadorMedicoesLance
{
    public const double FatorSigma = 3.0;

    /// <summary>
    /// Avalia o lance <paramref name="de"/> → <paramref name="para"/>. Retorna null quando há uma medição só.
    /// O número de leituras por medição é 1 (cada linha da caderneta), o caso mais conservador.
    /// </summary>
    public static LanceRedundanteDto? Avaliar(
        IReadOnlyList<Estacao> todasEstacoes,
        string de,
        string para,
        PerfilInstrumento perfil,
        IReadOnlyCollection<DecisaoExclusaoMedicao>? decisoes = null)
    {
        ArgumentNullException.ThrowIfNull(todasEstacoes);
        ArgumentNullException.ThrowIfNull(perfil);
        if (string.IsNullOrWhiteSpace(de) || string.IsNullOrWhiteSpace(para)) return null;

        var dh = new List<MedicaoLanceDto>();
        var dn = new List<MedicaoLanceDto>();
        var ocupacoes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var est in todasEstacoes)
        {
            string nome = est.Nome?.Trim() ?? string.Empty;
            ocupacoes[nome] = ocupacoes.TryGetValue(nome, out int k) ? k + 1 : 1;
            bool naOrigem = Mesmo(nome, de);
            bool noFim = Mesmo(nome, para);
            if (!naOrigem && !noFim) continue;

            foreach (var l in est.Leituras)
            {
                if (!EhMedicaoDeLance(l) || l.DistanciaInclinada <= 0) continue;
                bool ida = naOrigem && Mesmo(l.PontoVisado, para);
                bool volta = noFim && Mesmo(l.PontoVisado, de);
                if (!ida && !volta) continue;

                double hi = l.AlturaInstrumento > 0 ? l.AlturaInstrumento : est.AlturaInstrumento;
                double valorDh = GeometriaTopograficaHelper.CalcularDistanciaHorizontal(l.DistanciaInclinada, l.AnguloVertical);
                double valorDn = GeometriaTopograficaHelper.CalcularDesnivel(l.DistanciaInclinada, l.AnguloVertical, hi, l.AlturaPrisma);
                double sigmaDi = ModeloErroAPriori.SigmaDistanciaInclinadaMm(perfil, l.DistanciaInclinada, 1);
                double sigmaZ = ModeloErroAPriori.SigmaZenitalSegundos(perfil, 1);

                var baseMedicao = new MedicaoLanceDto
                {
                    Estacao = nome,
                    NumeroOcupacao = ocupacoes[nome],
                    LinhaArquivo = l.OrdemArquivo,
                    Reciproca = volta,
                    Valor = valorDh,
                    SigmaMm = ModeloErroAPriori.SigmaDistanciaHorizontalMm(l.DistanciaInclinada, l.AnguloVertical, sigmaDi, sigmaZ),
                    Ocupacao = est
                };
                dh.Add(baseMedicao);
                dn.Add(baseMedicao with
                {
                    Valor = volta ? -valorDn : valorDn,
                    SigmaMm = ModeloErroAPriori.SigmaDesnivelMm(perfil, l.DistanciaInclinada, l.AnguloVertical, 1)
                });
            }
        }

        // Uma só ocupação mediu o lance (ainda que com várias leituras): nada a comparar entre montagens.
        if (dh.Select(m => (m.Estacao.ToUpperInvariant(), m.NumeroOcupacao)).Distinct().Count() < 2) return null;

        return new LanceRedundanteDto
        {
            De = de.Trim(),
            Para = para.Trim(),
            DistanciaHorizontal = AvaliarGrandeza(GrandezaLanceEnum.DistanciaHorizontal, de, para, dh, decisoes),
            Desnivel = AvaliarGrandeza(GrandezaLanceEnum.Desnivel, de, para, dn, decisoes)
        };
    }

    /// <summary>Chave estável da exclusão de uma medição (lance, grandeza e linha da caderneta).</summary>
    public static string Chave(string de, string para, GrandezaLanceEnum grandeza, int linha) =>
        string.Create(CultureInfo.InvariantCulture, $"{de.Trim().ToUpperInvariant()}->{para.Trim().ToUpperInvariant()}|{grandeza}|L{linha}");

    private static AvaliacaoGrandezaLanceDto AvaliarGrandeza(
        GrandezaLanceEnum grandeza, string de, string para, List<MedicaoLanceDto> medicoes,
        IReadOnlyCollection<DecisaoExclusaoMedicao>? decisoes)
    {
        // Uma medição por ocupação: repetições da mesma montagem não são independentes entre si. Visada repetida ao
        // mesmo extremo na mesma ocupação é reobservação (na 121377 o operador refaz o BS e mede de novo): vale a última.
        var avisosOcupacao = new List<string>();
        medicoes = medicoes
            .GroupBy(m => (m.Estacao.ToUpperInvariant(), m.NumeroOcupacao))
            .Select(g =>
            {
                var leituras = g.OrderBy(m => m.LinhaArquivo).ToList();
                if (leituras.Count > 1 && !Concordam(leituras))
                {
                    double amp = (leituras.Max(m => m.Valor) - leituras.Min(m => m.Valor)) * 1000.0;
                    avisosOcupacao.Add(string.Format(CultureInfo.InvariantCulture,
                        "{0} ocupação {1}: o lance {3} → {4} foi visado {2} vezes e as visadas diferem {6:0.0} mm em {5}; vale a última (linha {7}), que substitui as anteriores.",
                        leituras[0].Estacao, leituras[0].NumeroOcupacao, leituras.Count, de, para,
                        grandeza == GrandezaLanceEnum.DistanciaHorizontal ? "distância horizontal" : "desnível", amp, leituras[^1].LinhaArquivo));
                }
                return leituras[^1] with { Leituras = leituras.Count };
            })
            .OrderBy(m => m.LinhaArquivo)
            .ToList();

        double mediana = Mediana(medicoes.Select(m => m.Valor));
        medicoes = medicoes.Select(m => m with { DesvioDaMedianaMm = (m.Valor - mediana) * 1000.0 }).ToList();
        double mediaTodas = medicoes.Average(m => m.Valor);

        MedicaoLanceDto? proposta = null;
        double desvio = 0, limite = 0;
        if (medicoes.Count >= 3)
        {
            var candidata = medicoes.OrderByDescending(m => Math.Abs(m.DesvioDaMedianaMm)).First();
            var demais = medicoes.Where(m => !ReferenceEquals(m, candidata)).ToList();
            double mediaDemais = demais.Average(m => m.Valor);
            double sigmaMediaDemais = Math.Sqrt(demais.Sum(m => m.SigmaMm * m.SigmaMm)) / demais.Count;
            desvio = (candidata.Valor - mediaDemais) * 1000.0;
            limite = FatorSigma * Math.Sqrt(candidata.SigmaMm * candidata.SigmaMm + sigmaMediaDemais * sigmaMediaDemais);
            // Exige pelo menos 3 ocupações: a candidata e duas outras que concordem entre si.
            if (Math.Abs(desvio) > limite && Concordam(demais))
            {
                proposta = candidata;
            }
        }

        string? chave = proposta == null ? null : Chave(de, para, grandeza, proposta.LinhaArquivo);
        var decisaoUsuario = chave == null ? null : decisoes?.LastOrDefault(d => string.Equals(d.Chave, chave, StringComparison.OrdinalIgnoreCase));
        var decisao = decisaoUsuario?.Decisao ?? DecisaoExclusaoEnum.Pendente;
        bool emVigor = proposta != null && decisao != DecisaoExclusaoEnum.Revertida;

        double adotado = emVigor ? medicoes.Where(m => !ReferenceEquals(m, proposta)).Average(m => m.Valor) : mediaTodas;

        string? aviso = avisosOcupacao.Count > 0 ? string.Join(" ", avisosOcupacao) : null;
        if (!emVigor && !Concordam(medicoes))
        {
            double amplitude = (medicoes.Max(m => m.Valor) - medicoes.Min(m => m.Valor)) * 1000.0;
            string nomeGrandeza = grandeza == GrandezaLanceEnum.DistanciaHorizontal ? "distância horizontal" : "desnível";
            aviso = (aviso == null ? string.Empty : aviso + " ") + string.Format(CultureInfo.InvariantCulture,
                "Lance {0} → {1}: as {2} medições de {3} discordam entre si mais do que o instrumento explica (amplitude {4:0.0} mm) " +
                "{5}. Foi adotada a média de todas; recomenda-se reobservar o lance.",
                de, para, medicoes.Count, nomeGrandeza, amplitude,
                proposta != null ? "e o usuário manteve a medição que seria excluída" : "e nenhuma delas se destaca sozinha como a errada");
        }

        return new AvaliacaoGrandezaLanceDto
        {
            Grandeza = grandeza,
            Medicoes = medicoes,
            Mediana = mediana,
            ValorAdotado = adotado,
            ExclusaoProposta = proposta,
            DesvioPropostaMm = desvio,
            LimiteMm = limite,
            Decisao = decisao,
            DecisaoUsuario = decisaoUsuario,
            ChaveExclusao = chave,
            RazaoPiorPar = RazaoPiorPar(medicoes),
            RazaoPiorParAdotadas = RazaoPiorPar(emVigor ? medicoes.Where(m => !ReferenceEquals(m, proposta)).ToList() : medicoes),
            Aviso = aviso
        };
    }

    /// <summary>Maior |vi − vj| / √(σi² + σj²) entre as medições (T15).</summary>
    private static double RazaoPiorPar(IReadOnlyList<MedicaoLanceDto> medicoes)
    {
        double pior = 0;
        for (int i = 0; i < medicoes.Count; i++)
            for (int j = i + 1; j < medicoes.Count; j++)
            {
                double sigma = Math.Sqrt(medicoes[i].SigmaMm * medicoes[i].SigmaMm + medicoes[j].SigmaMm * medicoes[j].SigmaMm);
                if (sigma > 0) pior = Math.Max(pior, Math.Abs(medicoes[i].Valor - medicoes[j].Valor) * 1000.0 / sigma);
            }
        return pior;
    }

    /// <summary>Todas as medições concordam duas a duas dentro de 3σ da diferença.</summary>
    private static bool Concordam(IReadOnlyList<MedicaoLanceDto> medicoes)
    {
        for (int i = 0; i < medicoes.Count; i++)
            for (int j = i + 1; j < medicoes.Count; j++)
            {
                double dif = Math.Abs(medicoes[i].Valor - medicoes[j].Valor) * 1000.0;
                double lim = FatorSigma * Math.Sqrt(medicoes[i].SigmaMm * medicoes[i].SigmaMm + medicoes[j].SigmaMm * medicoes[j].SigmaMm);
                if (dif > lim) return false;
            }
        return true;
    }

    private static double Mediana(IEnumerable<double> valores)
    {
        var v = valores.OrderBy(x => x).ToArray();
        int n = v.Length;
        return n % 2 == 1 ? v[n / 2] : (v[n / 2 - 1] + v[n / 2]) / 2.0;
    }

    /// <summary>
    /// Toda visada de um extremo do lance para o outro é uma medição dele, seja qual for o descritor: na caderneta
    /// real a ré de M00 para M03 tem descritor "E" e vira "irradiação" (o descritor não é confiável). Só as
    /// auxiliares ficam de fora.
    /// </summary>
    private static bool EhMedicaoDeLance(LeituraEstacaoTotal l) => l.Tipo != TipoLeitura.Auxiliar;

    private static bool Mesmo(string? a, string? b) =>
        string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);
}
