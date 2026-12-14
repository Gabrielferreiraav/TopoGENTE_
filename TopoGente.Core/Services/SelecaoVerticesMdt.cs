using System;
using System.Collections.Generic;
using TopoGente.Core.Entities;
using TopoGENTE.Domain.ValueObjects;

namespace TopoGente.Core.Services
{
    /// <summary>
    /// Seleciona, dentre os pontos calculados de um levantamento, os vértices que alimentam o MDT.
    ///
    /// Problema: numa poligonal fechada a estação de partida é reocupada no fechamento
    /// (E1 → P1 → … → E1), e a lista de pontos traz o mesmo ponto físico duas vezes. Dois vértices
    /// coincidentes não definem superfície: o triangulador os rejeita (tolerância de coincidência).
    ///
    /// Regra: um ponto é <b>reocupação</b> de outro anterior quando tem o mesmo nome e coincide com
    /// ele dentro da tolerância, em planimetria e em altimetria. A reocupação é descartada e o primeiro
    /// registro é mantido. Pontos coincidentes com nomes diferentes, ou de mesmo nome em posições
    /// distintas, não são resolvidos aqui: são inconsistências do levantamento e devem chegar ao
    /// triangulador para serem rejeitadas com mensagem explícita.
    ///
    /// Pontos medidos de novo (nome repetido a até o limite do projeto, ver <see cref="ClassificadorNomesRepetidos"/>)
    /// são passados em <c>excluir</c>: o mesmo ponto físico não entra duas vezes no MDT.
    ///
    /// O Id de cada vértice é o índice do ponto na lista de entrada, preservando o vínculo com a
    /// inspeção de pontos na tela.
    /// </summary>
    public static class SelecaoVerticesMdt
    {
        public static (TerrainVertex[] Vertices, IReadOnlyList<int> IndicesDescartados) Selecionar(
            IReadOnlyList<PontoCoordenada> pontos, double tolerancia, IReadOnlySet<PontoCoordenada>? excluir = null)
        {
            ArgumentNullException.ThrowIfNull(pontos);
            if (!(tolerancia >= 0) || double.IsInfinity(tolerancia))
                throw new ArgumentOutOfRangeException(nameof(tolerancia), tolerancia, "A tolerância deve ser finita e não negativa.");

            var vertices = new List<TerrainVertex>(pontos.Count);
            var descartados = new List<int>();
            var primeiroPorNome = new Dictionary<string, int>(StringComparer.Ordinal);

            for (int i = 0; i < pontos.Count; i++)
            {
                var p = pontos[i];
                if (excluir != null && excluir.Contains(p))
                {
                    descartados.Add(i);
                    continue;
                }

                if (!string.IsNullOrEmpty(p.Nome) && primeiroPorNome.TryGetValue(p.Nome, out int j))
                {
                    var q = pontos[j];
                    double dx = p.X - q.X, dy = p.Y - q.Y;
                    if (dx * dx + dy * dy <= tolerancia * tolerancia && Math.Abs(p.Z - q.Z) <= tolerancia)
                    {
                        descartados.Add(i);
                        continue;
                    }
                }
                else if (!string.IsNullOrEmpty(p.Nome))
                {
                    primeiroPorNome[p.Nome] = i;
                }

                vertices.Add(new TerrainVertex(p.X, p.Y, p.Z, i));
            }

            return (vertices.ToArray(), descartados);
        }
    }
}
