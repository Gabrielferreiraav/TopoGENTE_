using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using TopoGente.Core.Entities.Pericia;

namespace TopoGente.Core.Entities
{
    /// <summary>
    /// Classe para armazenar metadados do cenário, os dados iniciais necessários para o processamento de uma poligonal.
    /// </summary>
    public class MetadadosCenario
    {
        public TipoCenarioPoligonal TipoCenario { get; set; }

        // Estacao de Partida 
        public double PartidaX { get; set; }
        public double PartidaY { get; set; }
        public double PartidaZ { get; set; }

        /// <summary>True = orientação definida por coordenada de Ré; False = por azimute direto.</summary>
        public bool UsarCoordenadaRe { get; set; }

        /// <summary>
        /// Azimute de partida em graus decimais, utilizado se UsarCoordenadaRe for false.
        /// Nulo = não informado: o cálculo é recusado (D8). Zero é um valor informado (sistema local).
        /// </summary>
        public double? AzimutePartida { get; set; }

        /// <summary>Decisões do usuário sobre as exclusões propostas de medições redundantes (D9).</summary>
        public List<Services.DecisaoExclusaoMedicao> DecisoesExclusao { get; set; } = new();

        /// <summary>Instrumento usado em campo (D12). Nulo = não informado: vale o nominal da classe da poligonal.</summary>
        public PerfilInstrumento? PerfilInstrumento { get; set; }

        /// <summary>Perfil efetivo: o informado ou, sem ele, o nominal da classe das tolerâncias.</summary>
        public PerfilInstrumento PerfilInstrumentoEfetivo => PerfilInstrumento ?? PerfilInstrumento.NominalPara(Tolerancias);

        /// <summary>O <see cref="AzimutePartida"/> veio do comando AZ da caderneta (e não foi digitado).</summary>
        public bool AzimutePartidaDaCaderneta { get; set; }

        /// <summary>Linha do comando AZ na caderneta, quando <see cref="AzimutePartidaDaCaderneta"/>.</summary>
        public int? LinhaAzimuteCaderneta { get; set; }

        /// <summary>Distância mínima entre partida e ré para que a ré defina uma direção (m).</summary>
        private const double DistanciaMinimaReMetros = 1e-3;

        /// <summary>De onde vem a orientação da partida com os dados atuais.</summary>
        public OrigemOrientacaoEnum OrigemOrientacao => UsarCoordenadaRe
            ? OrigemOrientacaoEnum.CoordenadaRe
            : AzimutePartida is null
                ? OrigemOrientacaoEnum.NaoInformada
                : AzimutePartidaDaCaderneta ? OrigemOrientacaoEnum.AzimuteCaderneta : OrigemOrientacaoEnum.AzimuteInformado;

        /// <summary>Resolve a orientação a partir da partida destes metadados.</summary>
        public OrientacaoPartida ResolverOrientacaoPartida() => ResolverOrientacaoPartida(PartidaX, PartidaY);

        /// <summary>
        /// Resolve o azimute partida → ré a partir de um ponto de partida (o da PP ou o vértice de ancoragem de uma PS).
        /// Regra única do motor (D8): sem coordenada da ré válida e sem azimute informado, o cálculo é recusado;
        /// a leitura do limbo na ré nunca é tomada como azimute.
        /// </summary>
        /// <exception cref="DadosInsuficientesException">Orientação ausente ou ré coincidente com a partida.</exception>
        public OrientacaoPartida ResolverOrientacaoPartida(double partidaX, double partidaY)
        {
            if (UsarCoordenadaRe)
            {
                if (Math.Sqrt(Math.Pow(ReX - partidaX, 2) + Math.Pow(ReY - partidaY, 2)) < DistanciaMinimaReMetros)
                {
                    throw new DadosInsuficientesException(
                        $"Orientação da partida inválida: a coordenada da ré{FormatarNomeRe()} não foi informada ou coincide com a partida, " +
                        "então não define uma direção. Informe a coordenada da ré ou o azimute de partida.");
                }

                double az = Utilities.GeometriaTopograficaHelper.CalcularAzimutePorCoordenadas(partidaX, partidaY, ReX, ReY);
                return new OrientacaoPartida(OrigemOrientacaoEnum.CoordenadaRe, az, NomeRe, null);
            }

            if (AzimutePartida is not double azimute)
            {
                throw new DadosInsuficientesException(
                    "Orientação da partida não informada: a caderneta não tem o azimute (AZ) nem a coordenada da ré" +
                    $"{FormatarNomeRe()}. Informe o azimute de partida ou a coordenada da ré. Para sistema local, digite o azimute (até 0°) explicitamente.");
            }

            double normalizado = ((azimute % 360.0) + 360.0) % 360.0;
            return AzimutePartidaDaCaderneta
                ? new OrientacaoPartida(OrigemOrientacaoEnum.AzimuteCaderneta, normalizado, NomeRe, LinhaAzimuteCaderneta)
                : new OrientacaoPartida(OrigemOrientacaoEnum.AzimuteInformado, normalizado, NomeRe, null);
        }

        private string FormatarNomeRe() => string.IsNullOrWhiteSpace(NomeRe) ? string.Empty : $" '{NomeRe}'";

        /// <summary>
        /// Azimute de Chegada em graus decimais. 
        /// Azimute conhecido do último ponto estacionado para uma referência final,
        /// usado para cálculo do erro angular de fechamento.
        /// </summary>
        public double? AzimuteChegada { get; set; }

        public double ReX { get; set; }
        public double ReY { get; set; }
        public double ReZ { get; set; }

        // Coordenada de Chegada, necessária para poligonais enquadradas
        public double? ChegadaX { get; set; }
        public double? ChegadaY { get; set; }
        public double? ChegadaZ { get; set; }

        public string? NomeRe { get; set; }
        public string? NomeChegada { get; set; }
        public string? NomeReReferencia { get; set; }

        public List<string> SequenciaEstacoesSelecionadas { get; set; } = new();

        /// <summary>
        /// T5: lances de outras poligonais detectadas na caderneta (ex.: PS-2 M01 → B00) que não entram neste cálculo,
        /// como "DE>PARA". Uma vante entre eles não é ruptura do caminhamento: vira irradiação provisória do vértice.
        /// </summary>
        public List<string> LancesForaDoCalculo { get; set; } = new();

        /// <summary>
        /// Nome da estação de partida resolvido a partir da sequência selecionada.
        /// </summary>
        public string? NomePartida => SequenciaEstacoesSelecionadas?.FirstOrDefault();

        public ParametrosTolerancia Tolerancias { get; set; } = ParametrosTolerancia.Padrao;

        /// <summary>
        /// Registros e linhas sentinela descartadas pelo motor durante o parsing da caderneta de campo.
        /// </summary>
        public IReadOnlyList<RegistroSentinelaDescartadaDto> SentinelasDescartadas { get; set; } = Array.Empty<RegistroSentinelaDescartadaDto>();
    }
}
