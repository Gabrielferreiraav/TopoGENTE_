using System.Collections.Generic;
using TopoGente.Core.Entities.Pericia;

namespace TopoGente.Core.Entities
{
    public sealed class ResultadoCompensacaoDTO
    {
        public double ErroAngular { get; init; }
        public int NumeroEstacoesAngulares { get; init; }
        public double ErroX { get; init; }
        public double ErroY { get; init; }
        public double ErroLinearTotal { get; init; }
        public double PrecisaoRelativa { get; init; }
        public double ErroAltimetrico { get; init; }
        public bool AprovadoNorma { get; init; }
        public string AlertaReprovacao { get; init; } = string.Empty;
        public List<PontoCoordenada> PoligonalCompensada { get; init; } = new();
        /// <summary>
        /// Laudo de discrepância produzido pela <see cref="Strategies.VerificacaoLinhaBaseStrategy"/>.
        /// Null para as demais estratégias (Bowditch / Enquadrada).
        /// </summary>
        public LaudoDiscrepanciaLinhaBase? LaudoLinhaBase { get; init; }

        /// <summary>
        /// Trilha pericial detalhada de lances e rateio proporcional gerada pela estratégia de cálculo.
        /// </summary>
        public MemorialRastreabilidadePericial? Memorial { get; set; }
    }
}
