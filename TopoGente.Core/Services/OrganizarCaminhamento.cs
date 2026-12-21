using System;
using System.Collections.Generic;
using System.Text;
using System.Linq;
using TopoGente.Core.Entities;
using TopoGente.Core.Entities.Pericia;
using TopoGente.Core.Interfaces;


namespace TopoGente.Core.Services
{
    public class OrganizarCaminhamento : IOrganizarCaminhamento
    {
        /// <summary>
        /// Une as estações repetidas e organiza as leituras na ordem em que foram registradas.
        /// </summary>
        public List<Estacao> UnificarEstacoes(List<Estacao> todasEstacoes)
        {
            var estacoesUnificadas = new List<Estacao>();
            Estacao? estacaoAtual = null;

            foreach (var est in todasEstacoes)
            {
                if (estacaoAtual != null && 
                    estacaoAtual.Nome.Equals(est.Nome, StringComparison.OrdinalIgnoreCase) && 
                    estacaoAtual.AlturaInstrumento == est.AlturaInstrumento)
                {
                    foreach (var leitura in est.Leituras)
                    {
                        estacaoAtual.AdicionarVisada(leitura);
                    }
                }
                else
                {
                    estacaoAtual = new Estacao
                    {
                        Id = est.Id,
                        Nome = est.Nome,
                        AlturaInstrumento = est.AlturaInstrumento,
                        CoordenadaConhecida = est.CoordenadaConhecida
                    };
                    
                    foreach (var leitura in est.Leituras)
                    {
                        estacaoAtual.AdicionarVisada(leitura);
                    }
                    
                    estacoesUnificadas.Add(estacaoAtual);
                }
            }

            var contagemSessoes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var est in estacoesUnificadas)
            {
                if (!contagemSessoes.TryGetValue(est.Nome, out int sessao))
                {
                    sessao = 1;
                }
                est.NumeroSessao = sessao;
                contagemSessoes[est.Nome] = sessao + 1;
            }

            return estacoesUnificadas
                .OrderBy(e => e.Leituras.Any() ? e.Leituras.Min(l => l.OrdemArquivo) : int.MaxValue)
                .ToList();
        }

