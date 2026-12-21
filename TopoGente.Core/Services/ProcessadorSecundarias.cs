using System;
using System.Collections.Generic;
using System.Linq;
using TopoGente.Core.Entities;

namespace TopoGente.Core.Services;

/// <summary>
/// Aceite do RT gravado no projeto, preso à versão da PP e ao resultado da PS que ele aceitou: se qualquer um mudar,
/// o aceite não vale mais (T19).
/// </summary>
public sealed record AceiteRegistrado(string Secundaria, AceiteResponsavelTecnico Aceite, string VersaoPrincipal, string AssinaturaSecundaria);

/// <summary>Uma PS calculada no processamento, com tudo o que a tela e o relatório usam.</summary>
public sealed record SecundariaCalculada(
    PoligonalDetectada Detectada,
    ResultadoPoligonal Resultado,
    AvaliacaoConformidadePs Conformidade,
    ControlesSubstitutos Controles,
    ResultadoIrradiacoesSecundaria? Irradiacoes,
    string AssinaturaSecundaria);

public sealed record ResultadoSecundarias
{
    public IReadOnlyList<SecundariaCalculada> Calculadas { get; init; } = Array.Empty<SecundariaCalculada>();

    /// <summary>Vértices compensados das PS que servem de apoio (substituem os provisórios irradiados da PP).</summary>
    public IReadOnlyList<PontoCoordenada> Vertices { get; init; } = Array.Empty<PontoCoordenada>();

    public IReadOnlyList<PontoCoordenada> Irradiacoes { get; init; } = Array.Empty<PontoCoordenada>();

    /// <summary>PS cujo aceite gravado não vale mais (PP ou resultado da PS mudou).</summary>
    public IReadOnlyList<string> AceitesDescartados { get; init; } = Array.Empty<string>();

    public IReadOnlyList<string> Avisos { get; init; } = Array.Empty<string>();
}

