using System;
using System.Collections.Generic;
using System.Linq;
using TopoGente.Core.Entities;

namespace TopoGente.Core.Services;

/// <summary>Como a poligonal detectada começa e termina.</summary>
public enum TipoPoligonalDetectadaEnum
{
    /// <summary>Volta à partida com o ângulo de fechamento medido: fechamento angular e linear.</summary>
    Fechada,

    /// <summary>Laço que volta à partida sem o ângulo de fechamento (ex.: PS-1): só fechamento linear.</summary>
    FechadaNoMesmoPonto,

    /// <summary>Sai de um vértice conhecido e chega a outro (ex.: PS-2 M01 → M02).</summary>
    ApoiadaEmDoisPontos,

    /// <summary>Não chega a nenhum vértice conhecido: sem fechamento.</summary>
    Aberta
}

/// <summary>Uma ocupação (STN) da caderneta: estação, nº da ocupação daquela estação, linha e ré.</summary>
public sealed record OcupacaoDetectada(string Estacao, int NumeroOcupacao, int Linha, string? Re)
{
    public string Rotulo => $"{Estacao} ocupação {NumeroOcupacao} (linha {Linha})";
}

/// <summary>Um lance De → Para de uma poligonal detectada.</summary>
public sealed record LanceDetectado
{
    public required string De { get; init; }
    public required string Para { get; init; }

    /// <summary>Ocupações de De que medem o ângulo ré → De → Para (séries; 2 ou mais = séries repetidas).</summary>
    public required IReadOnlyList<OcupacaoDetectada> Series { get; init; }

    /// <summary>Linha e descritor da visada De → Para da 1ª série.</summary>
    public int LinhaVisada { get; init; }
    public string Descritor { get; init; } = string.Empty;

    /// <summary>O descritor não é de vante ("V", "VANTE"...): a vante só foi reconhecida pela topologia.</summary>
    public bool DescritorNaoPadrao { get; init; }
}

/// <summary>Uma poligonal achada na caderneta pela topologia das ocupações.</summary>
public sealed record PoligonalDetectada
{
    /// <summary>"PP", "PS-1", "PS-2"... na ordem da caderneta.</summary>
    public required string Nome { get; init; }
    public required TipoPoligonalDetectadaEnum Tipo { get; init; }
    public required string Partida { get; init; }
    public string? Re { get; init; }

    /// <summary>Vértice de chegada (a própria partida no laço); null na aberta.</summary>
    public string? Chegada { get; init; }

    /// <summary>Ponto visado na chegada para medir o ângulo de fechamento; null se não houver (só fechamento linear).</summary>
    public string? OrientacaoChegada { get; init; }

    /// <summary>Estações em ordem, da partida à chegada (inclusive).</summary>
    public required IReadOnlyList<string> Estacoes { get; init; }
    public required IReadOnlyList<LanceDetectado> Lances { get; init; }

    /// <summary>Poligonal em que esta se apoia (null na principal).</summary>
    public string? ApoiadaEm { get; init; }

    /// <summary>Ocupação de onde a poligonal parte.</summary>
    public required OcupacaoDetectada OcupacaoPartida { get; init; }

    public bool PossuiFechamentoAngular => Tipo == TipoPoligonalDetectadaEnum.Fechada || OrientacaoChegada != null;
}

/// <summary>Resultado da detecção: a principal, as secundárias, as abertas e o que sobrou.</summary>
public sealed record RedePoligonal
{
    public PoligonalDetectada? Principal { get; init; }

    /// <summary>Poligonais que saem de um vértice já detectado e chegam a um vértice conhecido (PS candidatas).</summary>
    public IReadOnlyList<PoligonalDetectada> Secundarias { get; init; } = Array.Empty<PoligonalDetectada>();

    /// <summary>Caminhamentos que não chegam a nenhum vértice conhecido.</summary>
    public IReadOnlyList<PoligonalDetectada> Abertas { get; init; } = Array.Empty<PoligonalDetectada>();

    /// <summary>Ocupações que não entram em nenhuma poligonal (nem como série repetida).</summary>
    public IReadOnlyList<OcupacaoDetectada> EstacoesOrfas { get; init; } = Array.Empty<OcupacaoDetectada>();

    public IReadOnlyList<string> Avisos { get; init; } = Array.Empty<string>();

    public IEnumerable<PoligonalDetectada> Todas =>
        (Principal == null ? Enumerable.Empty<PoligonalDetectada>() : new[] { Principal }).Concat(Secundarias).Concat(Abertas);
}

