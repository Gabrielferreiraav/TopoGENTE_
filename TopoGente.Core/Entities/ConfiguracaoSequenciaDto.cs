using System.Collections.Generic;

namespace TopoGente.Core.Entities;

/// <summary>
/// Configuração de uma sequência poligonal como o usuário deixou na tela (sequência de estações, partida, ré,
/// azimute e chegada), gravada no projeto (.topogente) para que o projeto reaberto possa ser processado de novo.
/// </summary>
/// <remarks>
/// Os valores numéricos ficam como o texto digitado: a tela os relê pelas mesmas regras de quando foram digitados.
/// O azimute lido do comando AZ da caderneta guarda a origem e a linha, para o relatório continuar citando a caderneta.
/// </remarks>
public sealed class ConfiguracaoSequenciaDto
{
    public string Nome { get; set; } = string.Empty;
    public bool EhPrincipal { get; set; }
    public string? EstacaoAncoragemNome { get; set; }
    public TipoCenarioPoligonal Cenario { get; set; } = TipoCenarioPoligonal.Fechada;
    public List<string> Estacoes { get; set; } = new List<string>();

    public string PartidaX { get; set; } = string.Empty;
    public string PartidaY { get; set; } = string.Empty;
    public string PartidaZ { get; set; } = string.Empty;

    public bool UsarCoordenadaRe { get; set; }
    public string Azimute { get; set; } = string.Empty;
    public bool AzimuteDaCaderneta { get; set; }
    public int? LinhaAzimuteCaderneta { get; set; }
    public string NomeRe { get; set; } = string.Empty;
    public string ReX { get; set; } = string.Empty;
    public string ReY { get; set; } = string.Empty;
    public string ReZ { get; set; } = string.Empty;

    public string NomeChegada { get; set; } = string.Empty;
    public string ChegadaX { get; set; } = string.Empty;
    public string ChegadaY { get; set; } = string.Empty;
    public string ChegadaZ { get; set; } = string.Empty;
    public string AzimuteChegada { get; set; } = string.Empty;
}
