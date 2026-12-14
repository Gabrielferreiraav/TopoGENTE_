using System;
using TopoGENTE.Domain.Exceptions;
using TopoGENTE.Domain.ValueObjects;

namespace TopoGENTE.Domain.Ports;

/// <summary>
/// Porta de domínio responsável pela orquestração do motor de malhas triangulares (CDT).
/// Protege o núcleo matemático contra o acoplamento com bibliotecas externas (ex: Tinfour.NET, Sweep-line native engines).
///
/// CONTRATO (válido para qualquer implementação):
///   - Vértices são identificados pelo <see cref="TerrainVertex.Id"/>, único na malha; a posição
///     num array nunca é significativa. Triângulos referenciam vértices por Id.
///   - Triangulação de Delaunay Restrita pura: nenhum ponto é criado; cada breakline é exatamente
///     uma aresta entre dois vértices de campo; a contagem de triângulos é a de Euler,
///     T = 2n − 2 − h, com ou sem breaklines.
///   - Breaklines não podem se cruzar, formar junção em T, sobrepor-se, nem ter vértice de campo
///     a menos da tolerância planimétrica do seu interior (<see cref="BreaklineConflictException"/>).
///   - Toda mutação é atômica: se lançar exceção, a malha e as coleções ficam como estavam.
/// </summary>
public interface ITerrainTriangulator
{
    /// <summary>
    /// Gera a malha de Delaunay Restrita garantindo que as linhas de quebra morfológicas não sejam transpassadas.
    /// Adota ReadOnlySpan para evitar alocações de memória desenfreadas e não engatilhar LOH (Large Object Heap) 
    /// em coleções gigantescas.
    /// </summary>
    /// <param name="rawPoints">Conjunto de pontos primitivos (nuvem de pontos/levantamento), com Ids únicos.</param>
    /// <param name="topographicBreaklines">Restrições morfológicas rigorosas (breaklines), referenciando vértices por Id.</param>
    /// <param name="toleranceThreshold">
    /// Tolerância planimétrica do levantamento, em unidades de coordenada (m em UTM ou em plano topográfico
    /// local): vértices mais próximos entre si, ou do interior de uma breakline, são rejeitados. Vale também
    /// para as edições posteriores.
    /// </param>
    /// <exception cref="TopoGenteDomainException">Nuvem vazia, Ids duplicados, tolerância inválida ou vértices coincidentes.</exception>
    /// <exception cref="InvalidBreaklineException">Breakline referencia Id inexistente.</exception>
    /// <exception cref="BreaklineConflictException">Conflito topológico entre breaklines ou com vértices.</exception>
    /// <returns>Uma tupla otimizada com os vértices unificados (livres de sobreposição) e a listagem de triângulos formados.</returns>
    (TerrainVertex[] Vertices, TerrainTriangle[] Triangles) GenerateBaseDelaunayMesh(
        ReadOnlySpan<TerrainVertex> rawPoints,
        ReadOnlySpan<Breakline> topographicBreaklines,
        double toleranceThreshold);

    /// <summary>
    /// Retorna a malha de Delaunay atual do adaptador. 
    /// O(N) para exportação, mas sem custo de retriangulação.
    /// </summary>
    (TerrainVertex[] Vertices, TerrainTriangle[] Triangles) GetCurrentMesh();

    /// <summary>
    /// Insere (ou atualiza) um vértice. Mesmo Id com os mesmos dados: operação nula (idempotente).
    /// Mesmo Id com dados diferentes: o vértice é movido. Custo: O(log N) sem breaklines ativas;
    /// com breaklines, reconstrução da malha, O(N log N).
    /// </summary>
    void InsertVertex(TerrainVertex vertex);

    /// <summary>
    /// Remove um vértice da malha, reconstituindo o vazio gerado via critério de Delaunay.
    /// Vértice que ancora breakline ativa: <see cref="TopologicalInvarianceException"/>.
    /// </summary>
    void RemoveVertex(int vertexId);

    /// <summary>
    /// Adiciona uma restrição física (Breakline) forçando a reconfiguração de arestas cruzadas.
    /// Mesma validação da geração base (<see cref="InvalidBreaklineException"/>,
    /// <see cref="BreaklineConflictException"/>).
    /// </summary>
    void AddConstraint(Breakline breakline);

    /// <summary>
    /// Remove uma restrição física e restaura a optimalidade plana de Delaunay.
    /// </summary>
    void RemoveConstraint(Breakline breakline);

    /// <summary>
    /// Retorna as restrições ativas na malha.
    /// </summary>
    IEnumerable<Breakline> GetActiveBreaklines();

    /// <summary>
    /// Verifica a existência ativa de uma restrição morfológica. 
    /// Útil para validação pré-transição.
    /// </summary>
    bool ExisteBreakline(Breakline breakline);
}
