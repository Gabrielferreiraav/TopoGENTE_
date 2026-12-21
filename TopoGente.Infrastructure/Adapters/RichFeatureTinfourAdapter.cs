using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Tinfour.Core.Common;
using Tinfour.Core.Contour;
using Tinfour.Core.Interpolation;
using Tinfour.Core.Standard;
using Tinfour.Core.Utils;
using TopoGENTE.Domain.Exceptions;
using TopoGENTE.Domain.Ports;
using TopoGENTE.Domain.ValueObjects;

namespace TopoGENTE.Infrastructure.Adapters;

/// <summary>
/// Adaptador de infraestrutura (Arquitetura Hexagonal) para a biblioteca Tinfour.NET — API real NuGet 0.99.0-rc1.
///
/// Responsabilidades:
///   - Triangulação de Delaunay Restrita (CDT) com suporte a Breaklines morfológicas.
///   - Interpolação altimétrica por Vizinhos Naturais de Sibson (Natural Neighbor).
///   - Geração de mapa isohípsico (curvas de nível) por Marching Triangles.
///   - Rasterização paralela de grid volumétrico via TPL com thread-safety garantido.
///
/// MODELO DE ESTADO:
///   A fonte de verdade são as coleções mestre de domínio (<see cref="_domainVertices"/> e
///   <see cref="_activeBreaklines"/>). O motor Tinfour é um artefato derivado delas.
///   Toda mutação segue o protocolo "validar → construir candidato → confirmar": o motor
///   candidato é montado a partir de CÓPIAS das coleções e só substitui o estado atual
///   se a construção terminar sem exceção. Uma falha nunca deixa coleções e malha divergentes.
///
/// RESTRIÇÕES DO TINFOUR.NET QUE MOLDAM ESTE ADAPTADOR (verificadas na 0.99.0-rc1):
///   - Não há remoção de vértices nem de restrições: remover exige reconstrução.
///   - AddConstraints deve ser chamado uma única vez por instância de IncrementalTin
///     (o fonte documenta múltiplas chamadas como "undefined results"): com breaklines
///     ativas, inserir vértice exige reconstrução.
///   - AddConstraints com restoreConformity = true subdivide as breaklines com vértices
///     sintéticos (Steiner) cujos índices colidem com os Ids de campo. Este adaptador usa
///     CDT pura (restoreConformity = false): nenhum ponto é inventado, cada breakline é
///     exatamente uma aresta restrita entre dois vértices de campo.
///   - IncrementalTin.Lock() é apenas uma flag que bloqueia Add(); não protege leituras.
///     A exclusão mútua é garantida por <see cref="_syncLock"/>, e o motor nunca é selado.
///
/// CICLO DE VIDA: Deve ser registrado como TRANSIENT no container de DI.
///   Uma instância por cenário de levantamento. Nunca compartilhe entre cenários paralelos.
///
/// THREAD-SAFETY:
///   Todas as operações públicas são protegidas por exclusão mútua via lock (_syncLock).
///   Coleções retornadas são snapshots materializados (arrays), desconectados do motor interno.
///   Iteradores diferidos (yield return) são estritamente proibidos em métodos sincronizados.
/// </summary>
public sealed class RichFeatureTinfourAdapter : ITerrainTriangulator, ITopographicAnalytics, IDisposable
{
    /// <summary>
    /// Razão entre a tolerância de fusão de vértices do Tinfour e o espaçamento nominal
    /// informado ao construtor de IncrementalTin (medida na 0.99.0-rc1:
    /// Thresholds(s).GetVertexTolerance() = s·10⁻⁵).
    /// </summary>
    private const double RazaoFusaoTinfour = 1e-5;

    // -------------------------------------------------------------------------
    // Campos de Estado Interno
    // -------------------------------------------------------------------------

    /// <summary>
    /// Monitor de exclusão mútua. Encapsula TODAS as leituras e escritas ao _tinEngine,
    /// impedindo que a Thread STA de UI modifique a malha enquanto uma Worker Thread
    /// do ThreadPool gera isolinhas ou extrai triângulos.
    /// </summary>
    private readonly System.Threading.Lock _syncLock = new();