        /// <summary>
        /// Organiza o caminhamento topológico separando a sequência estrita de transporte de coordenadas
        /// da Sessão 2 de fechamento (reocupação física da estação de partida).
        /// </summary>
        public ResultadoOrganizacaoCaminhamentoDto OrganizarSequencia(List<Estacao> todasEstacoes, string nomeEstacaoPartida)
        {
            if (todasEstacoes == null || todasEstacoes.Count == 0)
            {
                throw new ArgumentException("A lista de estações não contém registros.", nameof(todasEstacoes));
            }

            var estacoesUnificadas = UnificarEstacoes(todasEstacoes);

            if (string.IsNullOrWhiteSpace(nomeEstacaoPartida))
            {
                nomeEstacaoPartida = estacoesUnificadas.FirstOrDefault(e => !string.IsNullOrWhiteSpace(e.Nome))?.Nome ?? string.Empty;
            }

            // Agrupa as sessões de cada vértice indexadas por nome e ordenadas pelo número da sessão
            var sessoesPorNome = estacoesUnificadas
                .GroupBy(e => e.Nome, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    g => g.Key,
                    g => new Queue<Estacao>(g.OrderBy(e => e.NumeroSessao)),
                    StringComparer.OrdinalIgnoreCase);

            if (!sessoesPorNome.TryGetValue(nomeEstacaoPartida, out var filaPartida) || filaPartida.Count == 0)
            {
                throw new ArgumentException($"A estação de partida '{nomeEstacaoPartida}' não foi encontrada na lista de estações.", nameof(nomeEstacaoPartida));
            }

            var estacoesCaminhamento = new List<Estacao>();
            var leituraOrdenada = new List<LeituraEstacaoTotal>();
            var estacoesVisitadas = new HashSet<Estacao>();

            // Inicia o transporte na primeira sessão da estação de partida
            Estacao? estacaoAtual = filaPartida.Dequeue();

            while (estacaoAtual != null)
            {
                if (!estacoesVisitadas.Add(estacaoAtual))
                {
                    break;
                }

                estacoesCaminhamento.Add(estacaoAtual);
                leituraOrdenada.AddRange(estacaoAtual.Leituras);

                // Localiza a visada vante que transporta o caminhamento
                var leituraVante = estacaoAtual.Leituras
                    .FirstOrDefault(l => l.Tipo == TipoLeitura.Poligonal || string.Equals(l.Purpose, "vante", StringComparison.OrdinalIgnoreCase));

                if (leituraVante == null)
                {
                    break;
                }

                string proximoNome = leituraVante.PontoVisado?.Trim() ?? string.Empty;

                // Caso a visada aponte para a estação inicial, o anel poligonal fechou seus n lances de transporte
                if (proximoNome.Equals(nomeEstacaoPartida, StringComparison.OrdinalIgnoreCase))
                {
                    break;
                }

                // Avança para o próximo vértice do anel
                if (sessoesPorNome.TryGetValue(proximoNome, out var filaProxima) && filaProxima.Count > 0)
                {
                    estacaoAtual = filaProxima.Dequeue();
                }
                else
                {
                    estacaoAtual = null;
                }
            }

            // Seleciona apenas reocupação da partida que possua visada de controle angular real.
            string? pontoReInicialSeq = estacoesCaminhamento.FirstOrDefault()?.Leituras
                .FirstOrDefault(EhLeituraRe)
                ?.PontoVisado;

            var candidatasFechamento = new List<Estacao>();
            if (sessoesPorNome.TryGetValue(nomeEstacaoPartida, out var filaRestantePartida))
            {
                candidatasFechamento.AddRange(filaRestantePartida);
            }
            if (candidatasFechamento.Count == 0)
            {
                candidatasFechamento.AddRange(estacoesUnificadas
                    .Where(e => e.NumeroSessao > 1 && e.Nome.Equals(nomeEstacaoPartida, StringComparison.OrdinalIgnoreCase)));
            }

            Estacao? sessaoFechamento = null;
            LeituraEstacaoTotal? visadaControle = null;
            var irradiacoesFechamento = new List<LeituraEstacaoTotal>();

            // T3: com a ré de partida dentro do anel, o ângulo de fechamento já foi medido na própria partida.
            if (ReDePartidaPertenceAoAnel(pontoReInicialSeq, estacoesCaminhamento.Select(e => e.Nome), nomeEstacaoPartida))
            {
                candidatasFechamento.Clear();
            }

            foreach (var candidata in Enumerable.Reverse(candidatasFechamento))
            {
                var controle = LocalizarVisadaControle(candidata, pontoReInicialSeq);
                if (controle != null)
                {
                    sessaoFechamento = candidata;
                    visadaControle = controle;
                    break;
                }
            }

            if (sessaoFechamento != null)
            {
                irradiacoesFechamento = sessaoFechamento.Leituras
                    .Where(l => l.Tipo == TipoLeitura.Irradiacao &&
                                !EhLeituraRe(l) &&
                                !string.Equals(l.Purpose, "vante", StringComparison.OrdinalIgnoreCase) &&
                                l != visadaControle)
                    .ToList();
            }

            return new ResultadoOrganizacaoCaminhamentoDto
            {
                LeiturasTransporte = leituraOrdenada,
                EstacoesCaminhamento = estacoesCaminhamento,
                SessaoFechamento = sessaoFechamento,
                LeiturasFechamento = sessaoFechamento?.Leituras.ToList() ?? (IReadOnlyList<LeituraEstacaoTotal>)Array.Empty<LeituraEstacaoTotal>(),
                IrradiacoesFechamento = irradiacoesFechamento,
                VisadaControleFechamento = visadaControle
            };
        }

