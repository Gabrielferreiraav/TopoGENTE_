using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using TopoGente.Core.Entities;
using TopoGente.Core.Services;

namespace TopoGente.UI.ViewModels;

/// <summary>
/// T5: uma poligonal achada pelo detector (T4), como aparece na aba Poligonal. Só leitura: a PP vira a sequência
/// sugerida; as PS ficam bloqueadas até a PP ser aprovada (T6/T7).
/// </summary>
public sealed class PoligonalDetectadaItemViewModel : ObservableObject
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

        AtualizarSituacao(null);
    }

    /// <summary>T6: situação conforme o estado da rede (PP aprovada libera as PS; PP alterada invalida as calculadas).</summary>
    public void AtualizarSituacao(CalculoRedePoligonal? rede)
    {
        var p = Poligonal;
        string principal = p.ApoiadaEm ?? "PP";
        Situacao = EhPrincipal
            ? rede?.EstadoPrincipal switch
            {
                EstadoPoligonalEnum.Aprovada => "Principal: aprovada — é o apoio das secundárias.",
                EstadoPoligonalEnum.NaoAprovada => "Principal: calculada, mas não aprovada — as secundárias continuam bloqueadas.",
                _ => "Principal: é a sequência sugerida abaixo."
            }
            : p.Tipo == TipoPoligonalDetectadaEnum.Aberta
                ? "Aberta: sem fechamento, não pode ser aprovada."
                : !string.Equals(principal, "PP", System.StringComparison.OrdinalIgnoreCase)
                    ? $"Secundária apoiada na {principal}: fora desta entrega (PS apoiada em outra PS, D6)."
                    : rede?.EstadoSecundaria(p.Nome) == EstadoPoligonalEnum.Invalidada
                        ? "INVALIDADA: a PP mudou depois do cálculo desta secundária; calcule-a de novo."
                        : rede?.SecundariaLiberada == true
                            ? "Secundária apoiada na PP: liberada (PP aprovada). O cálculo da secundária entra na próxima etapa."
                            : "Secundária apoiada na PP: bloqueada até a PP ser aprovada.";
        Liberada = !EhPrincipal && rede?.SecundariaLiberada == true && p.Tipo != TipoPoligonalDetectadaEnum.Aberta
                   && string.Equals(principal, "PP", System.StringComparison.OrdinalIgnoreCase);
        OnPropertyChanged(nameof(Situacao));
        OnPropertyChanged(nameof(Liberada));
    }

    public PoligonalDetectada Poligonal { get; }
    public string Nome { get; }
    public string Sequencia { get; }
    public string Detalhe { get; }
    public string Situacao { get; private set; } = string.Empty;
    public bool EhPrincipal { get; }

    /// <summary>Secundária que já pode ser calculada (PP aprovada).</summary>
    public bool Liberada { get; private set; }
}
