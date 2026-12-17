using System.Linq;
using TopoGente.Core.Services;

namespace TopoGente.UI.ViewModels;

/// <summary>
/// T5: uma poligonal achada pelo detector (T4), como aparece na aba Poligonal. Só leitura: a PP vira a sequência
/// sugerida; as PS ficam bloqueadas até a PP ser aprovada (T6/T7).
/// </summary>
public sealed class PoligonalDetectadaItemViewModel
{
    public PoligonalDetectadaItemViewModel(PoligonalDetectada poligonal)
    {
        Poligonal = poligonal;
        Nome = poligonal.Nome;
        Sequencia = string.Join(" → ", poligonal.Estacoes);
        EhPrincipal = poligonal.ApoiadaEm == null;

        string re = string.IsNullOrWhiteSpace(poligonal.Re) ? "sem ré" : $"ré {poligonal.Re}";
        string tipo = poligonal.Tipo switch
        {
            TipoPoligonalDetectadaEnum.Fechada => "fechada, com fechamento angular",
            TipoPoligonalDetectadaEnum.FechadaNoMesmoPonto => $"laço que volta a {poligonal.Partida}, sem o ângulo de fechamento",
            TipoPoligonalDetectadaEnum.ApoiadaEmDoisPontos => poligonal.OrientacaoChegada == null
                ? $"de {poligonal.Partida} a {poligonal.Chegada}, sem orientação na chegada"
                : $"de {poligonal.Partida} a {poligonal.Chegada}, orientada na chegada por {poligonal.OrientacaoChegada}",
            _ => "aberta: não chega a nenhum ponto conhecido"
        };
        var comSeries = poligonal.Lances.Where(l => l.Series.Count > 1).Select(l => $"{l.De} ({l.Series.Count})").ToList();
        string series = comSeries.Count > 0 ? $"; séries repetidas em {string.Join(", ", comSeries)}" : string.Empty;
        string ocupacao = poligonal.OcupacaoPartida.NumeroOcupacao > 1 ? $" (sai da {poligonal.OcupacaoPartida.NumeroOcupacao}ª ocupação de {poligonal.Partida})" : string.Empty;
        Detalhe = $"{tipo}; {re}{ocupacao}{series}";

        Situacao = EhPrincipal
            ? "Principal: é a sequência sugerida abaixo."
            : poligonal.Tipo == TipoPoligonalDetectadaEnum.Aberta
                ? "Aberta: sem fechamento, não pode ser aprovada."
                : $"Secundária apoiada na {poligonal.ApoiadaEm}: bloqueada até a {poligonal.ApoiadaEm} ser aprovada.";
    }


    public PoligonalDetectada Poligonal { get; }
    public string Nome { get; }
    public string Sequencia { get; }
    public string Detalhe { get; }
    public string Situacao { get; }
    public bool EhPrincipal { get; }
}
