using System;
using System.Collections.Generic;
using System.Linq;
using TopoGente.Core.Entities;

namespace TopoGente.Core.Services;

/// <summary>Desvios-padrão dos vértices da principal e de cada secundária calculada (NBR 13133:2021, 5.6.7).</summary>
public sealed record ResultadoPrecisaoRede
{
    public IReadOnlyList<SigmaVertice> Principal { get; init; } = Array.Empty<SigmaVertice>();
    public IReadOnlyDictionary<string, IReadOnlyList<SigmaVertice>> Secundarias { get; init; } =
        new Dictionary<string, IReadOnlyList<SigmaVertice>>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Partida da principal, tomada como sem erro (referência das precisões).</summary>
    public string? Partida { get; init; }

    /// <summary>Ré da partida: a direção partida → ré (orientação) é sem erro; o ponto, como vértice, tem σ próprio.</summary>
    public string? RePartida { get; init; }

    /// <summary>Frase da referência para os relatórios: o ponto e a direção sem erro.</summary>
    public string TextoReferencia => Partida == null
        ? string.Empty
        : RePartida == null || string.Equals(Partida, RePartida, StringComparison.OrdinalIgnoreCase)
            ? $"{Partida} sem erro"
            : $"{Partida} e a orientação {Partida} → {RePartida} sem erro";

    /// <summary>Por que alguma poligonal ficou sem precisão calculada.</summary>
    public IReadOnlyList<string> Avisos { get; init; } = Array.Empty<string>();

    public static readonly ResultadoPrecisaoRede Vazio = new();
}

/// <summary>
/// Monta e executa a propagação das precisões da rede: principal a partir da partida (σ zero: é a referência do
/// levantamento) e da chegada; cada secundária a partir dos vértices da principal com o σ deles (5.3.2).
/// </summary>
public static class PrecisaoRedePoligonal
{
    public static ResultadoPrecisaoRede Calcular(
        RedePoligonal rede,
        IReadOnlyList<string> sequenciaPrincipalUsada,
        IReadOnlyList<Estacao> estacoes,
        IReadOnlyList<PontoCoordenada> principalCompensada,
        IEnumerable<(PoligonalDetectada Detectada, ResultadoPoligonal Resultado)> secundarias,
        PerfilInstrumento perfil,
        IReadOnlyCollection<DecisaoExclusaoMedicao>? decisoes)
    {
        ArgumentNullException.ThrowIfNull(rede);
        ArgumentNullException.ThrowIfNull(perfil);
        var avisos = new List<string>();
        var pp = rede.Principal;
        if (pp == null || principalCompensada.Count < 2)
            return ResultadoPrecisaoRede.Vazio;
        if (!pp.Estacoes.SequenceEqual(sequenciaPrincipalUsada ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase))
        {
            avisos.Add($"Precisão dos vértices não calculada: a sequência da poligonal principal ({string.Join(" → ", sequenciaPrincipalUsada ?? Array.Empty<string>())}) " +
                       $"não é a detectada na caderneta ({string.Join(" → ", pp.Estacoes)}).");
            return new ResultadoPrecisaoRede { Avisos = avisos };
        }

        var coordPp = new Dictionary<string, PontoCoordenada>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in principalCompensada) coordPp.TryAdd(p.Nome.Trim(), p);

        IReadOnlyList<SigmaVertice> sigmasPp;
        try
        {
            var lancesPp = CalculoPoligonalSecundariaService.Observacoes(pp, estacoes, perfil, decisoes);
            var apoiosPp = new Dictionary<string, SigmaPonto>(StringComparer.OrdinalIgnoreCase)
            {
                [pp.Partida] = SigmaPonto.Zero,
                [pp.Re!] = SigmaPonto.Zero
            };
            if (pp.Chegada != null) apoiosPp.TryAdd(pp.Chegada, SigmaPonto.Zero);
            sigmasPp = PropagacaoPrecisaoPoligonal.Propagar(new EntradaPropagacaoPrecisao
            {
                Sequencia = pp.Estacoes,
                Lances = lancesPp,
                RePartida = pp.Re!,
                Coordenadas = coordPp,
                Apoios = apoiosPp
            });
        }
        catch (Exception ex) when (ex is DadosInsuficientesException or ArgumentException)
        {
            avisos.Add($"Precisão dos vértices da {pp.Nome} não calculada: {ex.Message}");
            return new ResultadoPrecisaoRede { Avisos = avisos };
        }

