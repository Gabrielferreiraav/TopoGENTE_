using System;
using System.Collections.Generic;
using System.Linq;
using TopoGente.Core.Entities;
using TopoGente.Core.Utilities;

namespace TopoGente.Core.Services;

/// <summary>Resumo dos desvios-padrão das irradiações feitas de uma estação.</summary>
public sealed record PrecisaoIrradiacoesEstacao(string Estacao, string? Poligonal, int Pontos,
    double MaiorSigma2DMm, double MaiorSigmaZMm, double SigmaEstacao2DMm);

/// <summary>Resultado de <see cref="PrecisaoIrradiacoes.Calcular"/>: os σ ficam em cada ponto (<see cref="PontoCoordenada.Precisao"/>).</summary>
public sealed record ResultadoPrecisaoIrradiacoes
{
    public IReadOnlyList<PrecisaoIrradiacoesEstacao> PorEstacao { get; init; } = Array.Empty<PrecisaoIrradiacoesEstacao>();
    public int ComPrecisao { get; init; }

    /// <summary>Irradiações sem σ: sem visada de ré que as orientasse, ou estação/ré sem σ conhecido.</summary>
    public int SemPrecisao { get; init; }

    public PontoCoordenada? MaiorSigma2D { get; init; }
    public PontoCoordenada? MaiorSigmaZ { get; init; }
}

/// <summary>
/// NBR 13133:2021, 5.6.7: σ das coordenadas de cada ponto irradiado (Anexo E.1, método polar; cota pelo F.3),
/// somando o σ da estação e o da orientação pela ré (σ dos vértices da rede, <see cref="ResultadoPrecisaoRede"/>).
/// Cada irradiação é uma só medição (n = 1). Também grava nos vértices o σ da rede, para a lista de pontos.
/// </summary>
public static class PrecisaoIrradiacoes
{
    public static ResultadoPrecisaoIrradiacoes Calcular(ResultadoLevantamento resultado, ResultadoPrecisaoRede rede, PerfilInstrumento perfil)
    {
        ArgumentNullException.ThrowIfNull(resultado);
        ArgumentNullException.ThrowIfNull(rede);
        ArgumentNullException.ThrowIfNull(perfil);

        var sigmas = new Dictionary<string, SigmaPonto>(StringComparer.OrdinalIgnoreCase);
        if (rede.Partida != null) sigmas[rede.Partida] = SigmaPonto.Zero;
        foreach (var v in rede.Principal) sigmas[v.Nome] = v.ComoApoio;
        foreach (var v in rede.Secundarias.Values.SelectMany(l => l)) sigmas.TryAdd(v.Nome, v.ComoApoio);

        var vertices = new Dictionary<string, PontoCoordenada>(StringComparer.OrdinalIgnoreCase);
        foreach (var v in resultado.Poligonal.Concat(resultado.Irradiacoes.Where(p => p.EhPontoPoligonal)))
        {
            vertices.TryAdd(v.Nome, v);
            v.Precisao = sigmas.TryGetValue(v.Nome, out var sv) ? sv : null;
        }

        var porEstacao = new Dictionary<string, List<PontoCoordenada>>(StringComparer.OrdinalIgnoreCase);
        int sem = 0;
        foreach (var p in resultado.Irradiacoes.Where(p => !p.EhPontoPoligonal))
        {
            p.Precisao = Ponto(p, vertices, sigmas, rede, perfil);
            if (p.Precisao == null) { sem++; continue; }
            string est = p.LeituraOrigem!.EstacaoOcupada;
            if (!porEstacao.TryGetValue(est, out var lista)) porEstacao[est] = lista = new List<PontoCoordenada>();
            lista.Add(p);
        }

        var comSigma = porEstacao.Values.SelectMany(l => l).ToList();
        return new ResultadoPrecisaoIrradiacoes
        {
            PorEstacao = porEstacao.Select(kv => new PrecisaoIrradiacoesEstacao(kv.Key, kv.Value[0].PoligonalOrigem, kv.Value.Count,
                    kv.Value.Max(p => p.Precisao!.Sigma2DMm), kv.Value.Max(p => p.Precisao!.SigmaZMm), sigmas[kv.Key].Sigma2DMm))
                .ToList(),
            ComPrecisao = comSigma.Count,
            SemPrecisao = sem,
            MaiorSigma2D = comSigma.MaxBy(p => p.Precisao!.Sigma2DMm),
            MaiorSigmaZ = comSigma.MaxBy(p => p.Precisao!.SigmaZMm)
        };
    }

