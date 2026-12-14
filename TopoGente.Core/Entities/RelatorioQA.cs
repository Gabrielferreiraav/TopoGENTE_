using System;
using System.Collections.Generic;
using TopoGente.Core.Entities.Pericia;

namespace TopoGente.Core.Entities
{
    public class RelatorioQA
    {
        public DateTime GeradoEm { get; set; } = DateTime.Now;

        public double ToleranciaCheckDeltaXY { get; set; } = 0.01;
        public double ToleranciaCheckDeltaZ { get; set; } = 0.02;

        /// <summary>Critério do projeto usado para separar "mesmo ponto medido de novo" de "pontos diferentes com o mesmo nome" (m).</summary>
        public double LimiteNomeRepetidoMetros { get; set; } = ParametrosTolerancia.LimiteNomeRepetidoPadraoMetros;

        public List<EventoQACheck> Checks { get; set; } = new();

        /// <summary>
        /// Trilha pericial completa da auditoria topológica, lances geométricos e vetor de ajustamento.
        /// </summary>
        public MemorialRastreabilidadePericial? MemorialRastreabilidade { get; set; }

        /// <summary>Número de ângulos medidos (n) usado na tolerância angular.</summary>
        public int NumeroEstacoesAngulares { get; set; }

        /// <summary>Perímetro L (soma das distâncias horizontais) usado nas tolerâncias linear e altimétrica (m).</summary>
        public double PerimetroMetros { get; set; }

        public double ErroAngular { get; set; }
        public double ErroLinear { get; set; }
        public double ErroAltimetrico { get; set; }

        public ParametrosTolerancia ToleranciasAplicadas { get; set; } = ParametrosTolerancia.Padrao;

        public double ToleranciaAngularAdmissivel { get; set; }
        public double ToleranciaAngularSegundos { get; set; }
        public double ToleranciaLinearAdmissivel { get; set; }
        public double ToleranciaLinearAbsolutaMetros { get; set; }
        public double ToleranciaLinearRelativaMetros { get; set; }
        public double PrecisaoLinearObtidaDenominador { get; set; }
        public double ToleranciaAltimetricaAdmissivel { get; set; }

        public bool AngularConforme { get; set; } = true;
        public bool AprovadoRelativo { get; set; } = true;
        public bool AprovadoAbsoluto { get; set; } = true;
        public bool AprovadoLinearGeral { get; set; } = true;

        /// <summary>Alias para AprovadoLinearGeral para compatibilidade com código existente.</summary>
        public bool LinearConforme
        {
            get => AprovadoLinearGeral;
            set => AprovadoLinearGeral = value;
        }

        public ModoAvaliacaoLinearEnum ModoAvaliacaoLinearUtilizado { get; set; } = ModoAvaliacaoLinearEnum.AmbosRigorosoNBR;
        public bool AltimetricoConforme { get; set; } = true;

        public EdicaoNorma13133Enum EdicaoNorma => ToleranciasAplicadas?.EdicaoNorma ?? EdicaoNorma13133Enum.Nbr13133_2021;
        public string NomeNormaAplicada => ToleranciasAplicadas?.ObterStrategy().NomeExibicao ?? "NBR 13.133:2021";
        public string FormulaAngularDescritiva => ToleranciasAplicadas?.ObterStrategy().ObterFormulaAngularFormatada(1, ToleranciasAplicadas) ?? string.Empty;
        public string FormulaLinearDescritiva => ToleranciasAplicadas?.ObterStrategy().ObterFormulaLinearFormatada(1000.0, ToleranciasAplicadas) ?? string.Empty;
        public string FormulaAltimetricaDescritiva => ToleranciasAplicadas?.ObterStrategy().ObterFormulaAltimetricaFormatada(1000.0, ToleranciasAplicadas) ?? string.Empty;

        public bool TodosChecksConformes =>
            (Checks == null || Checks.TrueForAll(c => !c.ExcedeuDeltaXY && !c.ExcedeuDeltaZ)) &&
            AngularConforme &&
            AprovadoLinearGeral &&
            AltimetricoConforme;
    }

    /// <summary>O que foi conferido. Cada tipo compara grandezas diferentes, então o laudo os apresenta de forma diferente.</summary>
    public enum TipoConferenciaQa
    {
        /// <summary>Ponto de coordenada conhecida visado como controle (purpose "check"): compara posição e cota.</summary>
        PontoControle,

        /// <summary>
        /// Conferência da ré na estação de partida: compara a DISTÂNCIA horizontal medida até a ré com a distância
        /// calculada pelas coordenadas conhecidas, e a cota da ré obtida pela visada com a conhecida.
        /// </summary>
        ConferenciaRe,

        /// <summary>
        /// Mesmo ponto medido de novo (nome repetido a até o limite do projeto): compara as duas posições e cotas
        /// com as tolerâncias de conferência. Só a 1ª visada entra no MDT.
        /// </summary>
        DuplaVisada,

        /// <summary>
        /// Pontos diferentes com o mesmo nome (acima do limite do projeto): os dois entram no MDT; não é falha de
        /// conferência, é um nome a corrigir na caderneta.
        /// </summary>
        NomeRepetidoPontosDiferentes,

        /// <summary>Pontos de nomes diferentes a menos de 1 cm: possivelmente o mesmo ponto medido com dois nomes.</summary>
        PontosNoMesmoLugar
    }

    public class EventoQACheck
    {
        public TipoConferenciaQa Tipo { get; set; } = TipoConferenciaQa.PontoControle;

        /// <summary>Conferência da ré: distância horizontal medida até a ré (m).</summary>
        public double? DistanciaMedidaMetros { get; set; }

        /// <summary>Conferência da ré: distância horizontal entre as coordenadas conhecidas da estação e da ré (m).</summary>
        public double? DistanciaCalculadaMetros { get; set; }

        /// <summary>Nome repetido: estação da 1ª visada. Pontos no mesmo lugar: nome do outro ponto.</summary>
        public string? PontoRelacionado { get; set; }

        /// <summary>Nome mostrado no desenho para o 2º ponto de nome repetido (ex.: "74 (2)").</summary>
        public string? NomeExibicao { get; set; }

        /// <summary>Linha da caderneta da visada conferida (2ª visada, nos nomes repetidos); 0 se desconhecida.</summary>
        public int LinhaCaderneta { get; set; }

        /// <summary>Linha da caderneta da 1ª visada (nomes repetidos) ou do outro ponto (pontos no mesmo lugar); 0 se desconhecida.</summary>
        public int LinhaCadernetaRelacionada { get; set; }

        /// <summary>Ponto de controle sem coordenada conhecida: a conferência não pôde ser feita.</summary>
        public bool SemCoordenadaConhecida { get; set; }

        // Chave lógica (setupID + targetPoint + timeStamp (se existir))
        public string SetupId { get; set; } = string.Empty;
        public string TargetPoint { get; set; } = string.Empty;
        public DateTime? TimeStamp { get; set; }

        public string EstacaoOcupada { get; set; } = string.Empty;

        public double? DeltaXY { get; set; }
        public double? DeltaZ { get; set; }

        public bool ExcedeuDeltaXY { get; set; }
        public bool ExcedeuDeltaZ { get; set; }

        public string Mensagem { get; set; } = string.Empty;
    }
}
