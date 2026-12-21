using System;
using System.Collections.Generic;
using System.Linq;
using TopoGente.Core.Entities;

namespace TopoGente.Core.Services;

/// <summary>Desvio-padrão de um ponto (mm) usado como apoio da propagação: base conhecida ou vértice já determinado.</summary>
public sealed record SigmaPonto(double SigmaEMm, double SigmaNMm, double SigmaZMm)
{
    public static readonly SigmaPonto Zero = new(0, 0, 0);
    public double Sigma2DMm => Math.Sqrt(SigmaEMm * SigmaEMm + SigmaNMm * SigmaNMm);
}

/// <summary>De onde veio o desvio-padrão adotado do vértice (NBR 13133:2021, L.1.5: o mais preciso dos dois sentidos).</summary>
public enum SentidoPropagacaoEnum
{
    DaPartida,
    DaChegada
}

/// <summary>Desvio-padrão das coordenadas de um vértice (NBR 13133:2021, 5.6.7), em mm.</summary>
public sealed record SigmaVertice(string Nome, double SigmaEMm, double SigmaNMm, double SigmaZMm,
    SentidoPropagacaoEnum SentidoPlanimetria, SentidoPropagacaoEnum SentidoAltimetria)
{
    public double Sigma2DMm => Math.Sqrt(SigmaEMm * SigmaEMm + SigmaNMm * SigmaNMm);
    public SigmaPonto ComoApoio => new(SigmaEMm, SigmaNMm, SigmaZMm);
}

/// <summary>
/// Entrada da propagação de uma poligonal: sequência de vértices, lances com os desvios-padrão das observações,
/// coordenadas (compensadas) e os desvios-padrão dos pontos de apoio.
/// </summary>
public sealed record EntradaPropagacaoPrecisao
{
    /// <summary>Vértices na ordem do caminhamento: o primeiro é a partida e o último a chegada (igual à partida na fechada).</summary>
    public required IReadOnlyList<string> Sequencia { get; init; }

    /// <summary>Lance k: Sequencia[k] → Sequencia[k+1], ângulo medido em Sequencia[k] a partir da ré.</summary>
    public required IReadOnlyList<ObservacaoLance> Lances { get; init; }

    /// <summary>Ré da partida (orientação).</summary>
    public required string RePartida { get; init; }

    /// <summary>Coordenadas de todos os pontos envolvidos (vértices, ré, bases).</summary>
    public required IReadOnlyDictionary<string, PontoCoordenada> Coordenadas { get; init; }

    /// <summary>
    /// Desvio-padrão dos pontos conhecidos: partida, ré da partida, chegada e orientação da chegada. Na principal,
    /// zero (sistema de referência do levantamento); na secundária, o σ dos vértices da principal (5.3.2).
    /// </summary>
    public required IReadOnlyDictionary<string, SigmaPonto> Apoios { get; init; }

    /// <summary>Ponto visado na chegada para orientar (fechamento angular), com o σ do ângulo medido lá; null se não houver.</summary>
    public string? OrientacaoChegada { get; init; }
    public double SigmaAnguloChegadaSegundos { get; init; }
}

/// <summary>
/// Propagação simplificada das precisões dos vértices de uma poligonal (NBR 13133:2021, 5.6.7 e 5.6.8):
/// cada passo pelo método polar do Anexo E.1 (σ da estação, da ré, do ângulo e da distância), a cota pelo F.3,
/// nos dois sentidos do Anexo L (da partida, L.1.2; da chegada, L.1.3/L.1.4), adotando por vértice o resultado
/// mais preciso (L.1.5). Sem covariâncias: o resultado é conservador em relação ao ajustamento matricial.
/// </summary>
/// <remarks>
/// O sentido da chegada só existe na planimetria quando há como orientar o primeiro passo dali: na fechada cuja
/// ré da partida é o último vértice (o azimute é a própria orientação) ou com visada de orientação na chegada.
/// A cota não depende de orientação: da chegada sempre que ela é conhecida.
/// </remarks>
public static class PropagacaoPrecisaoPoligonal
{
    public static IReadOnlyList<SigmaVertice> Propagar(EntradaPropagacaoPrecisao e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e.Sequencia.Count < 2 || e.Lances.Count != e.Sequencia.Count - 1)
            throw new ArgumentException("A sequência deve ter um lance a menos que o número de vértices.", nameof(e));
        if (e.Lances.Any(l => l.Precisao == null))
            throw new ArgumentException("Todos os lances precisam dos desvios-padrão das observações.", nameof(e));

        string partida = e.Sequencia[0];
        string chegada = e.Sequencia[^1];
        var bases = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { partida, chegada };

        var daPartida = SentidoDaPartida(e, bases);
        var daChegada = SentidoDaChegada(e, bases);
        var cotaDaChegada = CotaDaChegada(e, bases);