        /// <summary>
        /// Organiza as leituras seguindo a sequência lógica da Poligonal (Vantes).
        /// Mantém os lances de transporte restritos ao anel poligonal.
        /// </summary>
        /// <param name="todasEstacoes">Lista desordenada de todas as estações carregadas.</param>
        /// <param name="nomeEstacaoPartida">Nome da primeira estação (M1).</param>
        /// <returns>Lista linear de leituras na ordem correta de cálculo.</returns>
        public List<LeituraEstacaoTotal> OrganizarPorVante(List<Estacao> todasEstacoes, string nomeEstacaoPartida)
        {
            return OrganizarSequencia(todasEstacoes, nomeEstacaoPartida).LeiturasTransporte;
        }

        /// <summary>
        /// Detecta e retorna a sessão física de fechamento (reocupação da estação de partida), quando houver.
        /// </summary>
        public Estacao? DetectarSessaoFechamento(List<Estacao> todasEstacoes, string nomeEstacaoPartida)
        {
            return OrganizarSequencia(todasEstacoes, nomeEstacaoPartida).SessaoFechamento;
        }

        /// <summary>
        /// Constrói a trilha topológica pericial auditando o ciclo de vida de cada estação física,
        /// desmembramentos por variação de HI, pontos homólogos repetidos e sentinelas descartadas.
        /// </summary>
        public TrilhaTopologicaDto ConstruirTrilhaTopologica(
            List<Estacao> estacoesBrutas,
            List<Estacao> estacoesUnificadas,
            MetadadosCenario? metadados,
            IReadOnlyDictionary<string, PontoCoordenada>? pontosConhecidos,
            IReadOnlyList<RegistroSentinelaDescartadaDto>? sentinelas)
        {
            if (estacoesUnificadas == null || estacoesUnificadas.Count == 0 ||
                (!estacoesUnificadas.Any(e => e.NumeroSessao > 1) && estacoesBrutas != null && estacoesBrutas.Count > 0))
            {
                var unificadas = UnificarEstacoes(estacoesBrutas ?? new List<Estacao>());
                if (unificadas.Any(e => e.NumeroSessao > 1) || estacoesUnificadas == null || estacoesUnificadas.Count == 0)
                {
                    estacoesUnificadas = unificadas;
                }
            }

            var registrosEstacoes = new List<RegistroCicloVidaEstacaoDto>();
            string nomePartida = metadados?.NomePartida ?? estacoesUnificadas.FirstOrDefault()?.Nome ?? string.Empty;

            string pontoReInicial = estacoesUnificadas
                .FirstOrDefault(e => e.Nome.Equals(nomePartida, StringComparison.OrdinalIgnoreCase) && e.NumeroSessao == 1)
                ?.Leituras.FirstOrDefault(EhLeituraRe)
                ?.PontoVisado
                ?? metadados?.NomeRe
                ?? string.Empty;

            Estacao? sessaoFechamento = null;
            LeituraEstacaoTotal? visadaControle = null;
            var nomesAnel = NomesDoAnel(metadados?.SequenciaEstacoesSelecionadas, estacoesUnificadas, nomePartida);
            bool reNoAnel = ReDePartidaPertenceAoAnel(pontoReInicial, nomesAnel, nomePartida);
            foreach (var candidata in estacoesUnificadas
                .Where(e => !reNoAnel && e.NumeroSessao > 1 && e.Nome.Equals(nomePartida, StringComparison.OrdinalIgnoreCase))
                .Reverse())
            {
                var controle = LocalizarVisadaControle(candidata, pontoReInicial);
                if (controle != null)
                {
                    sessaoFechamento = candidata;
                    visadaControle = controle;
                    break;
                }
            }

            var mapaSessao1PorNome = new Dictionary<string, Estacao>(StringComparer.OrdinalIgnoreCase);
            var sequencia = metadados?.SequenciaEstacoesSelecionadas;

            for (int i = 0; i < estacoesUnificadas.Count; i++)
            {
                var est = estacoesUnificadas[i];
                bool ehFechamentoAnel = sessaoFechamento != null && ReferenceEquals(est, sessaoFechamento);

                string pontoRe = est.Leituras.FirstOrDefault(EhLeituraRe)?.PontoVisado ?? string.Empty;
                if (string.IsNullOrWhiteSpace(pontoRe))
                {
                    if (ehFechamentoAnel && sequencia != null && sequencia.Count >= 2)
                    {
                        pontoRe = sequencia[^2];
                    }
                    else if (est.Nome.Equals(nomePartida, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(metadados?.NomeRe))
                    {
                        pontoRe = metadados.NomeRe;
                    }
                    else if (sequencia != null)
                    {
                        int idxSeq = sequencia.FindIndex(s => s.Equals(est.Nome, StringComparison.OrdinalIgnoreCase));
                        if (idxSeq > 0)
                        {
                            pontoRe = sequencia[idxSeq - 1];
                        }
                    }
                }

                int totalIrr = est.Leituras.Count(l =>
                    l.Tipo == TipoLeitura.Irradiacao &&
                    !EhLeituraRe(l) &&
                    !string.Equals(l.Purpose, "vante", StringComparison.OrdinalIgnoreCase));

                var linhasOrigem = est.Leituras
                    .Select(l => l.OrdemArquivo)
                    .Where(o => o > 0)
                    .Distinct()
                    .OrderBy(o => o)
                    .ToList();

                PapelTopologicoEnum papel;
                string justificativa;

                if (i == 0 && (string.IsNullOrEmpty(nomePartida) || est.Nome.Equals(nomePartida, StringComparison.OrdinalIgnoreCase)))
                {
                    papel = PapelTopologicoEnum.EstacaoPartida;
                    // Só fatos da caderneta, sem repetir as colunas Função, Ré e AI do relatório.
                    justificativa = !string.IsNullOrWhiteSpace(pontoRe)
                        ? $"Orientada pela ré '{pontoRe}'."
                        : "Orientada pelo azimute de partida informado.";
                    mapaSessao1PorNome[est.Nome] = est;
                }
                else if (ehFechamentoAnel)
                {
                    papel = PapelTopologicoEnum.FechamentoAnel;
                    double deltaHi = mapaSessao1PorNome.TryGetValue(est.Nome, out var s1) ? est.AlturaInstrumento - s1.AlturaInstrumento : 0.0;
                    // A reocupação existe para fechar a poligonal; a mudança da altura do instrumento é consequência
                    // de montar o aparelho de novo, não o motivo (o texto anterior afirmava o contrário).
                    justificativa = $"Faz a visada de fechamento angular.{TextoAlturaDiferente(deltaHi, s1)}";
                }
                else if (nomesAnel.Count > 0 && !nomesAnel.Contains(est.Nome))
                {
                    // Estação de outra poligonal (ex.: A00 da PS-1): não é vértice deste cálculo e suas leituras
                    // não entram aqui — só com a secundária calculada e aprovada.
                    papel = PapelTopologicoEnum.EstacaoForaDoCalculo;
                    // Visadas a estações ocupadas (ré medida, vante da PS) não são irradiação: mesma conta do T8.
                    totalIrr = est.Leituras.Count(l => !EhLeituraRe(l) && !string.Equals(l.Purpose, "vante", StringComparison.OrdinalIgnoreCase) &&
                                                       !estacoesUnificadas.Any(o => string.Equals(o.Nome, l.PontoVisado?.Trim(), StringComparison.OrdinalIgnoreCase)));
                    justificativa = $"Vértice de secundária, fora da poligonal principal: as {totalIrr} irradiação(ões) são calculadas com a secundária aprovada ou aceita pelo responsável técnico (ver POLIGONAIS SECUNDÁRIAS)."
                                    + (!string.IsNullOrWhiteSpace(pontoRe) ? $" Ré '{pontoRe}'." : string.Empty);
                    if (est.NumeroSessao <= 1) mapaSessao1PorNome[est.Nome] = est;
                }
                else if (est.NumeroSessao > 1)
                {
                    papel = PapelTopologicoEnum.VerticeIntermediario;
                    double deltaHi = mapaSessao1PorNome.TryGetValue(est.Nome, out var s1) ? est.AlturaInstrumento - s1.AlturaInstrumento : 0.0;
                    string? vanteForaDoAnel = nomesAnel.Count == 0 ? null : est.Leituras
                        .Where(l => string.Equals(l.Purpose, "vante", StringComparison.OrdinalIgnoreCase) || l.Tipo == TipoLeitura.Poligonal)
                        .Select(l => l.PontoVisado?.Trim())
                        .FirstOrDefault(n => !string.IsNullOrWhiteSpace(n) && !nomesAnel.Contains(n!));
                    // D7: mesma estação, mesma ré e mesma vante de uma ocupação anterior = outra série do mesmo ângulo.
                    string? vanteNoAnel = est.Leituras
                        .Where(l => !EhLeituraRe(l) && (string.Equals(l.Purpose, "vante", StringComparison.OrdinalIgnoreCase) || l.Tipo == TipoLeitura.Poligonal))
                        .Select(l => l.PontoVisado?.Trim())
                        .FirstOrDefault(n => !string.IsNullOrWhiteSpace(n) && (nomesAnel.Count == 0 || nomesAnel.Contains(n!)));
                    int numeroSerie = vanteNoAnel == null || string.IsNullOrWhiteSpace(pontoRe) ? 0 : 1 + estacoesUnificadas
                        .Take(i)
                        .Count(ant => ant.Nome.Equals(est.Nome, StringComparison.OrdinalIgnoreCase) &&
                                      ant.Leituras.Any(l => EhLeituraRe(l) && string.Equals(l.PontoVisado?.Trim(), pontoRe, StringComparison.OrdinalIgnoreCase)) &&
                                      ant.Leituras.Any(l => !EhLeituraRe(l) && string.Equals(l.PontoVisado?.Trim(), vanteNoAnel, StringComparison.OrdinalIgnoreCase)));
                    justificativa = vanteForaDoAnel != null
                        ? $"Nova ocupação; a vante '{vanteForaDoAnel}' sai do anel (provável partida de outra poligonal).{TextoAlturaDiferente(deltaHi, s1)}"
                        : numeroSerie > 1
                            ? $"{numeroSerie}ª série do ângulo {pontoRe} → {est.Nome} → {vanteNoAnel}; entra na média.{TextoAlturaDiferente(deltaHi, s1)}"
                            : $"Nova ocupação, usada para irradiações.{TextoAlturaDiferente(deltaHi, s1)}";
                }
                else
                {
                    papel = PapelTopologicoEnum.VerticeIntermediario;
                    justificativa = !string.IsNullOrWhiteSpace(pontoRe)
                        ? $"Orientado pela ré '{pontoRe}'."
                        : "Sem ré registrada.";
                    mapaSessao1PorNome[est.Nome] = est;
                }

                registrosEstacoes.Add(new RegistroCicloVidaEstacaoDto
                {
                    NomeEstacao = est.Nome,
                    NumeroSessao = est.NumeroSessao,
                    AlturaInstrumento = est.AlturaInstrumento,
                    Papel = papel,
                    PontoReReferencia = pontoRe,
                    Justificativa = justificativa,
                    TotalIrradiacoesVinculadas = totalIrr,
                    LinhasArquivoOrigem = linhasOrigem
                });
            }

            var homologos = new List<RegistroHomologoPericialDto>();
            var gruposIrr = estacoesUnificadas
                .SelectMany(e => e.Leituras.Where(l => l.Tipo == TipoLeitura.Irradiacao &&
                    !string.Equals(l.Purpose, "re", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(l.Purpose, "vante", StringComparison.OrdinalIgnoreCase)))
                .GroupBy(l => l.PontoVisado.Trim(), StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1 && !string.IsNullOrWhiteSpace(g.Key));

            foreach (var g in gruposIrr)
            {
                var visada1 = g.ElementAt(0);
                var visada2 = g.ElementAt(1);

                homologos.Add(new RegistroHomologoPericialDto
                {
                    NomePonto = g.Key,
                    OrdemPrimeiraVisada = visada1.OrdemArquivo,
                    EstacaoPrimeiraVisada = visada1.EstacaoOcupada,
                    OrdemSegundaVisada = visada2.OrdemArquivo,
                    EstacaoSegundaVisada = visada2.EstacaoOcupada,
                    AdotadoParaMdt = true,
                    Justificativa = $"Se é o mesmo ponto (só o 1º entra no MDT) ou são pontos diferentes (os dois entram) está em 4. Conferências."
                });
            }

            var listaSentinelas = sentinelas ?? Array.Empty<RegistroSentinelaDescartadaDto>();
            // A classificação dos nomes repetidos (mesmo ponto ou pontos diferentes) depende do limite do projeto
            // e é feita na conferência: aqui só se conta quantos nomes aparecem mais de uma vez.
            string resumo = $"{registrosEstacoes.Count} ocupação(ões) de estação, {homologos.Count} nome(s) usado(s) em mais de uma visada e {listaSentinelas.Count} linha(s) da caderneta ignorada(s).";

            var registroFechamento = registrosEstacoes.FirstOrDefault(r => r.Papel == PapelTopologicoEnum.FechamentoAnel);
            var irradiacoesFechamento = new List<LeituraEstacaoTotal>();

            if (sessaoFechamento != null)
            {
                irradiacoesFechamento = sessaoFechamento.Leituras
                    .Where(l => l.Tipo == TipoLeitura.Irradiacao &&
                                !EhLeituraRe(l) &&
                                !string.Equals(l.Purpose, "vante", StringComparison.OrdinalIgnoreCase) &&
                                l != visadaControle)
                    .ToList();
            }

            return new TrilhaTopologicaDto
            {
                Estacoes = registrosEstacoes,
                Homologos = homologos,
                Sentinelas = listaSentinelas,
                ResumoClassificacaoGrafo = resumo,
                SessaoFechamento = sessaoFechamento,
                RegistroFechamento = registroFechamento,
                LeiturasFechamento = sessaoFechamento?.Leituras.ToList() ?? (IReadOnlyList<LeituraEstacaoTotal>)Array.Empty<LeituraEstacaoTotal>(),
                IrradiacoesFechamento = irradiacoesFechamento,
                VisadaControleFechamento = visadaControle
            };
        }

        /// <summary>
        /// T3: a ré da partida é um vértice do próprio anel (ex.: partida M01 com ré M00, anel M01-M02-M03-M00-M01).
        /// Nesse caso o ângulo ré → partida → 1º vértice, medido na 1ª ocupação, já é o ângulo de fechamento do anel
        /// e não existe "reocupação de fechamento": outra ocupação da partida é série repetida ou partida de outra
        /// poligonal. Só com ré externa ao anel (ex.: E4) a partida precisa ser reocupada para fechar o ângulo.
        /// Sem ré conhecida, a regra não se aplica (mantém a busca anterior).
        /// </summary>
        private static bool ReDePartidaPertenceAoAnel(string? pontoRe, IEnumerable<string> nomesAnel, string nomePartida)
        {
            if (string.IsNullOrWhiteSpace(pontoRe)) return false;
            string re = pontoRe.Trim();
            if (re.Equals(nomePartida?.Trim(), StringComparison.OrdinalIgnoreCase)) return false;
            return nomesAnel.Any(n => re.Equals(n?.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Vértices do anel: a sequência escolhida pelo usuário ou, sem ela, o caminhamento pelas vantes.</summary>
        private HashSet<string> NomesDoAnel(IReadOnlyList<string>? sequencia, List<Estacao> estacoesUnificadas, string nomePartida)
        {
            var nomes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (sequencia != null && sequencia.Count > 0)
            {
                foreach (var n in sequencia.Where(s => !string.IsNullOrWhiteSpace(s))) nomes.Add(n.Trim());
                return nomes;
            }

            if (string.IsNullOrWhiteSpace(nomePartida) || estacoesUnificadas.Count == 0) return nomes;
            try
            {
                foreach (var e in OrganizarSequencia(estacoesUnificadas, nomePartida).EstacoesCaminhamento) nomes.Add(e.Nome);
            }
            catch (ArgumentException)
            {
                // Partida fora da caderneta: sem anel conhecido, a regra T3 não se aplica.
            }
            return nomes;
        }

        private static bool EhLeituraRe(LeituraEstacaoTotal l)
            => l.Tipo == TipoLeitura.Re ||
               l.Tipo == TipoLeitura.ReLocal ||
               string.Equals(l.Purpose, "re", StringComparison.OrdinalIgnoreCase);

        private static LeituraEstacaoTotal? LocalizarVisadaControle(Estacao estacao, string? pontoReInicial)
        {
            var candidatas = estacao.Leituras
                .Where(l =>
                    !EhLeituraRe(l) &&
                    l.Tipo != TipoLeitura.Auxiliar &&
                    !string.Equals(l.Purpose, "check", StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (!string.IsNullOrWhiteSpace(pontoReInicial))
            {
                var naRe = candidatas.LastOrDefault(l =>
                    string.Equals(l.PontoVisado, pontoReInicial, StringComparison.OrdinalIgnoreCase) &&
                    (l.Tipo == TipoLeitura.Poligonal ||
                     string.Equals(l.Purpose, "vante", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(l.Purpose, "fechamento", StringComparison.OrdinalIgnoreCase)));
                if (naRe != null) return naRe;

                var diretaNaRe = candidatas.LastOrDefault(l =>
                    string.Equals(l.PontoVisado, pontoReInicial, StringComparison.OrdinalIgnoreCase));
                if (diretaNaRe != null) return diretaNaRe;
            }

            return candidatas.LastOrDefault(l =>
                l.Tipo == TipoLeitura.Poligonal ||
                string.Equals(l.Purpose, "vante", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(l.Purpose, "fechamento", StringComparison.OrdinalIgnoreCase));
        }


        /// <summary>Informa a altura do instrumento quando difere da 1ª ocupação: o fato, sem inferir o motivo.</summary>
        private static string TextoAlturaDiferente(double deltaHi, Estacao? primeiraOcupacao)
        {
            if (primeiraOcupacao == null || Math.Abs(deltaHi) < 0.0005) return string.Empty;
            return string.Format(System.Globalization.CultureInfo.InvariantCulture,
                " AI diferente da 1ª ocupação ({0:F3} m).",
                primeiraOcupacao.AlturaInstrumento);
        }
    }

    public class CaminhamentoPoligonalIterator : ITopografiaIterator
    {
        private readonly List<Estacao> _todasEstacoes;
        private readonly string _nomeEstacaoPartida;
        private readonly IReadOnlyList<string> _sequenciaEstacoes;
        private Estacao? _estacaoAtual;
        private int _indiceSequencia;

        public CaminhamentoPoligonalIterator(List<Estacao> todasEstacoes, string nomeEstacaoPartida, IReadOnlyList<string> sequenciaEstacoes)
        {
            _todasEstacoes = todasEstacoes;
            _nomeEstacaoPartida = nomeEstacaoPartida;
            _sequenciaEstacoes = sequenciaEstacoes;
        }

        public void First()
        {
            _indiceSequencia = 0;
            _estacaoAtual = ObterEstacaoAtual();
        }

        public void Next()
        {
            if (_estacaoAtual == null)
            {
                return;
            }

            _indiceSequencia++;
            _estacaoAtual = ObterEstacaoAtual();
        }

        public bool IsDone() => _estacaoAtual == null;

        public Estacao CurrentItem()
        {
            var estacaoAtual = _estacaoAtual;
            if (estacaoAtual == null)
            {
                throw new InvalidOperationException("Iterador fora dos limites.");
            }

            return estacaoAtual;
        }

        private Estacao? ObterEstacaoAtual()
        {
            if (_sequenciaEstacoes == null || _sequenciaEstacoes.Count == 0)
            {
                return _todasEstacoes.FirstOrDefault(e => e.Nome.Equals(_nomeEstacaoPartida, StringComparison.InvariantCultureIgnoreCase));
            }

            if (_indiceSequencia >= _sequenciaEstacoes.Count)
            {
                return null;
            }

            var nomeEstacao = _sequenciaEstacoes[_indiceSequencia];
            return _todasEstacoes.FirstOrDefault(e => e.Nome.Equals(nomeEstacao, StringComparison.InvariantCultureIgnoreCase));
        }
    }
}
