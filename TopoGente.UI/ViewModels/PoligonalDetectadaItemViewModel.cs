using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using TopoGente.Core.Entities;
using TopoGente.Core.Services;

namespace TopoGente.UI.ViewModels;

/// <summary>
/// T5: uma poligonal achada pelo detector (T4), como aparece na aba Poligonal. A PP vira a sequência sugerida; as PS
/// ficam bloqueadas até a PP ser aprovada (T6) e então podem ser calculadas, aceitas e exportadas (T10).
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

    /// <summary>T6/T10: situação conforme o estado da rede e o cálculo da PS (null = não calculada).</summary>
    public void AtualizarSituacao(CalculoRedePoligonal? rede, SecundariaCalculada? calculo = null)
    {
        Calculo = calculo;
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
                    ? $"Secundária apoiada em outra secundária ({principal}): o programa ainda não calcula esse caso."
                    : rede?.EstadoSecundaria(p.Nome) == EstadoPoligonalEnum.Invalidada
                        ? "INVALIDADA: a poligonal principal mudou depois do cálculo desta secundária; calcule-a de novo."
                        : calculo != null
                            ? calculo.Conformidade.Rotulo
                            : rede?.SecundariaLiberada == true
                                ? "Secundária: liberada (poligonal principal aprovada). Use \"Calcular secundária\"."
                                : "Secundária: bloqueada até a poligonal principal ser aprovada.";
        Liberada = !EhPrincipal && rede?.SecundariaLiberada == true && p.Tipo != TipoPoligonalDetectadaEnum.Aberta
                   && string.Equals(principal, "PP", System.StringComparison.OrdinalIgnoreCase);
        var r = calculo?.Resultado;
        Resumo = r == null ? string.Empty : TextoResumo(r, calculo!.Irradiacoes);
        PodeAceitar = calculo != null && rede?.Secundaria(Nome) is { PendenteAceiteRt: true, Aceite: null };
        OnPropertyChanged(nameof(Situacao));
        OnPropertyChanged(nameof(Liberada));
        OnPropertyChanged(nameof(Calculo));
        OnPropertyChanged(nameof(Calculada));
        OnPropertyChanged(nameof(Resumo));
        OnPropertyChanged(nameof(PodeAceitar));
        OnPropertyChanged(nameof(PodeCalcular));
    }

    private static string TextoResumo(ResultadoPoligonal r, ResultadoIrradiacoesSecundaria? irr)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        string precisao = double.IsInfinity(r.PrecisaoDenominador) ? "∞" : System.Math.Round(r.PrecisaoDenominador).ToString("#,0", inv).Replace(',', ' ');
        string irradiacoes = irr != null ? $"{irr.Pontos.Count} irradiações calculadas." : "irradiações não calculadas (a secundária ainda não serve de apoio).";
        return $"Linear {(r.ErroLinear * 1000).ToString("0.00", inv)} mm (1:{precisao}; tolerância {(r.ToleranciaLinear * 1000).ToString("0.0", inv)} mm); " +
               $"cota {(r.ErroCota * 1000).ToString("+0.00;-0.00", inv)} mm; {irradiacoes}";
    }

    /// <summary>T10: resultado do cálculo desta PS no último processamento; null se não calculada.</summary>
    public SecundariaCalculada? Calculo { get; private set; }
    public bool Calculada => Calculo != null;

    /// <summary>Fechamentos e irradiações da PS calculada, em uma linha.</summary>
    public string Resumo { get; private set; } = string.Empty;

    /// <summary>PS calculada, pendente de aceite do RT e ainda sem aceite.</summary>
    public bool PodeAceitar { get; private set; }

    /// <summary>Liberada e ainda não calculada.</summary>
    public bool PodeCalcular => Liberada && !Calculada;

    public PoligonalDetectada Poligonal { get; }
    public string Nome { get; }
    public string Sequencia { get; }
    public string Detalhe { get; }
    public string Situacao { get; private set; } = string.Empty;
    public bool EhPrincipal { get; }

    /// <summary>Secundária que já pode ser calculada (PP aprovada).</summary>
    public bool Liberada { get; private set; }
}
