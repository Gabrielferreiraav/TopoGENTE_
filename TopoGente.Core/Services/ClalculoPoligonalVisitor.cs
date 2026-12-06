using System.Collections.Generic;
using TopoGente.Core.Entities;
using TopoGente.Core.Interfaces;
using TopoGente.Core.Utilities;

namespace TopoGente.Core.Services
{
    public class CalculoPoligonalVisitor : ITopografiaVisitor
    {
        private PontoCoordenada _estacaoAtual;
        private Estacao? _estacaoVisitada;
        private string? _nomeEstacaoAnterior;
        private double _hiEstacaoAnterior;
        private int _sessaoEstacaoAnterior;
        private string? _setupIdVigente;
        private double _azimuteAtual;
        private double _hzReAtual;

        public List<PontoCoordenada> PontosCalculados { get; private set; } = new();

        public CalculoPoligonalVisitor(PontoCoordenada pontoPartida, double azimuteInicial)
        {
            _estacaoAtual = pontoPartida;
            _azimuteAtual = azimuteInicial;

            pontoPartida.AzimuteChegada = azimuteInicial;
            PontosCalculados.Add(pontoPartida);
        }

        public void VisitarEstacao(Estacao estacao)
        {
            bool mesmoBlocoConsecutivo = _nomeEstacaoAnterior != null &&
                string.Equals(_nomeEstacaoAnterior, estacao.Nome, StringComparison.OrdinalIgnoreCase) &&
                Math.Abs(_hiEstacaoAnterior - estacao.AlturaInstrumento) <= 1e-6 &&
                _sessaoEstacaoAnterior == estacao.NumeroSessao;

            _estacaoVisitada = estacao;
            _nomeEstacaoAnterior = estacao.Nome;
            _hiEstacaoAnterior = estacao.AlturaInstrumento;
            _sessaoEstacaoAnterior = estacao.NumeroSessao;

            if (!mesmoBlocoConsecutivo)
            {
                _hzReAtual = 0.0;
                _setupIdVigente = null;
            }
        }

        public void VisitarLeitura(LeituraEstacaoTotal leitura)
        {
            if (!string.IsNullOrWhiteSpace(leitura.SetupId))
            {
                if (!string.IsNullOrWhiteSpace(_setupIdVigente) &&
                    !string.Equals(_setupIdVigente, leitura.SetupId, StringComparison.Ordinal))
                {
                    _hzReAtual = 0.0;
                }

                _setupIdVigente = leitura.SetupId;
            }

            if (leitura.Tipo == TipoLeitura.Re ||
                leitura.Tipo == TipoLeitura.ReLocal ||
                string.Equals(leitura.Purpose, "re", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(leitura.Purpose, "ré", StringComparison.OrdinalIgnoreCase))
            {
                _hzReAtual = leitura.AnguloHorizontal;
                return;
            }

            if (leitura.Tipo == TipoLeitura.Poligonal)
            {
                double dh = GeometriaTopograficaHelper.CalcularDistanciaHorizontal(leitura.DistanciaInclinada, leitura.AnguloVertical);
                double dn = GeometriaTopograficaHelper.CalcularDesnivel(leitura.DistanciaInclinada, leitura.AnguloVertical, leitura.AlturaInstrumento, leitura.AlturaPrisma);
                double anguloLiquido = GeometriaTopograficaHelper.Normalizar360(leitura.AnguloHorizontal - _hzReAtual);

                _azimuteAtual = GeometriaTopograficaHelper.Normalizar360(_azimuteAtual + anguloLiquido);

                var (deltaX, deltaY) = GeometriaTopograficaHelper.CalcularProjecao(dh, _azimuteAtual);

                var novoPonto = new PontoCoordenada
                {
                    Nome = leitura.PontoVisado,
                    X = _estacaoAtual.X + deltaX,
                    Y = _estacaoAtual.Y + deltaY,
                    Z = _estacaoAtual.Z + dn,
                    AzimuteChegada = _azimuteAtual,
                    EhPontoPoligonal = true
                };

                PontosCalculados.Add(novoPonto);
                _estacaoVisitada?.AdicionarPontoCalculado(novoPonto);

                _estacaoAtual = novoPonto;
                _azimuteAtual = GeometriaTopograficaHelper.Normalizar360(_azimuteAtual + 180.0);
            }
        }
    }
}
