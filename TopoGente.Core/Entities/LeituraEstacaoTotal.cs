using TopoGente.Core.Interfaces;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

[assembly: InternalsVisibleTo("TopoGente.Infrastructure")]
[assembly: InternalsVisibleTo("TopoGENTE.Test")]

namespace TopoGente.Core.Entities
{
    public class LeituraEstacaoTotal : IGrafoElement
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();

        public string? SetupId { get; set; }
        public DateTime? TimeStamp { get; set; }

        public string EstacaoOcupada { get; init; } = string.Empty;
        public string PontoVisado { get; init; } = string.Empty;
        public double AnguloHorizontal { get; init; }
        public double AnguloVertical { get; init; }
        public double DistanciaInclinada { get; init; }

        public double AlturaInstrumento { get; init; }
        public double AlturaPrisma { get; init; }

        public string Observacao { get; init; } = string.Empty;
        // [JsonInclude]: setter interno; sem isso o projeto reaberto perde o papel da visada (ré, vante, irradiação).
        [JsonInclude]
        public TipoLeitura Tipo { get; internal set; } = TipoLeitura.Irradiacao;
        public bool EhLeituraDePoligonal => Tipo == TipoLeitura.Poligonal;
        [JsonInclude]
        public string? Purpose { get; internal set; }

        public int OrdemArquivo { get; init; }

        public void Accept(ITopografiaVisitor visitor)
        {
            visitor.VisitarLeitura(this);
        }
    }
}