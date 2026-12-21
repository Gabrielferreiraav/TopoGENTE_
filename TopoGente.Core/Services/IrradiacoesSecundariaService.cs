using System;
using System.Collections.Generic;
using System.Linq;
using TopoGente.Core.Entities;
using TopoGente.Core.Utilities;

namespace TopoGente.Core.Services;

/// <summary>Irradiações feitas das estações de uma PS, a partir das coordenadas compensadas dela (T8).</summary>
public sealed record ResultadoIrradiacoesSecundaria
{
    public required string Poligonal { get; init; }
    public required IReadOnlyList<PontoCoordenada> Pontos { get; init; }

    /// <summary>Ocupações de estações da PS usadas (ré orientada).</summary>
    public required int OcupacoesUsadas { get; init; }

    /// <summary>Visadas a vértices da rede (lances e controles), que não são irradiação.</summary>
    public required int VisadasAVertices { get; init; }

    /// <summary>Ocupações sem ré utilizável: as visadas delas não foram calculadas.</summary>
    public required IReadOnlyList<string> Avisos { get; init; }
}

/// <summary>
/// T8: calcula as irradiações das estações novas de uma PS (A00, A01… que não são vértices da PP) só depois de a PS
/// estar aprovada ou aceita pelo RT, a partir das coordenadas compensadas dela. A orientação de cada ocupação vem da
/// ré (BS) dela: azimute ré pelas coordenadas compensadas da rede menos a leitura horizontal da ré.
/// </summary>
public static class IrradiacoesSecundariaService
{
    public static ResultadoIrradiacoesSecundaria Calcular(
        CalculoRedePoligonal rede,
        ResultadoPoligonal ps,
        IReadOnlyList<Estacao> todasEstacoes,
        IEnumerable<PontoCoordenada> verticesDaRede)
    {
        ArgumentNullException.ThrowIfNull(rede);
        ArgumentNullException.ThrowIfNull(ps);
        ArgumentNullException.ThrowIfNull(todasEstacoes);

        rede.ExigirSecundariaApoio(ps.Nome);
        if (!string.Equals(ps.VersaoPrincipalUsada, rede.VersaoPrincipal, StringComparison.Ordinal))
            throw new DadosInsuficientesException(
                $"O resultado da secundária '{ps.Nome}' é de outra versão da principal: calcule-a de novo antes das irradiações.");

        // Vértices conhecidos: PP (e outras PS já calculadas) + os desta PS, que prevalecem.
        var vertices = new Dictionary<string, PontoCoordenada>(StringComparer.OrdinalIgnoreCase);
        foreach (var v in verticesDaRede ?? Enumerable.Empty<PontoCoordenada>()) vertices[v.Nome] = v;
        var fixos = new HashSet<string>(vertices.Keys, StringComparer.OrdinalIgnoreCase);
        foreach (var v in ps.PontosCompensados) vertices[v.Nome] = v;

        // Estações novas da PS: as de vértices compensados por ela, não fixas (as fixas já irradiam pela PP).
        var estacoesNovas = new HashSet<string>(
            ps.PontosCompensados.Select(p => p.Nome).Where(n => !fixos.Contains(n)), StringComparer.OrdinalIgnoreCase);

        var pontos = new List<PontoCoordenada>();
        var avisos = new List<string>();
        int ocupacoes = 0, visadasAVertices = 0;

        foreach (var estacao in todasEstacoes.Where(e => estacoesNovas.Contains(e.Nome)))
        {
            var est = vertices[estacao.Nome];
            var re = estacao.Leituras.FirstOrDefault(l =>
                string.Equals((l.Purpose ?? string.Empty).Trim(), "re", StringComparison.OrdinalIgnoreCase));
            if (re == null || !vertices.TryGetValue(re.PontoVisado, out var pontoRe))
            {
                int perdidas = estacao.Leituras.Count(l => !ReferenceEquals(l, re) && !vertices.ContainsKey(l.PontoVisado));
                avisos.Add(re == null
                    ? $"{estacao.Nome}: ocupação sem visada de ré; {perdidas} irradiação(ões) não calculada(s)."
                    : $"{estacao.Nome}: ré '{re.PontoVisado}' não é vértice da rede; {perdidas} irradiação(ões) não calculada(s).");
                continue;
            }

            ocupacoes++;
            double azRe = GeometriaTopograficaHelper.CalcularAzimutePorCoordenadas(est.X, est.Y, pontoRe.X, pontoRe.Y);
            double orientacao = GeometriaTopograficaHelper.Normalizar360(azRe - re.AnguloHorizontal);

            foreach (var leitura in estacao.Leituras)
            {
                if (ReferenceEquals(leitura, re)) continue;
                if (vertices.ContainsKey(leitura.PontoVisado)) { visadasAVertices++; continue; } // lance ou controle

                var p = GeometriaTopograficaHelper.CalcularPontoIrradiado(est, leitura, orientacao);
                p.XBruto = p.X;
                p.YBruto = p.Y;
                p.ZBruto = p.Z;
                p.Descricao = leitura.Observacao ?? string.Empty;
                p.LeituraOrigem = leitura;
                p.LeituraReOrigem = re;
                p.PoligonalOrigem = ps.Nome;
                pontos.Add(p);
            }
        }

        return new ResultadoIrradiacoesSecundaria
        {
            Poligonal = ps.Nome,
            Pontos = pontos,
            OcupacoesUsadas = ocupacoes,
            VisadasAVertices = visadasAVertices,
            Avisos = avisos
        };
    }
}
