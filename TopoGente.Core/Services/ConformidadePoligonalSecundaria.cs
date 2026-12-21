using System;
using System.Collections.Generic;
using System.Globalization;
using TopoGente.Core.Entities;

namespace TopoGente.Core.Services;

/// <summary>Estados de conformidade de uma PS (D2, T19).</summary>
public enum SituacaoConformidadePsEnum
{
    /// <summary>Fechamentos angular, linear e de cota verificados e dentro da tolerância.</summary>
    Aprovada,

    /// <summary>Algum fechamento verificável está fora da tolerância: não há aceite que resolva.</summary>
    Reprovada,

    /// <summary>Linear e cota dentro, sem fechamento angular: "Não conforme ao 5.6.5 a) — pendente de aceite do RT".</summary>
    PendenteAceiteRt,

    /// <summary>Sem fechamento angular, aceita pelo RT (finalidade NBR 13133).</summary>
    AceitaPeloRt,

    /// <summary>Sem fechamento angular e finalidade INCRA: não conforme ao MTGIR, com ou sem aceite.</summary>
    NaoConformeMtgir
}

/// <summary>Resultado da avaliação de conformidade de uma PS.</summary>
public sealed record AvaliacaoConformidadePs
{
    public required SituacaoConformidadePsEnum Situacao { get; init; }

    /// <summary>Texto curto do estado, como aparece na tela e no relatório.</summary>
    public required string Rotulo { get; init; }

    /// <summary>Texto fixo de D2 sobre o requisito não atendido; null quando o fechamento angular foi verificado.</summary>
    public string? RequisitoNaoAtendido { get; init; }

    /// <summary>D2 (c): o que a falta do ângulo de chegada esconde, conforme o tipo da PS.</summary>
    public string? Observacao { get; init; }

    public AceiteResponsavelTecnico? Aceite { get; init; }

    /// <summary>Pode servir de apoio às irradiações (T8): aprovada, ou sem ângulo e com aceite do RT.</summary>
    public required bool PodeServirDeApoio { get; init; }

    /// <summary>Pode sair em relatório/exportação como conforme (D2 b: nunca, sem ângulo, na finalidade INCRA).</summary>
    public required bool PodeExportarComoConforme { get; init; }
}

/// <summary>
/// T19 (D2, D13): estado de conformidade de uma PS calculada, conforme a finalidade do levantamento e o aceite do
/// responsável técnico. O programa calcula a PS sem orientação na chegada (como o Civil 3D e o Trimble Access), mas
/// não a aprova sozinho: o requisito 5.6.5 a) da NBR 13133:2021 (comparar o fechamento angular com a tolerância antes
/// do ajustamento) não foi atendido.
/// </summary>
public static class ConformidadePoligonalSecundaria
{
    /// <summary>Texto de D2, obrigatório no relatório e no memorial da PS sem fechamento angular.</summary>
    public const string TextoRequisito565a =
        "Requisito NBR 13133:2021, 5.6.5 a) não atendido: não há visada de orientação na chegada; o fechamento angular não pôde ser calculado.";

    public const string RotuloPendente = "Não conforme ao 5.6.5 a) — aguarda aceite do responsável técnico";
    public const string RotuloMtgir = "Não conforme (MTGIR 2ª ed., cap. 3, p. 41–43)";

    public static AvaliacaoConformidadePs Avaliar(
        ResultadoPoligonal resultado, FinalidadeLevantamentoEnum finalidade, AceiteResponsavelTecnico? aceite)
    {
        ArgumentNullException.ThrowIfNull(resultado);

        bool angularForaVerificado = resultado.FechamentoAngularVerificavel && !resultado.AngularDentro;
        if (angularForaVerificado || !resultado.LinearDentro || !resultado.CotaDentro)
        {
            var fora = new List<string>();
            if (angularForaVerificado) fora.Add("angular");
            if (!resultado.LinearDentro) fora.Add("linear");
            if (!resultado.CotaDentro) fora.Add("de cota");
            return new AvaliacaoConformidadePs
            {
                Situacao = SituacaoConformidadePsEnum.Reprovada,
                Rotulo = $"Reprovada — fechamento {string.Join(", ", fora)} fora da tolerância da PS",
                RequisitoNaoAtendido = resultado.FechamentoAngularVerificavel ? null : TextoRequisito565a,
                Observacao = Observacao(resultado),
                PodeServirDeApoio = false,
                PodeExportarComoConforme = false
            };
        }

        if (resultado.FechamentoAngularVerificavel)
        {
            return new AvaliacaoConformidadePs
            {
                Situacao = SituacaoConformidadePsEnum.Aprovada,
                Rotulo = "Aprovada — fechamentos angular, linear e de cota dentro da tolerância da PS",
                PodeServirDeApoio = true,
                PodeExportarComoConforme = true
            };
        }

        if (finalidade == FinalidadeLevantamentoEnum.GeorreferenciamentoIncra)
        {
            // D2 (b): o cálculo é permitido, mas a exportação como conforme fica bloqueada, mesmo com aceite.
            return new AvaliacaoConformidadePs
            {
                Situacao = SituacaoConformidadePsEnum.NaoConformeMtgir,
                Rotulo = aceite == null ? RotuloMtgir : $"{RotuloMtgir} — aceite do responsável técnico registrado, mas não supre o MTGIR",
                RequisitoNaoAtendido = TextoRequisito565a,
                Observacao = Observacao(resultado) +
                             " MTGIR 2ª ed., p. 41: no mínimo quatro vértices de referência, dois de partida e dois de chegada.",
                Aceite = aceite,
                PodeServirDeApoio = aceite != null,
                PodeExportarComoConforme = false
            };
        }

        if (aceite == null)
        {
            return new AvaliacaoConformidadePs
            {
                Situacao = SituacaoConformidadePsEnum.PendenteAceiteRt,
                Rotulo = RotuloPendente,
                RequisitoNaoAtendido = TextoRequisito565a,
                Observacao = Observacao(resultado),
                PodeServirDeApoio = false,
                PodeExportarComoConforme = false
            };
        }

        return new AvaliacaoConformidadePs
        {
            Situacao = SituacaoConformidadePsEnum.AceitaPeloRt,
            Rotulo = string.Create(CultureInfo.InvariantCulture,
                $"Aceita pelo responsável técnico ({aceite.Nome}, {aceite.Data:dd/MM/yyyy HH:mm})"),
            RequisitoNaoAtendido = TextoRequisito565a,
            Observacao = Observacao(resultado),
            Aceite = aceite,
            PodeServirDeApoio = true,
            PodeExportarComoConforme = true
        };
    }

    /// <summary>D2 (c): laço sem ângulo de fechamento × enquadrada sem orientação de chegada.</summary>
    private static string? Observacao(ResultadoPoligonal r)
    {
        if (r.FechamentoAngularVerificavel) return null;
        return r.Tipo == TipoPoligonalDetectadaEnum.FechadaNoMesmoPonto
            ? "Laço sem ângulo de fechamento: a orientação depende de uma leitura única na partida; um erro grosseiro na direção de saída gira a PS inteira sem aparecer no fechamento linear (indetectável)."
            : "Enquadrada sem orientação na chegada: um erro de orientação aparece no fechamento linear, mas não pode ser separado do erro de distância.";
    }
}
