using System;
using System.Collections.Generic;
using System.Linq;
using TopoGente.Core.Entities;
using TopoGente.Core.Interfaces;
using TopoGente.Core.Utilities;

namespace TopoGente.Core.Services
{
    public class CalculoIrradiacaoVisitor : ITopografiaVisitor
    {
        // Estado local acumulado durante o percurso da estrutura 
        private PontoCoordenada? _estacaoAtual;
        private Estacao? _estacaoBase;
        private string? _nomeEstacaoAnterior;
        private double _hiEstacaoAnterior;
        private int _sessaoEstacaoAnterior;
        private string? _setupIdVigente;
        private double? _azimuteReVigente;
        private double? _anguloHorizontalReVigente;
        private LeituraEstacaoTotal? _leituraReVigente;
        private bool _orientacaoPelaPartida;
        private readonly double _azimuteInicial;

        private readonly Dictionary<string, PontoCoordenada> _pontosCompensados;
        private readonly Dictionary<string, PontoCoordenada> _pontosConhecidos;
        private readonly string? _nomeEstacaoPartida;

        public List<PontoCoordenada> IrradiacoesCalculadas { get; private set; } = new();

        public CalculoIrradiacaoVisitor(
            List<PontoCoordenada> poligonalCompensada,
            Dictionary<string, PontoCoordenada>? pontosConhecidos,
            double azimuteInicial)
        {
            _pontosCompensados = poligonalCompensada.GroupBy(p => p.Nome, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            _pontosConhecidos = pontosConhecidos ?? new Dictionary<string, PontoCoordenada>(StringComparer.OrdinalIgnoreCase);
            _nomeEstacaoPartida = poligonalCompensada.Count > 0 ? poligonalCompensada[0].Nome : null;
            _azimuteInicial = azimuteInicial;
        }

        public void VisitarEstacao(Estacao estacao)
        {
            bool mesmoBlocoConsecutivo = _nomeEstacaoAnterior != null &&
                string.Equals(_nomeEstacaoAnterior, estacao.Nome, StringComparison.OrdinalIgnoreCase) &&
                Math.Abs(_hiEstacaoAnterior - estacao.AlturaInstrumento) <= 1e-6 &&
                _sessaoEstacaoAnterior == estacao.NumeroSessao;

            _estacaoBase = estacao;
            _nomeEstacaoAnterior = estacao.Nome;
            _hiEstacaoAnterior = estacao.AlturaInstrumento;
            _sessaoEstacaoAnterior = estacao.NumeroSessao;

            if (_pontosCompensados.TryGetValue(estacao.Nome, out var pontoCalculado))
                _estacaoAtual = pontoCalculado;
            else
                _estacaoAtual = null;

            if (!mesmoBlocoConsecutivo)
            {
                _azimuteReVigente = null;
                _anguloHorizontalReVigente = null;
                _leituraReVigente = null;
                _orientacaoPelaPartida = false;
                _setupIdVigente = null;
            }
        }

        public void VisitarLeitura(LeituraEstacaoTotal leitura)
        {
            if (_estacaoAtual == null) return;

            if (!string.IsNullOrWhiteSpace(leitura.SetupId))
            {
                if (!string.IsNullOrWhiteSpace(_setupIdVigente) &&
                    !string.Equals(_setupIdVigente, leitura.SetupId, StringComparison.Ordinal))
                {
                    _azimuteReVigente = null;
                    _anguloHorizontalReVigente = null;
                    _leituraReVigente = null;
                    _orientacaoPelaPartida = false;
                }

                _setupIdVigente = leitura.SetupId;
            }

            if (leitura.Tipo == TipoLeitura.Re || leitura.Tipo == TipoLeitura.ReLocal)
            {
                DefinirOrientacaoDeRe(leitura);
            }
            else if (leitura.Tipo == TipoLeitura.Irradiacao)
            {
                CalcularIrradiacao(leitura);
            }
        }

        private void DefinirOrientacaoDeRe(LeituraEstacaoTotal leitura)
        {
            PontoCoordenada? pontoRe = null;

            // Ré externa da estação de partida: a poligonal foi orientada por _azimuteInicial (informado pelo
            // usuário ou calculado pela coordenada da ré, conforme o modo). As irradiações da partida usam o mesmo
            // azimute; recalculá-lo pela NEZ da ré giraria as irradiações em relação à poligonal quando o modo é
            // "azimute informado". Ré que é vértice da poligonal (ex.: reocupação no fechamento) segue pelas coordenadas.
            if (_nomeEstacaoPartida != null &&
                string.Equals(_estacaoAtual!.Nome, _nomeEstacaoPartida, StringComparison.OrdinalIgnoreCase) &&
                !_pontosCompensados.ContainsKey(leitura.PontoVisado))
            {
                _azimuteReVigente = _azimuteInicial;
                _anguloHorizontalReVigente = leitura.AnguloHorizontal;
                _leituraReVigente = leitura;
                _orientacaoPelaPartida = true;
                return;
            }

            if (_pontosConhecidos.TryGetValue(leitura.PontoVisado, out var pConhecido))
                pontoRe = pConhecido;
            else if (_pontosCompensados.TryGetValue(leitura.PontoVisado, out var pPoligonal))
                pontoRe = pPoligonal;

            if (pontoRe != null)
            {
                _azimuteReVigente = GeometriaTopograficaHelper.CalcularAzimutePorCoordenadas(
                    _estacaoAtual!.X, _estacaoAtual.Y, pontoRe.X, pontoRe.Y);
                _leituraReVigente = leitura;
                _orientacaoPelaPartida = false;
            }
            else if (_pontosCompensados.Count > 0 &&
                     (_estacaoAtual?.Nome ?? leitura.EstacaoOcupada).Equals(_pontosCompensados.Values.First().Nome, StringComparison.OrdinalIgnoreCase))
            {
                _azimuteReVigente = _azimuteInicial;
                _leituraReVigente = leitura;
                _orientacaoPelaPartida = true;
            }

            _anguloHorizontalReVigente = leitura.AnguloHorizontal;
        }

        private void CalcularIrradiacao(LeituraEstacaoTotal leitura)
        {
            double azReUsado;

            if (_azimuteReVigente.HasValue)
            {
                azReUsado = _azimuteReVigente.Value;
            }
            else
            {
                // Fallback teórico do legado para irradiações feitas sem leitura de Ré formal
                azReUsado = _estacaoAtual!.Nome.Equals(_pontosCompensados.Values.First().Nome, StringComparison.OrdinalIgnoreCase)
                    ? _azimuteInicial
                    : (_estacaoAtual.AzimuteChegada < 180 ? _estacaoAtual.AzimuteChegada + 180 : _estacaoAtual.AzimuteChegada - 180);
            }

            double deflexao = GeometriaTopograficaHelper.Normalizar360(leitura.AnguloHorizontal - (_anguloHorizontalReVigente ?? 0.0));
            double azimuteVante = GeometriaTopograficaHelper.Normalizar360(azReUsado + deflexao);
            double azimuteOrientado = GeometriaTopograficaHelper.Normalizar360(azimuteVante - leitura.AnguloHorizontal);

            var pontoIrradiado = GeometriaTopograficaHelper.CalcularPontoIrradiado(_estacaoAtual!, leitura, azimuteOrientado);
            pontoIrradiado.XBruto = pontoIrradiado.X;
            pontoIrradiado.YBruto = pontoIrradiado.Y;
            pontoIrradiado.ZBruto = pontoIrradiado.Z;
            pontoIrradiado.Descricao = leitura.Observacao ?? string.Empty; // <-- O transporte semântico vital
            pontoIrradiado.LeituraOrigem = leitura;
            if (_azimuteReVigente.HasValue)
            {
                pontoIrradiado.LeituraReOrigem = _leituraReVigente;
                pontoIrradiado.OrientadaPelaPartida = _orientacaoPelaPartida;
            }
            IrradiacoesCalculadas.Add(pontoIrradiado);
            _estacaoBase?.AdicionarPontoCalculado(pontoIrradiado);
        }
    }
}