/// <summary>
/// T4 (D11 A4): acha as poligonais de uma caderneta pela topologia, sem confiar na descrição da visada (na caderneta
/// de referência as vantes da PS-1 são "AUX3", "AUX4" e "AUX05"). Regra, a mesma com que o Civil 3D monta a
/// poligonal a partir da estação inicial e da ré:
/// <list type="bullet">
/// <item>só nomes ocupados por STN são vértices;</item>
/// <item>há lance X → P quando uma ocupação de X visa P e P é ocupado depois com ré X;</item>
/// <item>a caminhada segue os lances em ordem da caderneta; ao visar a partida, a poligonal fecha; sem sucessor,
/// chega ao vértice conhecido visado (apoiada em dois pontos) ou fica aberta;</item>
/// <item>ocupações de um vértice com a mesma ré e a mesma vante de um lance são séries repetidas desse ângulo;</item>
/// <item>lances não usados que saem de um vértice detectado iniciam outra poligonal (secundária).</item>
/// </list>
/// Só detecta: não calcula nem decide aprovação.
/// </summary>
public static class DetectorRedePoligonal
{
    private sealed class Ocupacao
    {
        public required int Indice { get; init; }
        public required Estacao Estacao { get; init; }
        public required OcupacaoDetectada Dados { get; init; }
        public string Nome => Dados.Estacao;
        public string? Re => Dados.Re;

        /// <summary>Visadas com distância a outro ponto (exclui o BS sem distância), em ordem da caderneta.</summary>
        public required IReadOnlyList<LeituraEstacaoTotal> Visadas { get; init; }

        public LeituraEstacaoTotal? Visada(string alvo) => Visadas.FirstOrDefault(v => Mesmo(v.PontoVisado, alvo));
        public bool Visa(string alvo) => Visada(alvo) != null;
    }

    /// <param name="ocupacoes">Ocupações como o leitor entrega (uma por STN, na ordem da caderneta, sem unificar).</param>
    /// <param name="partida">Estação de partida da principal; null = a 1ª ocupação com ré.</param>
    public static RedePoligonal Detectar(IReadOnlyList<Estacao> ocupacoes, string? partida = null)
    {
        ArgumentNullException.ThrowIfNull(ocupacoes);

        var lista = MontarOcupacoes(ocupacoes);
        var vertices = new HashSet<string>(lista.Select(o => o.Nome), StringComparer.OrdinalIgnoreCase);
        var usadas = new HashSet<int>();
        var avisos = new List<string>();

        var inicio = lista.FirstOrDefault(o => o.Re != null && (partida == null || Mesmo(o.Nome, partida)));
        if (inicio == null)
        {
            return new RedePoligonal
            {
                EstacoesOrfas = lista.Select(o => o.Dados).ToList(),
                Avisos = new[] { partida == null ? "Nenhuma ocupação com ré: não há poligonal a detectar." : $"Nenhuma ocupação de '{partida}' com ré." }
            };
        }

        var principal = Caminhar(lista, inicio, "PP", null, Array.Empty<PoligonalDetectada>(), usadas);
        var detectadas = new List<PoligonalDetectada> { principal };
        var secundarias = new List<PoligonalDetectada>();
        var abertas = new List<PoligonalDetectada>();

        // Ramos: ocupação ainda não usada que é sucessora (lance) de uma ocupação de vértice já detectado.
        bool achou = true;
        while (achou)
        {
            achou = false;
            // j é o 1º vértice novo do ramo; uma reocupação de vértice conhecido (M01 da PS-2) é a partida, não o 1º passo.
            var conhecidosAgora = new HashSet<string>(detectadas.SelectMany(p => p.Estacoes), StringComparer.OrdinalIgnoreCase);
            foreach (var j in lista.Where(o => !usadas.Contains(o.Indice) && o.Re != null && !conhecidosAgora.Contains(o.Nome)))
            {
                var baseDetectada = detectadas.FirstOrDefault(p => p.Estacoes.Contains(j.Re!, StringComparer.OrdinalIgnoreCase));
                if (baseDetectada == null) continue;

                // Ocupação de partida: a última, antes de j, do vértice-base que visa j.
                var origem = lista.LastOrDefault(o => o.Indice < j.Indice && Mesmo(o.Nome, j.Re) && o.Visa(j.Nome) && o.Re != null);
                if (origem == null || Mesmo(j.Nome, origem.Re)) continue;

                string nome = $"PS-{secundarias.Count + abertas.Count + 1}";
                var ramo = Caminhar(lista, origem, nome, baseDetectada.Nome, detectadas, usadas, primeiroPasso: j);
                detectadas.Add(ramo);
                (ramo.Tipo == TipoPoligonalDetectadaEnum.Aberta ? abertas : secundarias).Add(ramo);
                achou = true;
                break;
            }
        }

        // Vértices visados fora dos lances: conferência ou irradiação com nome de vértice (D11 A4).
        var lancesConhecidos = new HashSet<(string, string)>(detectadas.SelectMany(p => p.Lances)
            .SelectMany(l => new[] { (l.De.ToUpperInvariant(), l.Para.ToUpperInvariant()), (l.Para.ToUpperInvariant(), l.De.ToUpperInvariant()) }));
        foreach (var p in detectadas.Where(p => p.OrientacaoChegada != null && p.Chegada != null))
            lancesConhecidos.Add((p.Chegada!.ToUpperInvariant(), p.OrientacaoChegada!.ToUpperInvariant()));
        foreach (var o in lista)
            foreach (var v in o.Visadas.Where(v => vertices.Contains(v.PontoVisado) && !Mesmo(v.PontoVisado, o.Re)))
                if (!lancesConhecidos.Contains((o.Nome.ToUpperInvariant(), v.PontoVisado.Trim().ToUpperInvariant())))
                    avisos.Add($"Linha {v.OrdemArquivo}: {o.Dados.Rotulo} visa o vértice '{v.PontoVisado}' fora dos lances detectados " +
                               "(visada de conferência ou ponto com o mesmo nome de um vértice).");

        foreach (var p in detectadas.Where(p => p.Lances.Any(l => l.DescritorNaoPadrao)))
            avisos.Add($"{p.Nome}: vantes reconhecidas pela sequência das ocupações, mas com código de visada que não é de vante: " +
                       string.Join(", ", p.Lances.Where(l => l.DescritorNaoPadrao).Select(l => $"{l.De} → {l.Para} \"{l.Descritor}\" (linha {l.LinhaVisada})")) + ".");

        return new RedePoligonal
        {
            Principal = principal,
            Secundarias = secundarias,
            Abertas = abertas,
            EstacoesOrfas = lista.Where(o => !usadas.Contains(o.Indice)).Select(o => o.Dados).ToList(),
            Avisos = avisos
        };
    }

