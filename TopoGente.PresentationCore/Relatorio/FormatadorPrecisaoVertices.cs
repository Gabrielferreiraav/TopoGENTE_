using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using TopoGente.Core.Services;

namespace TopoGente.PresentationCore.Relatorio;

/// <summary>Tabela dos desvios-padrão dos vértices (NBR 13133:2021, 5.6.7), comum aos relatórios da principal e das secundárias.</summary>
public static class FormatadorPrecisaoVertices
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Uma linha por vértice: σE, σN, σ horizontal, σ da cota e o sentido que deu o menor σ (L.1.5).</summary>
    /// <param name="linhas">Vértice e a poligonal dele (null para não mostrar a coluna).</param>
    public static void Tabela(StringBuilder sb, IEnumerable<(string? Poligonal, SigmaVertice Sigma)> linhas, string recuo = "  ")
    {
        var lista = linhas.ToList();
        bool comPoligonal = lista.Any(l => l.Poligonal != null);
        string colPol = comPoligonal ? "Poligonal   " : string.Empty;
        sb.AppendLine($"{recuo}Vértice  {colPol}  σE (mm)  σN (mm)  σ horiz. (mm)  σ cota (mm)  menor σ a partir de");
        foreach (var (pol, s) in lista)
        {
            string p = comPoligonal ? $"{pol ?? string.Empty,-12}" : string.Empty;
            sb.AppendLine($"{recuo}{s.Nome,-8} {p} {Mm(s.SigmaEMm),8} {Mm(s.SigmaNMm),8} {Mm(s.Sigma2DMm),14} {Mm(s.SigmaZMm),12}  {Sentido(s)}");
        }
    }

    /// <summary>
    /// Irradiações por estação: σ horizontal da estação e o maior σ (horizontal e de cota) entre os pontos dela.
    /// O σ de cada ponto vai na lista de pontos exportada.
    /// </summary>
    public static void TabelaIrradiacoes(StringBuilder sb, IEnumerable<PrecisaoIrradiacoesEstacao> estacoes, string recuo = "  ")
    {
        sb.AppendLine($"{recuo}Estação  Pontos  σ horiz. da estação (mm)  maior σ horiz. (mm)  maior σ cota (mm)");
        foreach (var e in estacoes)
            sb.AppendLine($"{recuo}{e.Estacao,-8} {e.Pontos,6} {Mm(e.SigmaEstacao2DMm),25} {Mm(e.MaiorSigma2DMm),19} {Mm(e.MaiorSigmaZMm),17}");
    }

    private static string Sentido(SigmaVertice s) => s.SentidoPlanimetria == s.SentidoAltimetria
        ? Nome(s.SentidoPlanimetria)
        : $"{Nome(s.SentidoPlanimetria)} (cota: {Nome(s.SentidoAltimetria)})";

    private static string Nome(SentidoPropagacaoEnum s) => s == SentidoPropagacaoEnum.DaPartida ? "partida" : "chegada";

    private static string Mm(double v) => v.ToString("0.0", Inv);
}
