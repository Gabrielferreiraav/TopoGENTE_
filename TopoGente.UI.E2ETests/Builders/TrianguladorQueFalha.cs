using System;
using System.Collections.Generic;
using TopoGENTE.Domain.Ports;
using TopoGENTE.Domain.ValueObjects;

namespace TopoGente.UI.E2ETests.Builders;

/// <summary>
/// Triangulador falso que lança uma exceção comum (não de domínio) ao gerar a malha:
/// simula um defeito interno do adaptador para conferir como a falha chega à tela e ao laudo.
/// </summary>
internal sealed class TrianguladorQueFalha : ITerrainTriangulator
{
    public const string Mensagem = "Falha simulada no adaptador de triangulação.";

    public (TerrainVertex[] Vertices, TerrainTriangle[] Triangles) GenerateBaseDelaunayMesh(
        ReadOnlySpan<TerrainVertex> rawPoints, ReadOnlySpan<Breakline> topographicBreaklines, double toleranceThreshold) =>
        throw new InvalidOperationException(Mensagem);

    public (TerrainVertex[] Vertices, TerrainTriangle[] Triangles) GetCurrentMesh() => (Array.Empty<TerrainVertex>(), Array.Empty<TerrainTriangle>());
    public void InsertVertex(TerrainVertex vertex) { }
    public void RemoveVertex(int vertexId) { }
    public void AddConstraint(Breakline breakline) { }
    public void RemoveConstraint(Breakline breakline) { }
    public IEnumerable<Breakline> GetActiveBreaklines() => Array.Empty<Breakline>();
    public bool ExisteBreakline(Breakline breakline) => false;
}
