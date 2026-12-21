using System;

namespace TopoGente.Core.Entities;

/// <summary>
/// Decisão do usuário sobre a exclusão de uma medição discordante, gravada no projeto (.topogente) para que,
/// ao reabrir, o cálculo use as mesmas decisões sem perguntar de novo — e a PP continue aprovada, mantendo
/// válido o aceite das secundárias apoiadas nela.
/// </summary>
/// <remarks>
/// A chave identifica lance, grandeza e linha da caderneta da medição; vale só para a caderneta em que a decisão
/// foi tomada. A decisão fica como texto ("Confirmada" / "Revertida") para o arquivo ser legível.
/// </remarks>
public sealed class DecisaoExclusaoDto
{
    public string Chave { get; set; } = string.Empty;
    public string Decisao { get; set; } = string.Empty;
    public string Usuario { get; set; } = string.Empty;
    public DateTime Data { get; set; }
}