        // σ dos vértices da principal como apoio das secundárias: a partida (referência) com zero.
        var apoioPp = new Dictionary<string, SigmaPonto>(StringComparer.OrdinalIgnoreCase) { [pp.Partida] = SigmaPonto.Zero };
        foreach (var v in sigmasPp) apoioPp[v.Nome] = v.ComoApoio;
        if (pp.Re != null) apoioPp.TryAdd(pp.Re, SigmaPonto.Zero);

        var porPs = new Dictionary<string, IReadOnlyList<SigmaVertice>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (ps, r) in secundarias ?? Enumerable.Empty<(PoligonalDetectada, ResultadoPoligonal)>())
        {
            try
            {
                var coord = new Dictionary<string, PontoCoordenada>(coordPp, StringComparer.OrdinalIgnoreCase);
                foreach (var p in r.PontosCompensados) coord[p.Nome.Trim()] = p;
                var apoios = new Dictionary<string, SigmaPonto>(StringComparer.OrdinalIgnoreCase);
                foreach (var nome in new[] { ps.Partida, ps.Re, ps.Chegada, ps.OrientacaoChegada }.OfType<string>())
                {
                    if (!apoioPp.TryGetValue(nome, out var s))
                        throw new DadosInsuficientesException($"'{nome}' não é vértice da poligonal principal com precisão calculada.");
                    apoios[nome] = s;
                }
                double sigmaAnguloChegada = 0;
                if (ps.OrientacaoChegada != null && ps.Chegada != null && ps.Estacoes.Count >= 2
                    && coord.TryGetValue(ps.Chegada, out var ch) && coord.TryGetValue(ps.Estacoes[^2], out var ult) && coord.TryGetValue(ps.OrientacaoChegada, out var ori))
                {
                    double dRe = Dist(ch, ult), dOri = Dist(ch, ori);
                    double ang = GeometriaAngulo(ch, ult, ori);
                    sigmaAnguloChegada = ModeloErroAPriori.SigmaAnguloHorizontalSegundos(perfil, 1, dRe, dOri, ang);
                }
                porPs[ps.Nome] = PropagacaoPrecisaoPoligonal.Propagar(new EntradaPropagacaoPrecisao
                {
                    Sequencia = ps.Estacoes,
                    Lances = r.Lances,
                    RePartida = ps.Re!,
                    Coordenadas = coord,
                    Apoios = apoios,
                    OrientacaoChegada = ps.OrientacaoChegada,
                    SigmaAnguloChegadaSegundos = sigmaAnguloChegada
                });
            }
            catch (Exception ex) when (ex is DadosInsuficientesException or ArgumentException)
            {
                avisos.Add($"Precisão dos vértices da {ps.Nome} não calculada: {ex.Message}");
            }
        }

        return new ResultadoPrecisaoRede
        {
            Principal = sigmasPp,
            Secundarias = porPs,
            Partida = pp.Partida,
            RePartida = pp.Re,
            Avisos = avisos
        };
    }

    private static double Dist(PontoCoordenada a, PontoCoordenada b) => Math.Sqrt(Math.Pow(b.X - a.X, 2) + Math.Pow(b.Y - a.Y, 2));

    /// <summary>Ângulo horário em <paramref name="estacao"/>, da ré para a vante (graus).</summary>
    private static double GeometriaAngulo(PontoCoordenada estacao, PontoCoordenada re, PontoCoordenada vante)
    {
        double azRe = Math.Atan2(re.X - estacao.X, re.Y - estacao.Y);
        double azVante = Math.Atan2(vante.X - estacao.X, vante.Y - estacao.Y);
        double a = (azVante - azRe) * 180.0 / Math.PI;
        return ((a % 360) + 360) % 360;
    }
}
