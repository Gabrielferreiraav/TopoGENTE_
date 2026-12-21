using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json.Serialization;
using TopoGente.Core.Interfaces;

namespace TopoGente.Core.Entities
{
    public class Estacao : IGrafoElement
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string Nome { get; set; } = string.Empty;
        public int NumeroSessao { get; set; } = 1;
        public string IdentificadorSessao => $"{Nome} (Sessão {NumeroSessao})";

        public double AlturaInstrumento { get; set; }

        public void Accept(ITopografiaVisitor visitor)
        {
            visitor.VisitarEstacao(this);

            foreach (var leitura in _leituras
                .Select((leitura, indice) => (leitura, indice))
                .OrderBy(item => item.leitura.OrdemArquivo)
                .ThenBy(item => item.indice)
                .Select(item => item.leitura))
            {
                leitura.Accept(visitor);
            }
        }

        public PontoCoordenada? CoordenadaConhecida { get; set; } = null;
        
        private readonly List<LeituraEstacaoTotal> _leituras = new();

        [JsonIgnore]
        public IReadOnlyCollection<LeituraEstacaoTotal> Leituras => _leituras.AsReadOnly();

        /// <summary>
        /// Só para o arquivo de projeto: <see cref="Leituras"/> é somente leitura e o JSON a gravava, mas não a lia de
        /// volta — o projeto reaberto vinha sem caderneta. Mesmo nome no arquivo, então projetos antigos também abrem.
        /// </summary>
        [JsonInclude]
        [JsonPropertyName("Leituras")]
        private List<LeituraEstacaoTotal> LeiturasDoArquivo
        {
            get => _leituras;
            set
            {
                _leituras.Clear();
                if (value != null) _leituras.AddRange(value);
            }
        }

        public void AdicionarVisada(LeituraEstacaoTotal leitura)
        {
            _leituras.Add(leitura);
        }

        public void RemoverVisada(LeituraEstacaoTotal leitura)
        {
            _leituras.Remove(leitura);
        }

        public void SubstituirLeitura(string leituraIdAntiga, string novoPontoVisado, double novoAngH, double novoAngV, double novaDistI, double novaAltPrisma, string novaObservacao)
        {
            int indiceExistente = _leituras.FindIndex(l => l.Id == leituraIdAntiga);
            if (indiceExistente < 0) return;

            var leituraExistente = _leituras[indiceExistente];

            var novaLeitura = new LeituraEstacaoTotal
            {
                Id = Guid.NewGuid().ToString(),
                SetupId = leituraExistente.SetupId,
                TimeStamp = leituraExistente.TimeStamp,
                EstacaoOcupada = leituraExistente.EstacaoOcupada,
                AlturaInstrumento = leituraExistente.AlturaInstrumento,
                OrdemArquivo = leituraExistente.OrdemArquivo,
                Tipo = leituraExistente.Tipo,
                Purpose = leituraExistente.Purpose,
                PontoVisado = novoPontoVisado,
                AnguloHorizontal = novoAngH,
                AnguloVertical = novoAngV,
                DistanciaInclinada = novaDistI,
                AlturaPrisma = novaAltPrisma,
                Observacao = novaObservacao ?? string.Empty
            };

            _leituras[indiceExistente] = novaLeitura;
        }

        private readonly List<PontoCoordenada> _pontosCalculados = new();
        public IReadOnlyCollection<PontoCoordenada> PontosCalculados => _pontosCalculados.AsReadOnly();

        public void AdicionarPontoCalculado(PontoCoordenada ponto)
        {
            if (ponto != null) _pontosCalculados.Add(ponto);
        }

        public override string ToString()
        {
            return $"{Nome} (HI: {AlturaInstrumento} m, Leituras: {Leituras.Count})";
        }
    }
}