    /// <summary>
    /// Motor de triangulação derivado das coleções mestre. Nulo antes da primeira geração
    /// ou quando a coleção de vértices fica vazia.
    /// </summary>
    private IncrementalTin? _tinEngine;

    /// <summary>
    /// Cota de referência subtraída de todo Z antes de entregá-lo ao motor e somada de volta
    /// em todas as saídas (interpolação, raster, curvas de nível).
    ///
    /// Motivo: o Tinfour.NET 0.99.0-rc1 armazena o Z dos vértices em precisão simples (float),
    /// como o Tinfour Java. Medido: erro de interpolação de ~2·10⁻⁷ m com cotas próximas de 0,
    /// ~3·10⁻⁵ m com cotas de 650 m e ~2·10⁻⁴ m com cotas de 6 500 m, inclusive na interpolação
    /// linear. Com a referência no meio da amplitude altimétrica, o float só representa o relevo
    /// (dezenas de metros), e a quantização cai para a ordem de 10⁻⁶ m.
    /// </summary>
    private double _cotaReferencia;

    /// <summary>
    /// Coleção mestre de vértices de domínio indexados por Id. Fonte de verdade da malha.
    /// Substituída por inteiro a cada confirmação (nunca mutada antes de o motor candidato existir),
    /// exceto na inserção incremental sem breaklines, onde é atualizada após o Add bem-sucedido.
    /// </summary>
    private Dictionary<int, TerrainVertex> _domainVertices = [];

    /// <summary>
    /// Coleção mestre de breaklines ativas. Necessária para Block Delete e para reconstrução.
    /// </summary>
    private HashSet<Breakline> _activeBreaklines = [];

    /// <summary>
    /// Elevações mínima e máxima da malha — recalculadas a cada confirmação.
    /// </summary>
    private double _minZ = double.MaxValue;
    private double _maxZ = double.MinValue;

    /// <summary>
    /// Tolerância planimétrica de coincidência (unidades de coordenada) fixada na geração base
    /// a partir de <c>toleranceThreshold</c>. Vale para todas as reconstruções posteriores.
    /// </summary>
    private double _toleranciaCoincidencia;

    private bool _disposed;

    // -------------------------------------------------------------------------
    // ITerrainTriangulator — Triangulação Base
    // -------------------------------------------------------------------------

    /// <summary>
    /// Constrói a malha de Delaunay Restrita a partir de uma nuvem de pontos e de breaklines morfológicas.
    /// As breaklines referenciam vértices pelo <see cref="TerrainVertex.Id"/>, que deve ser único;
    /// a posição do vértice no span é irrelevante.
    /// </summary>
    /// <param name="toleranceThreshold">
    /// Tolerância planimétrica de coincidência, em unidades de coordenada (metros em UTM ou STL):
    /// dois vértices de Ids distintos mais próximos do que isso são rejeitados como duplicados,
    /// em vez de serem fundidos em silêncio pelo motor.
    /// </param>
    /// <exception cref="TopoGenteDomainException">Nuvem vazia, Ids duplicados, tolerância inválida ou vértices coincidentes.</exception>
    /// <exception cref="InvalidBreaklineException">Breakline referencia Id inexistente.</exception>
    /// <exception cref="BreaklineConflictException">Breaklines se cruzam fora de vértice comum.</exception>
    public (TerrainVertex[] Vertices, TerrainTriangle[] Triangles) GenerateBaseDelaunayMesh(
        ReadOnlySpan<TerrainVertex> rawPoints,
        ReadOnlySpan<Breakline> topographicBreaklines,
        double toleranceThreshold)
    {
        if (rawPoints.IsEmpty)
            throw new TopoGenteDomainException("Nuvem de pontos vazia: impossível triangular.");

        if (!double.IsFinite(toleranceThreshold) || toleranceThreshold <= 0)
            throw new TopoGenteDomainException(
                $"A tolerância de coincidência deve ser finita e estritamente positiva. Valor recebido: {toleranceThreshold}");

        var vertices = new Dictionary<int, TerrainVertex>(rawPoints.Length);
        foreach (var p in rawPoints)
        {
            if (!vertices.TryAdd(p.Id, p))
                throw new TopoGenteDomainException(
                    $"Id de vértice duplicado na nuvem de pontos: {p.Id}. Cada vértice de campo deve ter Id único.");
        }

        var breaklines = new HashSet<Breakline>(topographicBreaklines.Length);
        foreach (var bl in topographicBreaklines)
            breaklines.Add(bl);

        lock (_syncLock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ConstruirEConfirmar(vertices, breaklines, toleranceThreshold);
            return ExtractDomainMesh();
        }
    }

