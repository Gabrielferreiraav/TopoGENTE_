namespace TopoGente.Core.Entities
{
    public class PontoCoordenada
    {
        public string Nome { get; set; } = string.Empty;

        // Coordenadas Locais ou UTM
        public double X { get; set; } // Leste (E)
        public double Y { get; set; } // Norte (N)
        public double Z { get; set; } // Cota/Elevação

        // Coordenadas Brutas para Auditoria (Não sofrem compensação do Bowditch)
        public double XBruto { get; set; }
        public double YBruto { get; set; }
        public double ZBruto { get; set; }

        // Útil para saber se é um ponto de poligonal (fixo) ou irradiado
        public bool EhPontoPoligonal { get; set; }

        // Propriedade para reter a semântica da caderneta de campo
        public string Descricao { get; set; } = string.Empty;

        public double AzimuteChegada { get; set; }

        /// <summary>
        /// Leitura da caderneta que gerou este ponto (irradiações). Serve para rastrear e conferir o ponto
        /// calculado pelo motor sem recalculá-lo; nula para vértices da poligonal e pontos conhecidos.
        /// </summary>
        public LeituraEstacaoTotal? LeituraOrigem { get; set; }

        /// <summary>
        /// Ordem deste ponto entre pontos DIFERENTES que receberam o mesmo nome na caderneta (2, 3, …);
        /// 0 quando o nome é único ou quando o ponto é o 1º com esse nome. Definida pelo classificador de nomes repetidos.
        /// </summary>
        public int OcorrenciaNomeRepetido { get; set; }

        /// <summary>
        /// D9: a cota deste ponto vem de uma ocupação cujo desnível foi excluído dos lances (provável erro de altura
        /// do instrumento ou do sinal). A posição não é afetada; a cota deve ser conferida antes do uso.
        /// </summary>
        public bool CotaSobSuspeita { get; set; }

        /// <summary>
        /// T8: poligonal de cuja estação o ponto foi irradiado ("PS-1", "PS-2"…). Null = irradiado de vértice da
        /// poligonal principal (ou ponto de poligonal).
        /// </summary>
        public string? PoligonalOrigem { get; set; }

        /// <summary>
        /// Visada de ré que orientou a irradiação (a estação é <see cref="LeituraEstacaoTotal.EstacaoOcupada"/> da
        /// <see cref="LeituraOrigem"/>). Null quando a irradiação não teve orientação por ré (sem desvio-padrão).
        /// </summary>
        public LeituraEstacaoTotal? LeituraReOrigem { get; set; }

        /// <summary>A orientação da irradiação foi o azimute de partida do levantamento (referência, sem erro).</summary>
        public bool OrientadaPelaPartida { get; set; }

        /// <summary>NBR 13133:2021, 5.6.7: desvios-padrão das coordenadas deste ponto (mm); null = não calculados.</summary>
        public Services.SigmaPonto? Precisao { get; set; }

        /// <summary>
        /// Nome mostrado no desenho e nas exportações: o nome da caderneta, com "(2)", "(3)"… quando é outro ponto
        /// com o mesmo nome. O nome original (<see cref="Nome"/>) nunca é alterado.
        /// </summary>
        public string NomeExibicao => OcorrenciaNomeRepetido >= 2 ? $"{Nome} ({OcorrenciaNomeRepetido})" : Nome;

        public string TipoDescricao
        {
            get
            {
                if (EhPontoPoligonal) return PoligonalOrigem != null ? $"Vértice da {PoligonalOrigem}" : "Poligonal (Vante)";
                string origem = PoligonalOrigem != null ? $" da {PoligonalOrigem}" : string.Empty;
                return CotaSobSuspeita ? $"Irradiação{origem} (cota sob suspeita)" : $"Irradiação{origem}";
            }
        }
        public override string ToString()
        {
            return $"{Nome}: X={X:F3}, Y={Y:F3}, Z={Z:F3}";
        }
    }
}