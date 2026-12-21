using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TopoGente.Core.Entities;
using TopoGente.Core.Utilities;

namespace TopoGente.Core.Services;

/// <summary>Uma série do ângulo ré → estação → vante: as leituras de uma ocupação e o ângulo que resultam.</summary>
/// <param name="NumeroSerie">1, 2, ... na ordem da caderneta.</param>
/// <param name="NumeroOcupacao">Ocupação da estação de onde vem a série (1ª, 2ª, ... na ordem da caderneta).</param>
/// <param name="LinhaArquivo">Linha da visada de vante na caderneta (0 se desconhecida).</param>
/// <param name="AnguloGraus">Ângulo horizontal da ré para a vante, em [0, 360).</param>
/// <param name="DesvioDaMediaSegundos">Desvio em relação à média adotada (″), com sinal.</param>
/// <param name="Rejeitada">Rejeitada pelo critério de 5.2.11 (fora da média adotada).</param>
public sealed record SerieAngularDto(int NumeroSerie, int NumeroOcupacao, int LinhaArquivo, double AnguloGraus, double DesvioDaMediaSegundos, bool Rejeitada)
{
    /// <summary>σ a priori do ângulo desta série (″), Anexo E: direção, nivelamento e centragem; 0 se a geometria não permitir.</summary>
    public double SigmaSegundos { get; init; }
}

/// <summary>Ângulo de um vértice medido em mais de uma série e o valor adotado (D7/D9, NBR 13133:2021 3.42 e 5.2.11).</summary>
public sealed record AnguloCombinadoDto
{
    public required string Estacao { get; init; }
    public required string Re { get; init; }
    public required string Vante { get; init; }
    public required IReadOnlyList<SerieAngularDto> Series { get; init; }

    /// <summary>Média das séries não rejeitadas, em [0, 360).</summary>
    public double AnguloAdotadoGraus { get; init; }

    /// <summary>Maior menos menor ângulo entre todas as séries (″).</summary>
    public double AmplitudeSegundos { get; init; }

    /// <summary>Limite de 5.2.11: 3 × desvio-padrão nominal da direção do instrumento (″).</summary>
    public double LimiteSegundos { get; init; }

    /// <summary>
    /// T15: pior par de séries — diferença dividida pelo σ esperado da diferença, √(σi² + σj²), com o σ a priori de
    /// cada série (Anexo E, centragem incluída). Até 3 a dispersão é a que o instrumento informado explica. É só
    /// diagnóstico: a aceitação das séries segue a 5.2.11.
    /// </summary>
    public double RazaoPiorPar { get; init; }

    /// <summary>σ esperado da diferença do pior par (″).</summary>
    public double SigmaDiferencaPiorParSegundos { get; init; }

    /// <summary>Aviso quando as séries discordam além do limite e não há como apontar a errada (2 séries).</summary>
    public string? Aviso { get; init; }

    public int SeriesAceitas => Series.Count(s => !s.Rejeitada);
}

/// <summary>
/// Combina as séries repetidas de um ângulo de poligonal (mesma estação, mesma ré e mesma vante, em ocupações
/// consecutivas ou não). Regra da NBR 13133:2021, 5.2.11, aplicada ao pé da letra (D9): desvio de cada série em
/// relação à média de todas; rejeita, uma por vez, a série mais afastada se passar de 3 × a precisão nominal
/// do instrumento; o valor adotado é a média das restantes (3.42). Com só duas séries não há como apontar qual
/// está errada: adota a média e avisa, recomendando reobservação.
/// </summary>
public static class CombinadorSeriesAngulares
{
    /// <summary>Fator de 5.2.11 sobre a precisão nominal do instrumento.</summary>
    public const double FatorLimite = 3.0;