    /// <summary>
    /// Retorna a malha de Delaunay atual do adaptador.
    /// Snapshot materializado em array, desconectado do motor interno.
    /// </summary>
    public (TerrainVertex[] Vertices, TerrainTriangle[] Triangles) GetCurrentMesh()
    {
        lock (_syncLock)
        {
            AssertMeshReady();
            return ExtractDomainMesh();
        }
    }

    // -------------------------------------------------------------------------
    // ITerrainTriangulator — Operações Incrementais
    // -------------------------------------------------------------------------

    /// <summary>
    /// Insere (ou atualiza) um vértice na malha.
    ///   - Id já existente com os mesmos dados: operação nula (idempotência exigida pelo
    ///     Undo de DeleteBreaklineCommand).
    ///   - Id já existente com dados diferentes: o vértice é substituído e a malha reconstruída.
    ///   - Id novo, sem breaklines ativas: inserção incremental no motor, O(log N).
    ///   - Id novo, com breaklines ativas: reconstrução (o Tinfour não admite novo AddConstraints).
    /// </summary>
    public void InsertVertex(TerrainVertex vertex)
    {
        lock (_syncLock)
        {
            AssertMeshReady();

            if (_domainVertices.TryGetValue(vertex.Id, out var existente))
            {
                if (existente == vertex) return;

                var substituidos = new Dictionary<int, TerrainVertex>(_domainVertices) { [vertex.Id] = vertex };
                ConstruirEConfirmar(substituidos, new HashSet<Breakline>(_activeBreaklines));
                return;
            }

            if (_activeBreaklines.Count == 0)
            {
                // O motor nunca é selado (Lock), e sem AddConstraints o Tinfour aceita Add.
                // A coincidência é checada antes, pois o Tinfour fundiria o vértice em silêncio.
                // A coleção mestre só muda depois que o motor aceitou o vértice.
                ValidarVerticesCoincidentes(_domainVertices.Values.Append(vertex), _toleranciaCoincidencia);
                _tinEngine!.Add(ParaTinfour(vertex, _cotaReferencia));
                _domainVertices[vertex.Id] = vertex;
                if (vertex.Z < _minZ) _minZ = vertex.Z;
                if (vertex.Z > _maxZ) _maxZ = vertex.Z;
                return;
            }

            var ampliados = new Dictionary<int, TerrainVertex>(_domainVertices) { [vertex.Id] = vertex };
            ConstruirEConfirmar(ampliados, new HashSet<Breakline>(_activeBreaklines));
        }
    }

    /// <summary>
    /// Remove um vértice da malha com verificação de integridade topológica (Block Delete).
    /// Se o vértice ancorar breaklines ativas, lança TopologicalInvarianceException.
    /// Caso contrário, reconstrói a malha (Tinfour.NET não suporta deleção incremental).
    /// </summary>
    public void RemoveVertex(int vertexId)
    {
        lock (_syncLock)
        {
            AssertMeshReady();

            if (!_domainVertices.ContainsKey(vertexId)) return;

            // Block Delete: verificar integridade referencial
            int anchoredCount = 0;
            foreach (var bl in _activeBreaklines)
            {
                if (bl.StartVertexId == vertexId || bl.EndVertexId == vertexId)
                    anchoredCount++;
            }

            if (anchoredCount > 0)
                throw new TopologicalInvarianceException(vertexId, anchoredCount);

            var restantes = new Dictionary<int, TerrainVertex>(_domainVertices);
            restantes.Remove(vertexId);
            ConstruirEConfirmar(restantes, new HashSet<Breakline>(_activeBreaklines));
        }
    }