    /// <summary>σ de um ponto irradiado; null se faltar a ré, a medição ou o σ da estação ou da ré.</summary>
    public static SigmaPonto? Ponto(PontoCoordenada ponto, IReadOnlyDictionary<string, PontoCoordenada> vertices,
        IReadOnlyDictionary<string, SigmaPonto> sigmas, ResultadoPrecisaoRede rede, PerfilInstrumento perfil)
    {
        var vante = ponto.LeituraOrigem;
        var re = ponto.LeituraReOrigem;
        if (vante == null || re == null) return null;
        if (vante.DistanciaInclinada <= 0 || vante.AnguloVertical <= 0 || vante.AnguloVertical >= 180) return null;
        if (!vertices.TryGetValue(vante.EstacaoOcupada, out var estacao) || !sigmas.TryGetValue(vante.EstacaoOcupada, out var sEst))
            return null;

        // Orientação: o azimute de partida (e a direção partida → ré) é a referência, sem erro; nas demais, o σ do
        // azimute estação → ré vem das coordenadas da estação e da ré (E.1).
        double sAzRe;
        bool referencia = ponto.OrientadaPelaPartida ||
            (Mesmo(vante.EstacaoOcupada, rede.Partida) && Mesmo(re.PontoVisado, rede.RePartida));
        if (referencia) sAzRe = 0.0;
        else if (vertices.TryGetValue(re.PontoVisado, out var pRe) && sigmas.TryGetValue(re.PontoVisado, out var sRe))
            sAzRe = PropagacaoPrecisaoPoligonal.SigmaAzimuteSegundos(estacao, pRe, sEst, sRe);
        else return null;

        double dh = GeometriaTopograficaHelper.CalcularDistanciaHorizontal(vante.DistanciaInclinada, vante.AnguloVertical);
        bool reMedida = re.DistanciaInclinada > 0 && re.AnguloVertical > 0 && re.AnguloVertical < 180;
        double dhRe = reMedida ? GeometriaTopograficaHelper.CalcularDistanciaHorizontal(re.DistanciaInclinada, re.AnguloVertical) : dh;
        double angulo = GeometriaTopograficaHelper.Normalizar360(vante.AnguloHorizontal - re.AnguloHorizontal);
        double sAngulo = dh > 0
            ? ModeloErroAPriori.SigmaAnguloHorizontalSegundos(perfil, 1, dhRe, dh, angulo,
                reMedida ? re.AnguloVertical : null, reMedida ? vante.AnguloVertical : null)
            : ModeloErroAPriori.SigmaAnguloHorizontalSegundos(perfil, 1, 0.0, 0.0);
        double sAz = Math.Sqrt(sAzRe * sAzRe + sAngulo * sAngulo);
        double sDh = ModeloErroAPriori.SigmaDistanciaHorizontalMm(vante.DistanciaInclinada, vante.AnguloVertical,
            ModeloErroAPriori.SigmaDistanciaInclinadaMm(perfil, vante.DistanciaInclinada, 1), ModeloErroAPriori.SigmaZenitalSegundos(perfil, 1));
        double sDn = ModeloErroAPriori.SigmaDesnivelMm(perfil, vante.DistanciaInclinada, vante.AnguloVertical, 1);
        return PropagacaoPrecisaoPoligonal.Passo(estacao, ponto, dh, sEst, sAz, sDh, sDn);
    }

    private static bool Mesmo(string? a, string? b) =>
        a != null && b != null && string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
}
