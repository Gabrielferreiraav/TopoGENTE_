using System.Collections.Generic;

namespace TopoGente.Core.Entities
{
    public sealed record CompensacaoPoligonalInputDTO
    {
        public MetadadosCenario Metadados { get; init; } = new();
        public ParametrosTolerancia Tolerancias { get; init; } = ParametrosTolerancia.Padrao;

        public PontoCoordenada PontoPartida { get; init; } = new();
        public PontoCoordenada PontoChegada { get; init; } = new(); 

        public double AzimuteInicial { get; init; }
        public double? AzimuteChegada { get; init; }

        public double AnguloFechamento { get; init; }
        public int NumeroEstacoesAngulares { get; init; }
        public bool? PossuiVisadaFechamentoExterna { get; init; }
        public IReadOnlyList<(double DistanciaHorizontal, double Desnivel)>? ReducoesReciprocas { get; init; }
        public List<LeituraEstacaoTotal> Leituras { get; init; } = new();
        public List<PontoCoordenada> PoligonalBruta { get; init; } = new();
    }
}