    /// <summary>
    /// Procura todas as séries do ângulo <paramref name="nomeRe"/> → <paramref name="estacao"/> → <paramref name="vante"/>.
    /// Retorna null quando há uma série só (nada a combinar) ou nenhuma.
    /// </summary>
    public static AnguloCombinadoDto? Combinar(
        IEnumerable<Estacao> todasEstacoes,
        string estacao,
        string nomeRe,
        string vante,
        PerfilInstrumento perfil)
    {
        ArgumentNullException.ThrowIfNull(todasEstacoes);
        ArgumentNullException.ThrowIfNull(perfil);
        if (string.IsNullOrWhiteSpace(estacao) || string.IsNullOrWhiteSpace(nomeRe) || string.IsNullOrWhiteSpace(vante))
            return null;

        var brutas = new List<(int Ocupacao, int Linha, double Angulo, double Sigma)>();
        int numeroOcupacao = 0;
        foreach (var ocupacao in todasEstacoes.Where(e => Mesmo(e.Nome, estacao)))
        {
            numeroOcupacao++; // ordem na caderneta: o NumeroSessao da leitura crua pode ser 1 em todas
            var leituras = ocupacao.Leituras
                .Select((l, i) => (l, i))
                .OrderBy(x => x.l.OrdemArquivo).ThenBy(x => x.i)
                .Select(x => x.l)
                .ToList();

            for (int k = 0; k < leituras.Count; k++)
            {
                var v = leituras[k];
                if (EhRe(v) || !Mesmo(v.PontoVisado, vante) || !EhVanteDePoligonal(v)) continue;

                var re = leituras.Take(k).LastOrDefault(r => EhRe(r) && Mesmo(r.PontoVisado, nomeRe));
                if (re == null) continue;

                double angulo = GeometriaTopograficaHelper.Normalizar360(v.AnguloHorizontal - re.AnguloHorizontal);
                brutas.Add((numeroOcupacao, v.OrdemArquivo, angulo, SigmaSerie(perfil, re, v, angulo)));
            }
        }

        if (brutas.Count < 2) return null;

        var ordenadas = brutas.OrderBy(b => b.Linha > 0 ? b.Linha : int.MaxValue).ToList();
        double referencia = ordenadas[0].Angulo;
        // Desvios em torno da 1ª série, para não quebrar a média em torno de 0°/360°.
        double[] relativos = ordenadas.Select(b => Diferenca(b.Angulo, referencia)).ToArray();
        bool[] rejeitada = new bool[relativos.Length];

        double limiteSegundos = FatorLimite * perfil.DesvioDirecaoSegundos;
        string? aviso = null;

        while (true)
        {
            var ativos = Enumerable.Range(0, relativos.Length).Where(i => !rejeitada[i]).ToList();
            double media = ativos.Average(i => relativos[i]);
            int pior = ativos.OrderByDescending(i => Math.Abs(relativos[i] - media)).First();
            double desvioPiorSeg = Math.Abs(relativos[pior] - media) * 3600.0;
            if (desvioPiorSeg <= limiteSegundos + 1e-9) break;

            if (ativos.Count <= 2)
            {
                aviso = string.Format(CultureInfo.InvariantCulture,
                    "Ângulo {0} → {1} → {2}: as séries diferem {3:0.0}\" entre si ({4:0.0}\" de cada lado da média), acima de 3 × {5:0.#}\" = {6:0.0}\" " +
                    "(NBR 13133:2021, 5.2.11). Com duas séries não há como saber qual está errada: foi adotada a média. Recomenda-se reobservar.",
                    nomeRe, estacao, vante, Math.Abs(relativos[ativos[0]] - relativos[ativos[1]]) * 3600.0, desvioPiorSeg,
                    perfil.DesvioDirecaoSegundos, limiteSegundos);
                break;
            }

            rejeitada[pior] = true;
        }

        var aceitos = Enumerable.Range(0, relativos.Length).Where(i => !rejeitada[i]).ToList();
        double mediaFinal = aceitos.Average(i => relativos[i]);
        var series = ordenadas
            .Select((b, i) => new SerieAngularDto(i + 1, b.Ocupacao, b.Linha, b.Angulo, (relativos[i] - mediaFinal) * 3600.0, rejeitada[i])
            {
                SigmaSegundos = b.Sigma
            })
            .ToList();

        double razao = 0, sigmaPar = 0;
        for (int i = 0; i < ordenadas.Count; i++)
            for (int j = i + 1; j < ordenadas.Count; j++)
            {
                double s = Math.Sqrt(ordenadas[i].Sigma * ordenadas[i].Sigma + ordenadas[j].Sigma * ordenadas[j].Sigma);
                if (s <= 0) continue;
                double r = Math.Abs(relativos[i] - relativos[j]) * 3600.0 / s;
                if (r > razao) { razao = r; sigmaPar = s; }
            }

        return new AnguloCombinadoDto
        {
            Estacao = estacao,
            Re = nomeRe,
            Vante = vante,
            Series = series,
            AnguloAdotadoGraus = GeometriaTopograficaHelper.Normalizar360(referencia + mediaFinal),
            AmplitudeSegundos = (relativos.Max() - relativos.Min()) * 3600.0,
            LimiteSegundos = limiteSegundos,
            RazaoPiorPar = razao,
            SigmaDiferencaPiorParSegundos = sigmaPar,
            Aviso = aviso
        };
    }

    /// <summary>
    /// σ a priori do ângulo de uma série (Anexo E): uma leitura em uma face só (n = 1), nivelamento pelos zenitais e
    /// centragem pelas distâncias horizontais à ré e à vante. 0 quando falta distância (sem como estimar a centragem).
    /// </summary>
    private static double SigmaSerie(PerfilInstrumento perfil, LeituraEstacaoTotal re, LeituraEstacaoTotal vante, double angulo)
    {
        if (re.DistanciaInclinada <= 0 || vante.DistanciaInclinada <= 0) return 0.0;
        double dhRe = GeometriaTopograficaHelper.CalcularDistanciaHorizontal(re.DistanciaInclinada, re.AnguloVertical);
        double dhVante = GeometriaTopograficaHelper.CalcularDistanciaHorizontal(vante.DistanciaInclinada, vante.AnguloVertical);
        if (dhRe <= 0 || dhVante <= 0) return 0.0;
        return ModeloErroAPriori.SigmaAnguloHorizontalSegundos(perfil, 1, dhRe, dhVante, angulo, re.AnguloVertical, vante.AnguloVertical);
    }

    /// <summary>a − b em graus, no intervalo (−180, 180].</summary>
    private static double Diferenca(double a, double b)
    {
        double d = (a - b) % 360.0;
        if (d > 180.0) d -= 360.0;
        if (d <= -180.0) d += 360.0;
        return d;
    }

    private static bool EhRe(LeituraEstacaoTotal l) =>
        l.Tipo == TipoLeitura.Re || l.Tipo == TipoLeitura.ReLocal || string.Equals(l.Purpose, "re", StringComparison.OrdinalIgnoreCase);

    private static bool EhVanteDePoligonal(LeituraEstacaoTotal l) =>
        l.Tipo == TipoLeitura.Poligonal || string.Equals(l.Purpose, "vante", StringComparison.OrdinalIgnoreCase);

    private static bool Mesmo(string? a, string? b) =>
        string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);
}
