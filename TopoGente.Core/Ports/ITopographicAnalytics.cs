using System.Collections.Generic;
using TopoGENTE.Domain.ValueObjects;

namespace TopoGENTE.Domain.Ports;

/// <summary>
/// Porta de domínio que dita as capacidades de processamento topográfico avançado e análise contínua do MDT.
/// </summary>
public interface ITopographicAnalytics
{
    /// <summary>
    /// Interpola a cota (Z) de um ponto pelo método dos vizinhos naturais de Sibson, respeitando
    /// as breaklines. Reproduz superfícies lineares e, nos vértices, devolve a cota medida.
    /// Sobre uma breakline ou sobre a borda do casco convexo, a cota é a da interpolação linear
    /// do triângulo (que coincide com a de Sibson nesses pontos).
    /// </summary>
    /// <param name="easting">Coordenada plana E (X), no mesmo sistema de projeção da malha.</param>
    /// <param name="northing">Coordenada plana N (Y), no mesmo sistema de projeção da malha.</param>
    /// <returns>A cota interpolada.</returns>
    /// <exception cref="TopoGENTE.Domain.Exceptions.TopoGenteDomainException">Ponto fora do casco convexo ou malha inexistente.</exception>
    double InterpolateExactElevationUsingSibson(double easting, double northing);

    /// <summary>
    /// Varre e extrai o mapa isohípsico (curvas de nível) fatiando matematicamente o relevo.
    /// </summary>
    /// <param name="stepInterval">Equidistância requerida entre as linhas de contorno (ex: 1.0 metro).</param>
    /// <param name="anchorElevation">Cota plana de amarração base para sincronização rítmica das quebras.</param>
    /// <returns>Coleção materializada de curvas de nível; curvas inteiramente internas ao domínio são fechadas
    /// (primeiro vértice igual ao último) e nenhuma atravessa uma breakline.</returns>
    IEnumerable<Isoline> ComputeContourMap(double stepInterval, double anchorElevation);
}
