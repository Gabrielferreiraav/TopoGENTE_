using System;
using System.Linq;
using TopoGENTE.Domain.Exceptions;
using TopoGENTE.Domain.ValueObjects;
using TopoGENTE.Infrastructure.Adapters;
using Xunit;

namespace TopoGente.Test.MDT;

/// <summary>
/// CT-MDT-007: Edição interativa do MDT sobre o adaptador real, reproduzindo as sequências de
/// Execute/Undo dos comandos da UI (InsertVertexCommand, DeleteVertexCommand, AddBreaklineCommand,
/// DeleteBreaklineCommand). Os testes E2E da UI usam um triangulador falso; estes cobrem o motor.
///
/// Invariante: desfazer uma operação devolve exatamente a malha anterior (mesmo conjunto de
/// triângulos), pois o adaptador reconstrói a malha a partir das coleções mestre e a CDT de
/// pontos em posição geral é única.
/// </summary>
public class EdicaoIncrementalMdtTests
{
    private static TerrainVertex[] Nuvem(int n, int seed)
    {
        var rng = new Random(seed);
        return Enumerable.Range(0, n)
            .Select(i => new TerrainVertex(rng.NextDouble() * 100.0, rng.NextDouble() * 100.0, 600.0 + rng.NextDouble() * 10.0, i))
            .ToArray();
    }

    private static (RichFeatureTinfourAdapter Adapter, TerrainVertex[] Pontos, Breakline Breakline) MalhaComBreakline()
    {
        var pontos = Nuvem(200, 17);
        var oeste = pontos.MinBy(p => p.X);
        var leste = pontos.MaxBy(p => p.X);
        var adapter = new RichFeatureTinfourAdapter();
        var breakline = new Breakline(oeste.Id, leste.Id);
        adapter.GenerateBaseDelaunayMesh(pontos, [breakline], 0.001);
        return (adapter, pontos, breakline);
    }

    private static System.Collections.Generic.HashSet<(int, int, int)> Malha(RichFeatureTinfourAdapter a) =>
        MalhaInvariantes.TriangulosCanonicos(a.GetCurrentMesh().Triangles);

    [Fact]
    public void InsertVertexCommand_ExecuteEUndo_ComBreaklineAtiva_RestauraAMalha()
    {
        var (adapter, _, breakline) = MalhaComBreakline();
        var antes = Malha(adapter);
        var novo = new TerrainVertex(33.3, 66.6, 605.0, 900);

        adapter.InsertVertex(novo);                         // Execute
        Assert.Contains(adapter.GetCurrentMesh().Triangles, t => t.V0 == 900 || t.V1 == 900 || t.V2 == 900);
        Assert.True(adapter.ExisteBreakline(breakline));

        adapter.RemoveVertex(novo.Id);                      // Undo
        Assert.Equal(antes, Malha(adapter));
    }

    [Fact]
    public void DeleteVertexCommand_ExecuteEUndo_SemBreaklines_RestauraAMalha()
    {
        var pontos = Nuvem(200, 18);
        var adapter = new RichFeatureTinfourAdapter();
        adapter.GenerateBaseDelaunayMesh(pontos, [], 0.001);
        var antes = Malha(adapter);
        var memento = pontos[42];

        adapter.RemoveVertex(memento.Id);                   // Execute
        Assert.DoesNotContain(adapter.GetCurrentMesh().Vertices, v => v.Id == memento.Id);

        adapter.InsertVertex(memento);                      // Undo (inserção incremental)
        Assert.Equal(antes, Malha(adapter));
    }

    [Fact]
    public void DeleteVertexCommand_VerticeAncoraDeBreakline_BloqueadoSemAlterarAMalha()
    {
        var (adapter, _, breakline) = MalhaComBreakline();
        var antes = Malha(adapter);

        Assert.Throws<TopologicalInvarianceException>(() => adapter.RemoveVertex(breakline.StartVertexId));

        Assert.Equal(antes, Malha(adapter));
        Assert.True(adapter.ExisteBreakline(breakline));
    }

    [Fact]
    public void AddBreaklineCommand_ExecuteEUndo_RestauraAMalhaDelaunay()
    {
        var pontos = Nuvem(200, 19);
        var adapter = new RichFeatureTinfourAdapter();
        adapter.GenerateBaseDelaunayMesh(pontos, [], 0.001);
        var antes = Malha(adapter);
        var breakline = new Breakline(pontos.MinBy(p => p.Y).Id, pontos.MaxBy(p => p.Y).Id);

        adapter.AddConstraint(breakline);                   // Execute
        Assert.True(MalhaInvariantes.ArestaExiste(adapter.GetCurrentMesh().Triangles,
            breakline.StartVertexId, breakline.EndVertexId));

        adapter.RemoveConstraint(breakline);                // Undo
        Assert.Equal(antes, Malha(adapter));
    }

    [Fact]
    public void DeleteBreaklineCommand_ExecuteEUndo_ComUpsertDosExtremos_RestauraAMalha()
    {
        var (adapter, pontos, breakline) = MalhaComBreakline();
        var antes = Malha(adapter);
        var porId = pontos.ToDictionary(p => p.Id);

        adapter.RemoveConstraint(breakline);                // Execute

        // Undo, exatamente como DeleteBreaklineCommand: upsert dos extremos e reinserção da restrição.
        adapter.InsertVertex(porId[breakline.StartVertexId]);
        adapter.InsertVertex(porId[breakline.EndVertexId]);
        adapter.AddConstraint(breakline);

        Assert.Equal(antes, Malha(adapter));
    }

    [Fact]
    public void InsertVertex_MesmoIdComNovaPosicao_MoveOVerticeEReconstroi()
    {
        var (adapter, pontos, breakline) = MalhaComBreakline();
        var livre = pontos.First(p => p.Id != breakline.StartVertexId && p.Id != breakline.EndVertexId);
        var movido = livre with { X = livre.X + 0.5, Z = livre.Z + 1.0 };

        adapter.InsertVertex(movido);

        var (vertices, triangulos) = adapter.GetCurrentMesh();
        Assert.Equal(movido, vertices.Single(v => v.Id == livre.Id));
        Assert.Equal(pontos.Length, vertices.Length);
        Assert.Equal(MalhaInvariantes.TriangulosEsperadosPorEuler(vertices), triangulos.Length);
        Assert.True(adapter.ExisteBreakline(breakline));
    }
}
