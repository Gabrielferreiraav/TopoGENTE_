using System.Collections.Generic;
using System.Linq;
using TopoGente.Core.Entities.Pericia;

namespace TopoGente.Core.Entities
{
    public sealed class ResultadoLevantamento
    {
        public IReadOnlyList<PontoCoordenada> PoligonalBruta { get; init; } = System.Array.Empty<PontoCoordenada>();
        public IReadOnlyList<PontoCoordenada> Poligonal { get; init; } = System.Array.Empty<PontoCoordenada>();
        private IReadOnlyList<PontoCoordenada> _irradiacoes = System.Array.Empty<PontoCoordenada>();
        private IReadOnlyList<PontoCoordenada>? _irradiacoesDaPrincipal;

        /// <summary>
        /// Irradiações do levantamento. Depois de <see cref="AplicarSecundarias"/>, inclui os vértices e as irradiações
        /// das PS que servem de apoio, no lugar dos vértices provisórios irradiados da PP (T10).
        /// </summary>
        public IReadOnlyList<PontoCoordenada> Irradiacoes { get => _irradiacoes; init => _irradiacoes = value; }

        /// <summary>Irradiações só da PP, como saíram do processamento (antes das PS).</summary>
        public IReadOnlyList<PontoCoordenada> IrradiacoesDaPrincipal => _irradiacoesDaPrincipal ?? _irradiacoes;

        /// <summary>PS cujos pontos entraram no levantamento (T10).</summary>
        public IReadOnlyList<string> SecundariasAplicadas { get; private set; } = System.Array.Empty<string>();

        /// <summary>Desvios-padrão dos vértices da principal e das secundárias (NBR 13133:2021, 5.6.7); null se não calculados.</summary>
        public Services.ResultadoPrecisaoRede? PrecisaoRede { get; set; }

        /// <summary>Resumo dos desvios-padrão das irradiações (o σ de cada ponto fica no próprio ponto); null se não calculados.</summary>
        public Services.ResultadoPrecisaoIrradiacoes? PrecisaoIrradiacoes { get; set; }

        /// <summary>
        /// T10: junta os vértices compensados e as irradiações das PS. Um ponto da PP com o nome de um vértice da PS
        /// (A00, B00 irradiados como provisórios) sai: vale o vértice compensado. Pode ser chamado de novo; parte
        /// sempre das irradiações da PP.
        /// </summary>
        public void AplicarSecundarias(IReadOnlyList<PontoCoordenada> vertices, IReadOnlyList<PontoCoordenada> irradiacoes)
        {
            _irradiacoesDaPrincipal ??= _irradiacoes;
            var nomesVertices = new HashSet<string>(vertices.Select(v => v.Nome), System.StringComparer.OrdinalIgnoreCase);
            var lista = _irradiacoesDaPrincipal.Where(p => !nomesVertices.Contains(p.Nome)).ToList();
            lista.AddRange(vertices);
            lista.AddRange(irradiacoes);
            _irradiacoes = lista;
            SecundariasAplicadas = vertices.Select(v => v.PoligonalOrigem).Concat(irradiacoes.Select(i => i.PoligonalOrigem))
                .Where(n => n != null).Select(n => n!).Distinct(System.StringComparer.OrdinalIgnoreCase).ToList();
            _todosOsPontos = null;
        }

        /// <summary>Orientação (azimute de partida e sua origem) usada no cálculo da poligonal principal.</summary>
        public OrientacaoPartida? OrientacaoPartida { get; init; }

        /// <summary>Ângulos da poligonal principal medidos em mais de uma série e o valor adotado (D7/D9, 5.2.11).</summary>
        public IReadOnlyList<Services.AnguloCombinadoDto> AngulosCombinados { get; init; } = System.Array.Empty<Services.AnguloCombinadoDto>();

        /// <summary>Lances da poligonal principal medidos mais de uma vez: valores, adotado e exclusões (D9).</summary>
        public IReadOnlyList<Services.LanceRedundanteDto> LancesRedundantes { get; init; } = System.Array.Empty<Services.LanceRedundanteDto>();

        /// <summary>Há exclusão de medição proposta e ainda não confirmada pelo usuário: a poligonal não é aprovada (D9).</summary>
        /// <summary>T6: assinatura das coordenadas compensadas da principal (<see cref="CalculoRedePoligonal.AssinaturaDe"/>).</summary>
        public string? VersaoPrincipal { get; set; }

        public bool PossuiExclusaoPendente => LancesRedundantes.Any(l => l.PossuiPendencia);

        private IReadOnlyList<PontoCoordenada>? _todosOsPontos;

        /// <summary>
        /// Coleção contígua de todos os pontos (Poligonal + Irradiações),
        /// indexada e pré-materializada para permitir consultas O(1) com zero alocações na heap.
        /// </summary>
        public IReadOnlyList<PontoCoordenada> TodosOsPontos
        {
            get
            {
                if (_todosOsPontos == null)
                {
                    int total = (Poligonal?.Count ?? 0) + (Irradiacoes?.Count ?? 0);
                    if (total == 0) return System.Array.Empty<PontoCoordenada>();

                    var lista = new List<PontoCoordenada>(total);
                    if (Poligonal != null) lista.AddRange(Poligonal);
                    if (Irradiacoes != null) lista.AddRange(Irradiacoes);
                    _todosOsPontos = lista;
                }
                return _todosOsPontos;
            }
            init => _todosOsPontos = value;
        }

        public bool PoligonalFechada { get; set; }
        public double Perimetro { get; set; }
        public double ErroLinear { get; set; }
        public double Precisao { get; set; }

        public double ErroFechamentoX { get; set; }
        public double ErroFechamentoY { get; set; }
        public double ErroFechamentoZ { get; set; }

        public double ErroFechamentoLinearXY { get; set; }
        public double PrecisaoBruta { get; set; }
        public double ErroAngular { get; set; }
        public int NumeroEstacoesAngulares { get; set; }

        public TipoCenarioPoligonal TipoCenario { get; set; }

        public bool AprovadoNorma { get; set; } = true;

        public ParametrosTolerancia? Tolerancias { get; init; } = ParametrosTolerancia.Padrao;

        public bool EhEsboco { get; set; }

        public IReadOnlyList<string> Alertas { get; init; } = System.Array.Empty<string>();

        /// <summary>
        /// Avisos que não reprovam o levantamento (condições de execução da norma). Também estão em <see cref="Alertas"/>;
        /// separados para que o relatório não repita a mensagem de reprovação, que já é o resultado.
        /// </summary>
        public IReadOnlyList<string> AvisosNaoBloqueantes { get; init; } = System.Array.Empty<string>();

        /// <summary>
        /// Laudo de discrepância da verificação de linha de base.
        /// Preenchido quando o cenário for <see cref="TipoCenarioPoligonal.VerificacaoLinhaBase"/>
        /// ou mediante execução do comando de verificação de linha de base.
        /// </summary>
        public LaudoDiscrepanciaLinhaBase? LaudoLinhaBase { get; init; }

        /// <summary>
        /// Trilha pericial completa de auditoria topológica, lances geométricos e rateio do levantamento.
        /// </summary>
        public MemorialRastreabilidadePericial? Memorial { get; init; }
    }
}