    /// <summary>
    /// Adiciona uma restrição física (Breakline) à malha, com a mesma validação da geração base.
    /// </summary>
    /// <exception cref="InvalidBreaklineException">Breakline referencia Id inexistente.</exception>
    /// <exception cref="BreaklineConflictException">A breakline cruza outra já ativa.</exception>
    public void AddConstraint(Breakline breakline)
    {
        lock (_syncLock)
        {
            AssertMeshReady();

            if (_activeBreaklines.Contains(breakline)) return;

            var ampliadas = new HashSet<Breakline>(_activeBreaklines) { breakline };
            ConstruirEConfirmar(new Dictionary<int, TerrainVertex>(_domainVertices), ampliadas);
        }
    }

    /// <summary>
    /// Remove uma restrição física e restaura a optimalidade plana de Delaunay.
    /// Tinfour.NET não suporta deleção incremental de restrições — reconstrói a malha.
    /// </summary>
    public void RemoveConstraint(Breakline breakline)
    {
        lock (_syncLock)
        {
            AssertMeshReady();

            if (!_activeBreaklines.Contains(breakline)) return;

            var reduzidas = new HashSet<Breakline>(_activeBreaklines);
            reduzidas.Remove(breakline);
            ConstruirEConfirmar(new Dictionary<int, TerrainVertex>(_domainVertices), reduzidas);
        }
    }

    public IEnumerable<Breakline> GetActiveBreaklines()
    {
        lock (_syncLock)
        {
            AssertMeshReady();
            return [.. _activeBreaklines];
        }
    }

    public bool ExisteBreakline(Breakline breakline)
    {
        lock (_syncLock)
        {
            if (_disposed || _tinEngine == null) return false;
            return _activeBreaklines.Contains(breakline);
        }
    }

    // -------------------------------------------------------------------------
    // ITopographicAnalytics — Interpolação Pontual (Sibson / Natural Neighbor)
    // -------------------------------------------------------------------------

    /// <summary>
    /// Interpola a cota de um ponto arbitrário sobre a malha TIN usando o método
    /// dos Vizinhos Naturais de Sibson.
    ///
    /// O NaturalNeighborInterpolator do Tinfour.NET 0.99.0-rc1 devolve NaN para pontos que caem
    /// exatamente sobre uma aresta restrita (breakline) ou sobre a borda do casco convexo, embora
    /// pertençam ao domínio. Nesses pontos a cota é obtida pelo plano do triângulo (interpolação
    /// linear), que coincide com a cota da aresta — sobre uma aresta, ambos os métodos devem dar a
    /// interpolação linear entre seus extremos. Só é declarado "fora do casco" o ponto em que
    /// também a interpolação linear devolve NaN. (IsPointInsideTin não é usado: na 0.99.0-rc1 ele
    /// retorna true para pontos externos.)
    /// </summary>
    public double InterpolateExactElevationUsingSibson(double easting, double northing)
    {
        lock (_syncLock)
        {
            AssertMeshReady();

            var natural = new NaturalNeighborInterpolator(_tinEngine!);
            var linear  = new TriangularFacetInterpolator(_tinEngine!);
            double result = InterpolarComSubstituta(natural, linear, easting, northing);

            if (double.IsNaN(result))
                throw new TopoGenteDomainException(
                    $"Ponto ({easting:F3}, {northing:F3}) está fora do casco convexo da malha TIN. " +
                    "A interpolação por Vizinhos Naturais não pode extrapolar além do domínio triangulado.");

            return result + _cotaReferencia;
        }
    }

    /// <summary>
    /// Vizinhos naturais com substituição pela interpolação linear do triângulo quando o
    /// primeiro devolve NaN (ponto sobre aresta restrita ou borda). NaN só fora do casco.
    /// Interpoladores não são thread-safe: cada thread deve passar as suas instâncias.
    /// </summary>
    private static double InterpolarComSubstituta(
        NaturalNeighborInterpolator natural, TriangularFacetInterpolator linear, double x, double y)
    {
        double z = natural.Interpolate(x, y, null);
        return double.IsNaN(z) ? linear.Interpolate(x, y, null) : z;
    }

    // -------------------------------------------------------------------------
    // ITopographicAnalytics — Mapa de Isolinhas (Marching Triangles)
    // -------------------------------------------------------------------------