    private static PoligonalDetectada Caminhar(
        List<Ocupacao> lista, Ocupacao inicio, string nome, string? apoiadaEm,
        IReadOnlyList<PoligonalDetectada> anteriores, HashSet<int> usadas, Ocupacao? primeiroPasso = null)
    {
        var conhecidos = new HashSet<string>(anteriores.SelectMany(p => p.Estacoes), StringComparer.OrdinalIgnoreCase);
        var estacoes = new List<string> { inicio.Nome };
        var ocupacoesDoCaminho = new List<Ocupacao> { inicio };
        usadas.Add(inicio.Indice);

        var atual = inicio;
        string? chegada = null;
        while (true)
        {
            // 1) Volta à partida (laço ou poligonal fechada); exige ao menos 3 vértices.
            if (estacoes.Count >= 3 && atual.Visa(inicio.Nome) && !Mesmo(atual.Re, inicio.Nome))
            {
                chegada = inicio.Nome;
                break;
            }

            // 2) Próximo lance: ocupação posterior de um vértice novo, com ré na estação atual, que a atual visa.
            var proxima = primeiroPasso ?? lista.FirstOrDefault(o =>
                o.Indice > atual.Indice && !usadas.Contains(o.Indice) && Mesmo(o.Re, atual.Nome) && atual.Visa(o.Nome)
                && !estacoes.Contains(o.Nome, StringComparer.OrdinalIgnoreCase) && !conhecidos.Contains(o.Nome));
            primeiroPasso = null;
            if (proxima != null)
            {
                estacoes.Add(proxima.Nome);
                ocupacoesDoCaminho.Add(proxima);
                usadas.Add(proxima.Indice);
                atual = proxima;
                continue;
            }

            // 3) Chega a um vértice conhecido (de outra poligonal) visado pela estação atual.
            var alvo = atual.Visadas.Select(v => v.PontoVisado.Trim())
                .FirstOrDefault(n => conhecidos.Contains(n) && !Mesmo(n, atual.Re));
            chegada = alvo;
            break;
        }

        if (chegada != null) estacoes.Add(chegada);

        // Lances, com as séries: ocupações do vértice com a mesma ré e que visam a mesma vante.
        var lances = new List<LanceDetectado>();
        for (int k = 0; k + 1 < estacoes.Count; k++)
        {
            string de = estacoes[k], para = estacoes[k + 1];
            string? re = k == 0 ? inicio.Re : estacoes[k - 1];
            var principalDoVertice = ocupacoesDoCaminho[k];
            var series = lista.Where(o => Mesmo(o.Nome, de) && Mesmo(o.Re, re) && o.Visa(para)
                                          && (o == principalDoVertice || !usadas.Contains(o.Indice)))
                .ToList();
            foreach (var s in series) usadas.Add(s.Indice);

            var visada = principalDoVertice.Visada(para) ?? series.Select(s => s.Visada(para)).FirstOrDefault(v => v != null);
            string descritor = visada?.Observacao?.Trim() ?? string.Empty;
            lances.Add(new LanceDetectado
            {
                De = de,
                Para = para,
                Series = series.Select(s => s.Dados).ToList(),
                LinhaVisada = visada?.OrdemArquivo ?? 0,
                Descritor = descritor,
                DescritorNaoPadrao = !EhDescritorDeVante(descritor)
            });
        }

        // Orientação na chegada: ocupação posterior da chegada, com ré na última estação, que visa um ponto conhecido.
        string? orientacao = null;
        bool fechada = false;
        if (chegada != null)
        {
            var ultima = ocupacoesDoCaminho[^1];
            if (Mesmo(chegada, inicio.Nome) && Mesmo(inicio.Re, ultima.Nome))
            {
                // A ré da partida é a última estação: o ângulo na partida (ré → partida → 2ª estação) fecha o polígono.
                fechada = true;
                orientacao = estacoes.Count > 1 ? estacoes[1] : null;
            }
            else
            {
                var reocupacao = lista.FirstOrDefault(o => o.Indice > ultima.Indice && Mesmo(o.Nome, chegada) && Mesmo(o.Re, ultima.Nome)
                    && o.Visadas.Any(v => (conhecidos.Contains(v.PontoVisado.Trim()) || estacoes.Contains(v.PontoVisado.Trim(), StringComparer.OrdinalIgnoreCase)
                                           || Mesmo(v.PontoVisado, inicio.Re)) && !Mesmo(v.PontoVisado, ultima.Nome)));
                if (reocupacao != null)
                {
                    usadas.Add(reocupacao.Indice);
                    orientacao = reocupacao.Visadas.Select(v => v.PontoVisado.Trim())
                        .First(n => (conhecidos.Contains(n) || estacoes.Contains(n, StringComparer.OrdinalIgnoreCase) || Mesmo(n, inicio.Re)) && !Mesmo(n, ultima.Nome));
                    fechada = Mesmo(chegada, inicio.Nome);
                }
            }
        }

        var tipo = chegada == null
            ? TipoPoligonalDetectadaEnum.Aberta
            : Mesmo(chegada, inicio.Nome)
                ? (fechada ? TipoPoligonalDetectadaEnum.Fechada : TipoPoligonalDetectadaEnum.FechadaNoMesmoPonto)
                : TipoPoligonalDetectadaEnum.ApoiadaEmDoisPontos;

        return new PoligonalDetectada
        {
            Nome = nome,
            Tipo = tipo,
            Partida = inicio.Nome,
            Re = inicio.Re,
            Chegada = chegada,
            OrientacaoChegada = orientacao,
            Estacoes = estacoes,
            Lances = lances,
            ApoiadaEm = apoiadaEm,
            OcupacaoPartida = inicio.Dados
        };
    }