        var resultado = new List<SigmaVertice>();
        var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var nome in e.Sequencia)
        {
            if (bases.Contains(nome) || !vistos.Add(nome) || !daPartida.TryGetValue(nome, out var ida)) continue;

            var plan = ida;
            var sentidoPlan = SentidoPropagacaoEnum.DaPartida;
            if (daChegada != null && daChegada.TryGetValue(nome, out var volta) && volta.Sigma2DMm < ida.Sigma2DMm)
            {
                plan = volta;
                sentidoPlan = SentidoPropagacaoEnum.DaChegada;
            }

            double sz = ida.SigmaZMm;
            var sentidoZ = SentidoPropagacaoEnum.DaPartida;
            if (cotaDaChegada != null && cotaDaChegada.TryGetValue(nome, out var zVolta) && zVolta < sz)
            {
                sz = zVolta;
                sentidoZ = SentidoPropagacaoEnum.DaChegada;
            }
            resultado.Add(new SigmaVertice(nome, plan.SigmaEMm, plan.SigmaNMm, sz, sentidoPlan, sentidoZ));
        }
        return resultado;
    }

    // ------------------------------------------------------------------ sentidos

    /// <summary>L.1.2: da partida para frente; passo k usa a ré da partida (k = 0) ou o vértice anterior.</summary>
    private static Dictionary<string, SigmaPonto> SentidoDaPartida(EntradaPropagacaoPrecisao e, HashSet<string> bases)
    {
        var atual = new Dictionary<string, SigmaPonto>(StringComparer.OrdinalIgnoreCase);
        for (int k = 0; k < e.Lances.Count; k++)
        {
            string estacao = e.Sequencia[k], vante = e.Sequencia[k + 1];
            if (bases.Contains(vante)) continue;
            string re = k == 0 ? e.RePartida : e.Sequencia[k - 1];
            var sEst = SigmaDe(estacao, atual, e.Apoios);
            // Na partida a ré é a orientação: vale o σ dela como apoio, mesmo que seja também vértice da poligonal.
            var sRe = k == 0 ? Apoio(re, e.Apoios) : SigmaDe(re, atual, e.Apoios);
            double sAzRe = SigmaAzimuteSegundos(Coord(e, estacao), Coord(e, re), sEst, sRe);
            double sAz = Math.Sqrt(sAzRe * sAzRe + Quad(e.Lances[k].Precisao!.SigmaAnguloSegundos));
            var p = e.Lances[k].Precisao!;
            atual[vante] = Passo(Coord(e, estacao), Coord(e, vante), e.Lances[k].DistanciaHorizontalM, sEst, sAz, p.SigmaDistanciaHorizontalMm, p.SigmaDesnivelMm);
        }
        return atual;
    }

    /// <summary>
    /// L.1.3 (uma base, fechada) e L.1.4 (duas bases): da chegada para trás, quando há como orientar o primeiro passo.
    /// </summary>
    private static Dictionary<string, SigmaPonto>? SentidoDaChegada(EntradaPropagacaoPrecisao e, HashSet<string> bases)
    {
        int n = e.Sequencia.Count - 1;           // índice da chegada
        string chegada = e.Sequencia[n];
        string primeiro = e.Sequencia[n - 1];     // primeiro vértice a determinar, voltando

        double sAzPrimeiro;
        var sChegada = Apoio(chegada, e.Apoios);
        if (Mesmo(chegada, e.Sequencia[0]) && Mesmo(primeiro, e.RePartida))
        {
            // Fechada com a ré da partida como último vértice: o azimute chegada → último é a própria orientação.
            sAzPrimeiro = SigmaAzimuteSegundos(Coord(e, chegada), Coord(e, primeiro), sChegada, Apoio(primeiro, e.Apoios));
        }
        else if (e.OrientacaoChegada is string o && e.Apoios.ContainsKey(o) && e.Coordenadas.ContainsKey(o))
        {
            double sAzRe = SigmaAzimuteSegundos(Coord(e, chegada), Coord(e, o), sChegada, Apoio(o, e.Apoios));
            sAzPrimeiro = Math.Sqrt(sAzRe * sAzRe + Quad(e.SigmaAnguloChegadaSegundos));
        }
        else
        {
            return null;
        }

        var atual = new Dictionary<string, SigmaPonto>(StringComparer.OrdinalIgnoreCase);
        for (int j = n; j >= 1; j--)
        {
            string estacao = e.Sequencia[j], vante = e.Sequencia[j - 1];
            if (bases.Contains(vante)) continue;
            var lance = e.Lances[j - 1];       // vante → estação, percorrido ao contrário
            var sEst = j == n ? sChegada : SigmaDe(estacao, atual, e.Apoios);
            double sAz;
            if (j == n)
            {
                sAz = sAzPrimeiro;
            }
            else
            {
                // Ângulo medido na estação (lance j), com ré e vante trocadas: mesmo σ.
                string re = e.Sequencia[j + 1];
                var sRe = j + 1 == n ? sChegada : SigmaDe(re, atual, e.Apoios);
                double sAzRe = SigmaAzimuteSegundos(Coord(e, estacao), Coord(e, re), sEst, sRe);
                sAz = Math.Sqrt(sAzRe * sAzRe + Quad(e.Lances[j].Precisao!.SigmaAnguloSegundos));
            }
            var p = lance.Precisao!;
            atual[vante] = Passo(Coord(e, estacao), Coord(e, vante), lance.DistanciaHorizontalM, sEst, sAz, p.SigmaDistanciaHorizontalMm, p.SigmaDesnivelMm);
        }
        return atual;
    }

    /// <summary>F.3 voltando da chegada: só desníveis, então vale sempre que a chegada é conhecida.</summary>
    private static Dictionary<string, double>? CotaDaChegada(EntradaPropagacaoPrecisao e, HashSet<string> bases)
    {
        int n = e.Sequencia.Count - 1;
        if (!e.Apoios.ContainsKey(e.Sequencia[n])) return null;
        var atual = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        double sz = e.Apoios[e.Sequencia[n]].SigmaZMm;
        for (int j = n; j >= 1; j--)
        {
            string vante = e.Sequencia[j - 1];
            if (bases.Contains(vante)) break;
            sz = Math.Sqrt(sz * sz + Quad(e.Lances[j - 1].Precisao!.SigmaDesnivelMm));
            atual[vante] = sz;
        }
        return atual;
    }

    // ------------------------------------------------------------------ fórmulas (Anexo E.1 e F.3)

    /// <summary>
    /// Um passo do método polar (E.1), em mm: σX² = σX0² + (sen Az·σDH)² + (DH·cos Az·σAz/ρ)², σY análogo;
    /// cota (F.3): σZ² = σZ0² + σDN².
    /// </summary>
    public static SigmaPonto Passo(PontoCoordenada estacao, PontoCoordenada vante, double distanciaHorizontalM,
        SigmaPonto sigmaEstacao, double sigmaAzimuteSegundos, double sigmaDhMm, double sigmaDnMm)
    {
        double az = Math.Atan2(vante.X - estacao.X, vante.Y - estacao.Y);
        double termoAz = distanciaHorizontalM * 1000.0 * sigmaAzimuteSegundos / ModeloErroAPriori.Rho;
        double sx = Math.Sqrt(Quad(sigmaEstacao.SigmaEMm) + Quad(Math.Sin(az) * sigmaDhMm) + Quad(Math.Cos(az) * termoAz));
        double sy = Math.Sqrt(Quad(sigmaEstacao.SigmaNMm) + Quad(Math.Cos(az) * sigmaDhMm) + Quad(Math.Sin(az) * termoAz));
        double sz = Math.Sqrt(Quad(sigmaEstacao.SigmaZMm) + Quad(sigmaDnMm));
        return new SigmaPonto(sx, sy, sz);
    }

    /// <summary>
    /// σ do azimute estação → ré pelas coordenadas (E.1), em ″:
    /// ρ·√( (ΔY/DH²)²·(σXré² + σX0²) + (ΔX/DH²)²·(σYré² + σY0²) ), com σ em metros.
    /// </summary>
    public static double SigmaAzimuteSegundos(PontoCoordenada estacao, PontoCoordenada re, SigmaPonto sigmaEstacao, SigmaPonto sigmaRe)
    {
        double dx = re.X - estacao.X, dy = re.Y - estacao.Y;
        double d2 = dx * dx + dy * dy;
        if (d2 < 1e-12) return 0.0;
        double termoX = Quad(dy / d2) * (Quad(sigmaRe.SigmaEMm / 1000.0) + Quad(sigmaEstacao.SigmaEMm / 1000.0));
        double termoY = Quad(dx / d2) * (Quad(sigmaRe.SigmaNMm / 1000.0) + Quad(sigmaEstacao.SigmaNMm / 1000.0));
        return ModeloErroAPriori.Rho * Math.Sqrt(termoX + termoY);
    }

    // ------------------------------------------------------------------ apoio

    private static SigmaPonto SigmaDe(string nome, Dictionary<string, SigmaPonto> atual, IReadOnlyDictionary<string, SigmaPonto> apoios) =>
        atual.TryGetValue(nome, out var s) ? s : Apoio(nome, apoios);

    private static SigmaPonto Apoio(string nome, IReadOnlyDictionary<string, SigmaPonto> apoios) =>
        apoios.TryGetValue(nome, out var s)
            ? s
            : throw new DadosInsuficientesException($"Sem desvio-padrão de apoio para '{nome}'.");

    private static PontoCoordenada Coord(EntradaPropagacaoPrecisao e, string nome) =>
        e.Coordenadas.TryGetValue(nome, out var p)
            ? p
            : throw new DadosInsuficientesException($"Sem coordenadas de '{nome}' para propagar as precisões.");

    private static bool Mesmo(string? a, string? b) =>
        a != null && b != null && string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    private static double Quad(double x) => x * x;
}
