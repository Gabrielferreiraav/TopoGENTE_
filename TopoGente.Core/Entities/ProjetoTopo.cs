using System;
using System.Collections.Generic;

namespace TopoGente.Core.Entities
{
    public class PreferenciasExibicaoDTO
    {
        public string UnidadeLinear { get; set; } = "Milimetros";
        public string UnidadeAngular { get; set; } = "Segundos";
    }

    public class ProjetoTopo
    {
        public string Versao { get; set; } = "2.0";
        public DateTime DataSalvamento { get; set; } = DateTime.Now;

        public double StartX { get; set; }
        public double StartY { get; set; }
        public double StartZ { get; set; }
        public double StartAzimute { get; set; }
        public List<Estacao> Estacoes { get; set; } = new List<Estacao>();

        public RelatorioQA? RelatorioQA { get; set; }

        public ParametrosTolerancia? Tolerancias { get; set; }

        /// <summary>Instrumento usado em campo (D12). Nulo = não informado: vale o nominal da classe da poligonal.</summary>
        public PerfilInstrumento? PerfilInstrumento { get; set; }

        /// <summary>D13: finalidade do levantamento (padrão: NBR 13133). Define o estado das PS sem fechamento angular (D2).</summary>
        public FinalidadeLevantamentoEnum Finalidade { get; set; } = FinalidadeLevantamentoEnum.LevantamentoNbr13133;

        /// <summary>T10: secundárias que o usuário mandou calcular (recalculadas a cada processamento, depois da PP).</summary>
        public List<string> SecundariasCalculadas { get; set; } = new List<string>();

        /// <summary>T10: aceites do RT das secundárias sem fechamento angular.</summary>
        public List<AceiteSecundariaDto> AceitesSecundarias { get; set; } = new List<AceiteSecundariaDto>();

        /// <summary>Decisões do usuário sobre as medições discordantes (confirmar ou manter), valem para esta caderneta.</summary>
        public List<DecisaoExclusaoDto> DecisoesExclusao { get; set; } = new List<DecisaoExclusaoDto>();

        /// <summary>Sequências poligonais configuradas na tela (a principal primeiro). Vazia em projetos antigos.</summary>
        public List<ConfiguracaoSequenciaDto> Sequencias { get; set; } = new List<ConfiguracaoSequenciaDto>();

        public PreferenciasExibicaoDTO? PreferenciasExibicao { get; set; }

        /// <summary>Metadados do cenário escolhido pelo usuário.</summary>
        public MetadadosCenario? Metadados { get; set; }
    }
}