    private static List<Ocupacao> MontarOcupacoes(IReadOnlyList<Estacao> ocupacoes)
    {
        var contagem = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var lista = new List<Ocupacao>();
        foreach (var e in ocupacoes)
        {
            var leituras = e.Leituras.OrderBy(l => l.OrdemArquivo).ToList();
            if (leituras.Count == 0) continue; // STN repetido sem nenhuma leitura (121377, linhas 4 e 5)

            string nome = e.Nome.Trim();
            contagem[nome] = contagem.TryGetValue(nome, out int n) ? n + 1 : 1;
            var re = leituras.FirstOrDefault(EhRe)?.PontoVisado?.Trim();
            lista.Add(new Ocupacao
            {
                Indice = lista.Count,
                Estacao = e,
                Dados = new OcupacaoDetectada(nome, contagem[nome], leituras[0].OrdemArquivo, re),
                Visadas = leituras.Where(l => l.DistanciaInclinada > 0 && !string.IsNullOrWhiteSpace(l.PontoVisado)).ToList()
            });
        }
        return lista;
    }

    private static bool EhRe(LeituraEstacaoTotal l) =>
        l.Tipo is TipoLeitura.Re or TipoLeitura.ReLocal || string.Equals(l.Purpose, "re", StringComparison.OrdinalIgnoreCase);

    private static bool EhDescritorDeVante(string descritor) =>
        descritor.Trim().ToUpperInvariant() is "V" or "VT" or "VANTE" or "FORE";

    private static bool Mesmo(string? a, string? b) =>
        a != null && b != null && string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
}