    /// <summary>
    /// Extrai o mapa isohípsico (curvas de nível) fatiando matematicamente o relevo triangulado.
    /// 
    /// MATERIALIZAÇÃO FORÇADA: A coleção inteira é construída DENTRO do lock e retornada
    /// como array desconectado. Iteradores diferidos (yield return) são proibidos para impedir
    /// que threads consumidoras acessem o motor Tinfour fora da barreira de exclusão mútua.
    /// </summary>
    public IEnumerable<Isoline> ComputeContourMap(double stepInterval, double anchorElevation)
    {
        lock (_syncLock)
        {
            AssertMeshReady();

            if (stepInterval <= 0)
                throw new TopoGenteDomainException(
                    $"A equidistância entre curvas de nível deve ser estritamente positiva. Valor recebido: {stepInterval}");

            // Calcula o vetor de níveis de corte alinhado ao âncora de cota
            List<double> zLevels = [];
            double z = anchorElevation;

            while (z > _minZ) z -= stepInterval;
            z += stepInterval;

            while (z <= _maxZ)
            {
                zLevels.Add(z);
                z += stepInterval;
            }

            if (zLevels.Count == 0) return [];

            // Níveis transladados para o referencial do motor; a cota de cada curva é recuperada
            // pelo nível absoluto correspondente (sem soma em ponto flutuante).
            var absolutoPorRelativo = new Dictionary<double, double>(zLevels.Count);
            foreach (double nivel in zLevels)
                absolutoPorRelativo[nivel - _cotaReferencia] = nivel;

            var builder = new ContourBuilderForTin(_tinEngine!, null, [.. absolutoPorRelativo.Keys], false);
            var contours = builder.GetContours();

            // Materialização forçada: snapshot completo em memória RAM
            List<Isoline> result = [];

            foreach (var contour in contours)
            {
                double contourZ = absolutoPorRelativo.TryGetValue(contour.GetZ(), out var absoluto)
                    ? absoluto
                    : contour.GetZ() + _cotaReferencia;
                double[] xy = contour.GetXY();
                int vertexCount = xy.Length / 2;

                if (vertexCount < 2) continue;

                var isolineVertices = new TerrainVertex[vertexCount];
                for (int i = 0; i < vertexCount; i++)
                {
                    double vx = xy[i * 2];
                    double vy = xy[i * 2 + 1];
                    isolineVertices[i] = new TerrainVertex(vx, vy, contourZ, Id: 0);
                }

                result.Add(new Isoline(contourZ, isolineVertices.AsMemory()));
            }

            return result.ToArray();
        }
    }

    // -------------------------------------------------------------------------
    // Rasterização Paralela — Grid Volumétrico via TPL
    // -------------------------------------------------------------------------

    /// <summary>
    /// Rasteriza um grid regular com Natural Neighbor Interpolation usando Task Parallel Library.
    /// Células sobre breaklines ou sobre a borda usam a interpolação linear do triângulo
    /// (ver <see cref="InterpolateExactElevationUsingSibson"/>); células fora do casco ficam NaN.
    /// O lock é retido durante toda a rasterização para impedir mutações concorrentes.
    /// </summary>
    public double[,] RasterizarGridParalelo(
        double xMin, double yMin, double xMax, double yMax,
        int colunas, int linhas)
    {
        lock (_syncLock)
        {
            AssertMeshReady();

            if (colunas < 2 || linhas < 2)
                throw new TopoGenteDomainException("O grid raster requer mínimo de 2×2 células.");

            double stepX = (xMax - xMin) / (colunas - 1);
            double stepY = (yMax - yMin) / (linhas - 1);
            var raster = new double[linhas, colunas];
            double cotaReferencia = _cotaReferencia;

            Parallel.For(
                fromInclusive: 0,
                toExclusive: linhas,
                // Interpoladores não são thread-safe: um par por thread (THREAD_SAFETY.md do Tinfour.NET).
                localInit: () => (Natural: new NaturalNeighborInterpolator(_tinEngine!),
                                  Linear:  new TriangularFacetInterpolator(_tinEngine!)),
                body: (row, _, interp) =>
                {
                    double y = yMin + row * stepY;
                    for (int col = 0; col < colunas; col++)
                    {
                        double x = xMin + col * stepX;
                        raster[row, col] = InterpolarComSubstituta(interp.Natural, interp.Linear, x, y) + cotaReferencia;
                    }
                    return interp;
                },
                localFinally: _ => { });

            return raster;
        }
    }