/// <summary>
/// T10: calcula, na ordem da caderneta, as PS que o usuário pediu, depois de a PP ser registrada na rede. Reaplica o
/// aceite gravado se a PP e o resultado da PS forem os mesmos; calcula as irradiações das PS que servem de apoio e
/// devolve os vértices e pontos delas para entrar no resultado do levantamento.
/// </summary>
public static class ProcessadorSecundarias
{
    public static ResultadoSecundarias Processar(
        CalculoRedePoligonal rede,
        RedePoligonal deteccao,
        IReadOnlyCollection<string> solicitadas,
        IReadOnlyList<Estacao> estacoes,
        IReadOnlyList<PontoCoordenada> principalCompensada,
        PerfilInstrumento perfil,
        FinalidadeLevantamentoEnum finalidade,
        IReadOnlyCollection<AceiteRegistrado> aceites,
        IReadOnlyCollection<DecisaoExclusaoMedicao>? decisoes = null)
    {
        ArgumentNullException.ThrowIfNull(rede);
        ArgumentNullException.ThrowIfNull(deteccao);
        ArgumentNullException.ThrowIfNull(solicitadas);
        ArgumentNullException.ThrowIfNull(estacoes);
        ArgumentNullException.ThrowIfNull(principalCompensada);
        ArgumentNullException.ThrowIfNull(perfil);
        aceites ??= Array.Empty<AceiteRegistrado>();

        var pedidas = new HashSet<string>(solicitadas, StringComparer.OrdinalIgnoreCase);
        if (pedidas.Count == 0) return new ResultadoSecundarias();

        var avisos = new List<string>();
        if (!rede.SecundariaLiberada)
        {
            avisos.Add($"Secundárias pedidas ({string.Join(", ", pedidas.OrderBy(n => n))}) não calculadas: a poligonal principal não está aprovada.");
            return new ResultadoSecundarias { Avisos = avisos };
        }

        var calculadas = new List<SecundariaCalculada>();
        var vertices = new List<PontoCoordenada>();
        var irradiacoes = new List<PontoCoordenada>();
        var descartados = new List<string>();
        var apoio = new List<PontoCoordenada>(principalCompensada);

        foreach (var ps in deteccao.Secundarias.Where(p => pedidas.Contains(p.Nome)))
        {
            ResultadoPoligonal r;
            try
            {
                r = CalculoPoligonalSecundariaService.Calcular(rede, ps, estacoes, principalCompensada, perfil, decisoes,
                    ParametrosTolerancia.PoligonalSecundariaPS);
            }
            catch (DadosInsuficientesException ex)
            {
                avisos.Add($"{ps.Nome}: {ex.Message}");
                continue;
            }

            string assinatura = CalculoRedePoligonal.AssinaturaDe(r.PontosCompensados);
            var gravado = aceites.LastOrDefault(a => string.Equals(a.Secundaria, ps.Nome, StringComparison.OrdinalIgnoreCase));
            if (gravado != null)
            {
                bool mesmo = string.Equals(gravado.VersaoPrincipal, rede.VersaoPrincipal, StringComparison.Ordinal) &&
                             string.Equals(gravado.AssinaturaSecundaria, assinatura, StringComparison.Ordinal);
                if (mesmo && rede.Secundaria(ps.Nome)?.PendenteAceiteRt == true)
                    rede.RegistrarAceiteRt(ps.Nome, gravado.Aceite);
                else
                    descartados.Add(ps.Nome);
            }

            var conformidade = ConformidadePoligonalSecundaria.Avaliar(r, finalidade, rede.Secundaria(ps.Nome)?.Aceite);
            var controles = ControlesSubstitutosPsService.Avaliar(ps, estacoes, principalCompensada, perfil);

            ResultadoIrradiacoesSecundaria? irr = null;
            if (rede.SecundariaServeDeApoio(ps.Nome))
            {
                irr = IrradiacoesSecundariaService.Calcular(rede, r, estacoes, apoio);
                var novos = VerticesNovos(r, apoio);
                vertices.AddRange(novos);
                apoio.AddRange(novos);
                irradiacoes.AddRange(irr.Pontos);
                avisos.AddRange(irr.Avisos.Select(a => $"{ps.Nome}: {a}"));
            }

            calculadas.Add(new SecundariaCalculada(ps, r, conformidade, controles, irr, assinatura));
        }

        foreach (var nome in pedidas.Where(n => !deteccao.Secundarias.Any(p => string.Equals(p.Nome, n, StringComparison.OrdinalIgnoreCase))))
            avisos.Add($"A secundária '{nome}' não existe nesta caderneta.");

        return new ResultadoSecundarias
        {
            Calculadas = calculadas,
            Vertices = vertices,
            Irradiacoes = irradiacoes,
            AceitesDescartados = descartados,
            Avisos = avisos
        };
    }

    /// <summary>Vértices compensados da PS que não são pontos de apoio já conhecidos (A00, A01…).</summary>
    private static List<PontoCoordenada> VerticesNovos(ResultadoPoligonal r, IReadOnlyList<PontoCoordenada> apoio)
    {
        var conhecidos = new HashSet<string>(apoio.Select(p => p.Nome), StringComparer.OrdinalIgnoreCase);
        var novos = new List<PontoCoordenada>();
        for (int k = 0; k < r.PontosCompensados.Count; k++)
        {
            var p = r.PontosCompensados[k];
            if (conhecidos.Contains(p.Nome) || novos.Any(n => string.Equals(n.Nome, p.Nome, StringComparison.OrdinalIgnoreCase))) continue;
            var b = r.PontosBrutos[k];
            novos.Add(new PontoCoordenada
            {
                Nome = p.Nome,
                X = p.X, Y = p.Y, Z = p.Z,
                XBruto = b.X, YBruto = b.Y, ZBruto = b.Z,
                EhPontoPoligonal = true,
                PoligonalOrigem = r.Nome,
                Descricao = $"Vértice da {r.Nome}"
            });
        }
        return novos;
    }
}
