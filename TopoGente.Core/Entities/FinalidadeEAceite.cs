using System;

namespace TopoGente.Core.Entities;

/// <summary>
/// D13: finalidade do levantamento, campo do projeto. Define o estado das PS sem controle angular (D2) e, no futuro,
/// as exigências de MMQ e de σ por vértice do SIGEF.
/// </summary>
public enum FinalidadeLevantamentoEnum
{
    /// <summary>Levantamento topográfico pela NBR 13133:2021 (padrão).</summary>
    LevantamentoNbr13133 = 0,

    /// <summary>Georreferenciamento de imóvel rural (INCRA, MTGIR 2ª ed.).</summary>
    GeorreferenciamentoIncra = 1
}

/// <summary>
/// D2: aceite explícito do responsável técnico para uma PS sem fechamento angular. É escolha e responsabilidade
/// do RT; o único apoio na norma é o "comum acordo entre contratante e contratado" do 5.6.6 b).
/// </summary>
public sealed record AceiteResponsavelTecnico
{
    /// <summary>Justificativa mínima: evita "ok" e obriga a dizer por que o controle ausente é aceitável.</summary>
    public const int TamanhoMinimoJustificativa = 20;

    public string Nome { get; }
    public DateTime Data { get; }
    public string Justificativa { get; }

    public AceiteResponsavelTecnico(string nome, DateTime data, string justificativa)
    {
        if (string.IsNullOrWhiteSpace(nome))
            throw new ArgumentException("O aceite exige o nome do responsável técnico.", nameof(nome));
        if (string.IsNullOrWhiteSpace(justificativa) || justificativa.Trim().Length < TamanhoMinimoJustificativa)
            throw new ArgumentException(
                $"O aceite exige uma justificativa de pelo menos {TamanhoMinimoJustificativa} caracteres (por que a falta do fechamento angular é aceitável).",
                nameof(justificativa));
        Nome = nome.Trim();
        Data = data;
        Justificativa = justificativa.Trim();
    }
}

/// <summary>T10: aceite do RT como é gravado no .topogente (POCO para serialização).</summary>
public sealed class AceiteSecundariaDto
{
    public string Secundaria { get; set; } = string.Empty;
    public string NomeResponsavel { get; set; } = string.Empty;
    public DateTime Data { get; set; }
    public string Justificativa { get; set; } = string.Empty;

    /// <summary>Versão da PP e assinatura do resultado da PS aceitos: se mudarem, o aceite não vale mais.</summary>
    public string VersaoPrincipal { get; set; } = string.Empty;
    public string AssinaturaSecundaria { get; set; } = string.Empty;
}