    // -------------------------------------------------------------------------
    // IDisposable
    // -------------------------------------------------------------------------

    public void Dispose()
    {
        if (_disposed) return;

        lock (_syncLock)
        {
            _domainVertices = [];
            _activeBreaklines = [];
            _tinEngine = null;
            _minZ = double.MaxValue;
            _maxZ = double.MinValue;
            _disposed = true;
        }
    }

    // -------------------------------------------------------------------------
    // Helpers Privados — Todos chamados DENTRO do lock
    // -------------------------------------------------------------------------

    /// <summary>
    /// Protocolo transacional de mutação: valida e constrói um motor candidato a partir das
    /// coleções informadas e, só se tudo der certo, substitui o estado atual por elas.
    /// As coleções recebidas passam a ser as coleções mestre: o chamador deve entregar cópias.
    /// PRECONDIÇÃO: Deve ser invocado DENTRO do lock (_syncLock).
    /// </summary>
    private void ConstruirEConfirmar(Dictionary<int, TerrainVertex> vertices, HashSet<Breakline> breaklines)
        => ConstruirEConfirmar(vertices, breaklines, _toleranciaCoincidencia);

    private void ConstruirEConfirmar(
        Dictionary<int, TerrainVertex> vertices, HashSet<Breakline> breaklines, double tolerancia)
    {
        var (candidato, cotaReferencia) = ConstruirMotor(vertices, breaklines, tolerancia);

        _toleranciaCoincidencia = tolerancia;
        _cotaReferencia = cotaReferencia;
        _tinEngine = candidato;
        _domainVertices = vertices;
        _activeBreaklines = breaklines;
        RecalcularExtremosAltimetricos();
    }

    /// <summary>
    /// Constrói um motor Tinfour novo, sem tocar no estado do adaptador.
    /// Retorna null quando não há vértices.
    /// </summary>
    private static (IncrementalTin? Motor, double CotaReferencia) ConstruirMotor(
        IReadOnlyDictionary<int, TerrainVertex> vertices,
        IReadOnlyCollection<Breakline> breaklines,
        double tolerancia)
    {
        // --- Validação de domínio: referências por Id e cruzamentos ---
        foreach (var bl in breaklines)
        {
            if (!vertices.ContainsKey(bl.StartVertexId) || !vertices.ContainsKey(bl.EndVertexId))
                throw new InvalidBreaklineException(
                    $"Breakline ({bl.StartVertexId} → {bl.EndVertexId}) referencia vértice inexistente na malha.");
        }

        TopoGente.Core.Services.SweepLineValidator.ValidarCruzamentos(vertices, breaklines, tolerancia);
        TopoGente.Core.Services.SweepLineValidator.ValidarVerticesSobreBreaklines(vertices, breaklines, tolerancia);

        if (vertices.Count == 0) return (null, 0.0);

        ValidarVerticesCoincidentes(vertices.Values, tolerancia);

        // --- Vértices: uma única instância Tinfour por Id, reutilizada nas restrições ---
        var instancias = new Dictionary<int, Vertex>(vertices.Count);
        // Metro inteiro no meio da amplitude: níveis de curva inteiros continuam exatos após a translação.
        double cotaReferencia = Math.Round((vertices.Values.Min(v => v.Z) + vertices.Values.Max(v => v.Z)) / 2.0);
        foreach (var v in vertices.Values)
            instancias[v.Id] = ParaTinfour(v, cotaReferencia);

        var motor = new IncrementalTin(CalcularEspacamentoNominal(vertices.Values, tolerancia));
        motor.PreAllocateForVertices(instancias.Count);
        motor.AddSorted(HilbertSort.Sort(instancias.Values.Cast<IVertex>()));

        // --- Breaklines: CDT pura, sem vértices sintéticos ---
        if (breaklines.Count > 0)
        {
            var constraints = new List<IConstraint>(breaklines.Count);
            foreach (var bl in breaklines)
            {
                constraints.Add(new LinearConstraint(new List<IVertex>(2)
                {
                    instancias[bl.StartVertexId],
                    instancias[bl.EndVertexId]
                }));
            }

            // O Tinfour não sinaliza conflitos: descarta ou subdivide restrições em silêncio.
            // A validação de domínio acima é a barreira; a verificação abaixo é a rede de segurança.
            motor.AddConstraints(constraints, restoreConformity: false);
            VerificarArestasRestritas(motor, breaklines);
        }

        return (motor, cotaReferencia);
    }

