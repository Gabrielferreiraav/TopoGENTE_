using System;
using System.Collections.Generic;
using System.Linq;
using TopoGente.Core.Entities;
using TopoGente.Core.Interfaces;

namespace TopoGente.Core.Services
{
    public class ClassificadorGrafo : IClassificadorGrafo
    {
        /// <summary>Chave de lance "DE>PARA" usada em <see cref="MetadadosCenario.LancesForaDoCalculo"/>.</summary>
        public static string ChaveLance(string de, string para) => $"{de.Trim().ToUpperInvariant()}>{para.Trim().ToUpperInvariant()}";

        private static bool EhLanceDaSequencia(List<string> sequencia, string de, string para)
        {
            for (int k = 0; k + 1 < sequencia.Count; k++)
                if (string.Equals(sequencia[k], de, StringComparison.OrdinalIgnoreCase) && string.Equals(sequencia[k + 1], para, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        public void ClassificarArestasGrafo(List<Estacao> estacoes, MetadadosCenario metadados)
        {
            if (estacoes == null || estacoes.Count == 0) return;

            var nomesEstacoesOcupadas = new HashSet<string>(
                estacoes.Select(e => e.Nome),
                StringComparer.OrdinalIgnoreCase
            );

            // Mapeia a sequência de estações caso fornecida nos metadados
            var sequencia = metadados?.SequenciaEstacoesSelecionadas ?? new List<string>();
            bool temSequencia = sequencia.Count >= 2;

            // T5: lances de outras poligonais detectadas, fora deste cálculo.
            var lancesFora = new HashSet<string>(metadados?.LancesForaDoCalculo ?? new List<string>(), StringComparer.OrdinalIgnoreCase);

            int lastSeqIndex = 0;
            for (int i = 0; i < estacoes.Count; i++)
            {
                var estacaoAtual = estacoes[i];
                
                // Determina a próxima estação lógica (prioriza a sequência do caminhamento se existir)
                string? nomeProximaEstacao = null;
                if (temSequencia)
                {
                    int idxNaSequencia = sequencia.FindIndex(lastSeqIndex, s => string.Equals(s, estacaoAtual.Nome, StringComparison.OrdinalIgnoreCase));
                    if (idxNaSequencia >= 0)
                    {
                        lastSeqIndex = idxNaSequencia;
                        if (idxNaSequencia + 1 < sequencia.Count)
                        {
                            nomeProximaEstacao = sequencia[idxNaSequencia + 1];
                        }
                    }
                }
                else if (i + 1 < estacoes.Count)
                {
                    nomeProximaEstacao = estacoes[i + 1].Nome;
                }

                foreach (var leitura in estacaoAtual.Leituras)
                {
                    string intencao = (leitura.Purpose ?? string.Empty).Trim().ToLowerInvariant();

                    if (intencao == "vante" && lancesFora.Contains(ChaveLance(estacaoAtual.Nome, leitura.PontoVisado))
                        && !EhLanceDaSequencia(sequencia, estacaoAtual.Nome, leitura.PontoVisado))
                    {
                        // Vante de outra poligonal (ex.: M01 → B00 da PS-2): o vértice sai como irradiação até a PS ser calculada.
                        leitura.Tipo = TipoLeitura.Irradiacao;
                    }
                    else if (intencao == "vante")
                    {
                        bool ehFechamentoUnificadoNaRe = temSequencia &&
                            string.Equals(sequencia[0], sequencia[^1], StringComparison.OrdinalIgnoreCase) &&
                            string.Equals(estacaoAtual.Nome, sequencia[0], StringComparison.OrdinalIgnoreCase) &&
                            metadados != null &&
                            (string.Equals(leitura.PontoVisado, metadados.NomeRe, StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(leitura.PontoVisado, metadados.NomeReReferencia, StringComparison.OrdinalIgnoreCase)) &&
                            nomeProximaEstacao != null &&
                            estacaoAtual.Leituras.Any(l =>
                                !ReferenceEquals(l, leitura) &&
                                string.Equals((l.Purpose ?? string.Empty).Trim(), "vante", StringComparison.OrdinalIgnoreCase) &&
                                string.Equals(l.PontoVisado, nomeProximaEstacao, StringComparison.OrdinalIgnoreCase));

                        if (nomeProximaEstacao != null &&
                            !ehFechamentoUnificadoNaRe &&
                            !string.Equals(leitura.PontoVisado, nomeProximaEstacao, StringComparison.OrdinalIgnoreCase))
                        {
                            throw new DadosInsuficientesException(
                                $"Ruptura Topológica: O operador declarou a visada '{leitura.PontoVisado}' como VANTE na estação '{estacaoAtual.Nome}', " +
                                $"mas a próxima estação no caminhamento é '{nomeProximaEstacao}'. Se este ponto for um apoio secundário, classifique-o como AUXILIAR.");
                        }

                        leitura.Tipo = TipoLeitura.Poligonal;
                    }
                    else if (intencao == "re" || intencao == "ré")
                    {
                        // Regra de Ré Normativa de Partida vs. Ré Local
                        bool ehNomeReOficial = metadados != null && (
                            string.Equals(leitura.PontoVisado, metadados.NomeRe, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(leitura.PontoVisado, metadados.NomeReReferencia, StringComparison.OrdinalIgnoreCase)
                        );

                        bool temNomeRePredefinido = metadados != null &&
                            !string.IsNullOrEmpty(metadados.NomeRe) &&
                            !metadados.NomeRe.Equals("REF", StringComparison.OrdinalIgnoreCase);

                        bool ehPrimeiraEstacaoComLeituras = i == 0 || estacoes.Take(i).All(e => e.Leituras.Count == 0);
                        if (!temNomeRePredefinido && ehPrimeiraEstacaoComLeituras)
                        {
                            string? nomeInicioSeq = metadados?.SequenciaEstacoesSelecionadas?.FirstOrDefault();
                            if (nomeInicioSeq == null || string.Equals(estacaoAtual.Nome, nomeInicioSeq, StringComparison.OrdinalIgnoreCase))
                            {
                                if (metadados != null)
                                {
                                    metadados.NomeRe = leitura.PontoVisado;
                                }
                                ehNomeReOficial = true;
                            }
                        }

                        if (ehNomeReOficial || string.IsNullOrEmpty(metadados?.NomeRe))
                        {
                            leitura.Tipo = TipoLeitura.Re;
                        }
                        else
                        {
                            // Se foi marcado como Ré mas não é a Ré de partida oficial, trata-se de amarração de Ré Local
                            leitura.Tipo = TipoLeitura.ReLocal;
                        }
                    }
                    else if (intencao == "auxiliar" || intencao == "aux" || intencao == "p_aux")
                    {
                        leitura.Tipo = TipoLeitura.Auxiliar;
                    }
                    else
                    {
                        // Checagem implícita de Ré Local por topologia reversa quando o purpose está em branco
                        bool ehVisadaReversa = nomesEstacoesOcupadas.Contains(leitura.PontoVisado);
                        if (ehVisadaReversa && i > 0 && string.Equals(leitura.PontoVisado, estacoes[i - 1].Nome, StringComparison.OrdinalIgnoreCase))
                        {
                            leitura.Tipo = TipoLeitura.ReLocal;
                        }
                        else
                        {
                            leitura.Tipo = TipoLeitura.Irradiacao;
                        }
                    }
                }
            }
        }
    }
}
