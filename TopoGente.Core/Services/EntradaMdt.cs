using System;
using System.Collections.Generic;
using TopoGente.Core.Entities;
using TopoGENTE.Domain.ValueObjects;

namespace TopoGente.Core.Services
{
    /// <summary>
    /// Regra única do que alimenta o MDT a partir do resultado do motor (antes montada na ViewModel):
    /// <list type="number">
    /// <item>só há MDT de poligonal compensada: coordenadas sem correção não viram superfície;</item>
    /// <item>pontos medidos duas vezes (nome repetido até o limite do projeto) entram só pela 1ª medida;</item>
    /// <item>a reocupação de uma estação (mesmo nome, mesma posição e cota) entra uma vez só.</item>
    /// </list>
    /// O Id de cada vértice é o índice do ponto em <see cref="ResultadoLevantamento.TodosOsPontos"/>.
    /// </summary>
    public sealed record EntradaMdt(
        TerrainVertex[] Vertices,
        ClassificacaoNomesRepetidos NomesRepetidos,
        int MedidosDuasVezesForaDoMdt,
        int CoincidentesForaDoMdt,
        string? MotivoRecusa)
    {
        /// <summary>Tolerância planimétrica e altimétrica de coincidência dos vértices do MDT (m).</summary>
        public const double ToleranciaCoincidenciaMetros = 0.001;

        public bool Permitida => MotivoRecusa is null;

        /// <summary>
        /// Monta a entrada do MDT. A classificação dos nomes repetidos é sempre feita e aplicada aos pontos
        /// (numeração "(2)" do desenho), mesmo quando o MDT é recusado.
        /// </summary>
        public static EntradaMdt Montar(ResultadoLevantamento resultado, double limiteNomeRepetidoMetros,
            double toleranciaCoincidenciaMetros = ToleranciaCoincidenciaMetros)
        {
            ArgumentNullException.ThrowIfNull(resultado);
            var classificacao = ClassificadorNomesRepetidos.ClassificarEAplicar(resultado.Irradiacoes, limiteNomeRepetidoMetros);

            string? recusa = !resultado.AprovadoNorma || resultado.EhEsboco
                ? "poligonal não compensada: coordenadas sem correção não geram MDT."
                : resultado.TodosOsPontos.Count == 0
                    ? "não há pontos calculados."
                    : null;
            if (recusa != null)
                return new EntradaMdt(Array.Empty<TerrainVertex>(), classificacao, 0, 0, recusa);

            var (vertices, descartados) = SelecaoVerticesMdt.Selecionar(
                resultado.TodosOsPontos, toleranciaCoincidenciaMetros, classificacao.MedidosDeNovo);

            int medidosFora = classificacao.QuantidadeMedidosDeNovo;
            return new EntradaMdt(vertices, classificacao, medidosFora, Math.Max(0, descartados.Count - medidosFora), null);
        }
    }
}