    /// <summary>
    /// Pós-condição da CDT: cada breakline deve existir como exatamente uma aresta restrita
    /// entre seus dois vértices de campo. Detecta qualquer descarte ou subdivisão silenciosa
    /// do motor que a validação de domínio não tenha previsto (ex.: fusão de vértices quase
    /// coincidentes pela tolerância interna do Tinfour).
    /// </summary>
    private static void VerificarArestasRestritas(IncrementalTin motor, IReadOnlyCollection<Breakline> breaklines)
    {
        var restritas = new HashSet<(int, int)>();
        foreach (var e in motor.GetEdges())
        {
            if (!e.IsConstrained()) continue;
            var a = e.GetA();
            var b = e.GetB();
            if (a is null || b is null || a.IsSynthetic() || b.IsSynthetic()) continue;

            int ia = a.GetIndex(), ib = b.GetIndex();
            restritas.Add(ia < ib ? (ia, ib) : (ib, ia));
        }

        foreach (var bl in breaklines)
        {
            int s = bl.StartVertexId, t = bl.EndVertexId;
            if (!restritas.Contains(s < t ? (s, t) : (t, s)))
                throw new BreaklineConflictException(
                    $"A triangulação do MDT não preservou a linha de quebra ({s} → {t}) como aresta única. " +
                    "Verifique vértices coincidentes ou quase coincidentes ao longo dela.");
        }
    }

    private static Vertex ParaTinfour(TerrainVertex v, double cotaReferencia) =>
        new(v.X, v.Y, v.Z - cotaReferencia, v.Id);

    /// <summary>
    /// Espaçamento nominal médio da nuvem, √(área do retângulo envolvente / n), do qual o
    /// Tinfour deriva seus limiares numéricos. É limitado superiormente para que a tolerância
    /// de fusão do Tinfour (espaçamento × <see cref="RazaoFusaoTinfour"/>) nunca exceda a
    /// tolerância de coincidência do domínio: assim, todo par que o motor fundiria já foi
    /// rejeitado por <see cref="ValidarVerticesCoincidentes"/>.
    /// Medido na 0.99.0-rc1: a triangulação é exata com coordenadas UTM (~7·10⁶ m) para qualquer
    /// espaçamento testado; o valor afeta a fusão de vértices, não a correção do Delaunay.
    /// </summary>
    internal static double CalcularEspacamentoNominal(IEnumerable<TerrainVertex> vertices, double tolerancia)
    {
        double minX = double.MaxValue, maxX = double.MinValue, minY = double.MaxValue, maxY = double.MinValue;
        int n = 0;
        foreach (var v in vertices)
        {
            n++;
            if (v.X < minX) minX = v.X;
            if (v.X > maxX) maxX = v.X;
            if (v.Y < minY) minY = v.Y;
            if (v.Y > maxY) maxY = v.Y;
        }

        double largura = maxX - minX, altura = maxY - minY;
        double espacamento = largura > 0 && altura > 0
            ? Math.Sqrt(largura * altura / n)
            : Math.Max(largura, altura) / Math.Max(n - 1, 1); // nuvem colinear ou pontual

        double teto = tolerancia / RazaoFusaoTinfour;
        return espacamento > 0 ? Math.Min(espacamento, teto) : teto;
    }

    /// <summary>
    /// Rejeita pares de vértices de Ids distintos cuja distância planimétrica seja menor que a
    /// tolerância. Hash espacial com célula = tolerância: O(n).
    /// </summary>
    /// <exception cref="TopoGenteDomainException">Par de vértices coincidentes.</exception>
    private static void ValidarVerticesCoincidentes(IEnumerable<TerrainVertex> vertices, double tolerancia)
    {
        var celulas = new Dictionary<(long, long), List<TerrainVertex>>();
        double tol2 = tolerancia * tolerancia;

        foreach (var v in vertices)
        {
            long cx = (long)Math.Floor(v.X / tolerancia), cy = (long)Math.Floor(v.Y / tolerancia);

            for (long dx = -1; dx <= 1; dx++)
            {
                for (long dy = -1; dy <= 1; dy++)
                {
                    if (!celulas.TryGetValue((cx + dx, cy + dy), out var vizinhos)) continue;
                    foreach (var u in vizinhos)
                    {
                        double ex = u.X - v.X, ey = u.Y - v.Y;
                        double d2 = ex * ex + ey * ey;
                        if (d2 < tol2)
                            throw new TopoGenteDomainException(
                                $"Os vértices {u.Id} e {v.Id} estão a {Math.Sqrt(d2) * 1000.0:F3} mm um do outro, abaixo " +
                                $"da tolerância de coincidência ({tolerancia * 1000.0:F3} mm). Elimine o ponto duplicado " +
                                "ou adote apenas um deles para o MDT.");
                    }
                }
            }

            if (!celulas.TryGetValue((cx, cy), out var lista))
                celulas[(cx, cy)] = lista = [];
            lista.Add(v);
        }
    }

    /// <summary>
    /// Extrai a malha de domínio como snapshot materializado (arrays desconectados).
    /// Vértices retornados em ordem crescente de Id; triângulos referenciam vértices por Id.
    /// PRECONDIÇÃO: Deve ser invocado DENTRO do lock (_syncLock).
    /// </summary>
    private (TerrainVertex[] Vertices, TerrainTriangle[] Triangles) ExtractDomainMesh()
    {
        var vertices = _domainVertices.Values.OrderBy(v => v.Id).ToArray();
        if (_tinEngine is null) return (vertices, []);

        var domainTriangles = new List<TerrainTriangle>();

        foreach (var t in _tinEngine.GetTriangles())
        {
            if (t.IsGhost()) continue;

            var vA = t.GetVertexA();
            var vB = t.GetVertexB();
            var vC = t.GetVertexC();

            if (vA is null || vB is null || vC is null) continue;

            // Com CDT pura não há vértices sintéticos; o filtro permanece como defesa,
            // pois o índice de um sintético colidiria com um Id de campo.
            if (vA.IsSynthetic() || vB.IsSynthetic() || vC.IsSynthetic()) continue;

            if (!_domainVertices.TryGetValue(vA.GetIndex(), out var pA) ||
                !_domainVertices.TryGetValue(vB.GetIndex(), out var pB) ||
                !_domainVertices.TryGetValue(vC.GetIndex(), out var pC))
            {
                continue;
            }

            try
            {
                domainTriangles.Add(new TerrainTriangle(pA, pB, pC));
            }
            catch (DegenerateTriangleException)
            {
                // Triângulo de área plana nula: descartado.
            }
        }

        return (vertices, domainTriangles.ToArray());
    }

    /// <summary>
    /// Recalcula os extremos altimétricos após mutação do dicionário de vértices.
    /// PRECONDIÇÃO: Deve ser invocado DENTRO do lock (_syncLock).
    /// </summary>
    private void RecalcularExtremosAltimetricos()
    {
        _minZ = double.MaxValue;
        _maxZ = double.MinValue;

        foreach (var v in _domainVertices.Values)
        {
            if (v.Z < _minZ) _minZ = v.Z;
            if (v.Z > _maxZ) _maxZ = v.Z;
        }
    }

    /// <summary>
    /// Valida que o motor está pronto para operações.
    /// PRECONDIÇÃO: Deve ser invocado DENTRO do lock (_syncLock).
    /// </summary>
    private void AssertMeshReady()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_tinEngine is null)
            throw new TopoGenteDomainException(
                "Malha Delaunay inexistente. " +
                "Invoque GenerateBaseDelaunayMesh() antes de qualquer operação analítica.");
    }
}
