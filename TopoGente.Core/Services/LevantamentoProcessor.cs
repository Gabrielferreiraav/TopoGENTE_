using System;
using System.Collections.Generic;
using System.Linq;
using TopoGente.Core.Entities;
using TopoGente.Core.Entities.Pericia;
using TopoGente.Core.Interfaces;
using TopoGente.Core.Strategies;
using TopoGente.Core.Utilities;
using TopoGENTE.Domain.ValueObjects;

namespace TopoGente.Core.Services
{
    public class LevantamentoProcessor : ILevantamentoProcessor
    {
        private readonly IClassificadorGrafo _classificadorGrafo;
        private readonly CompensacaoStrategyFactory _compensacaoStrategyFactory;
        private readonly IOrganizarCaminhamento _organizador;

        private const double ToleranciaFechamento = 0.05; // 5 cm por km

        public LevantamentoProcessor(
            IClassificadorGrafo classificadorGrafo,
            CompensacaoStrategyFactory compensacaoStrategyFactory,
            IOrganizarCaminhamento? organizador = null)
        {
            _classificadorGrafo = classificadorGrafo;
            _compensacaoStrategyFactory = compensacaoStrategyFactory;
            _organizador = organizador ?? new OrganizarCaminhamento();
        }

        /// <summary>
        /// Validação preventiva (Sweep-Line Bentley-Ottmann) integrada ao pipeline do Levantamento,
        /// respeitando o isolamento do domínio (Hexagonal Architecture) antes de enviar ao MDT.
        /// </summary>
        public void ValidarBreaklines(ReadOnlySpan<TerrainVertex> vertices, ReadOnlySpan<Breakline> breaklines)
        {
            SweepLineValidator.ValidarCruzamentos(vertices, breaklines);
        }


        /// <summary>
        /// Valida se o ponto de partida possui coordenadas reais
        /// Coordenadas (0,0,0) sao aceitas apenas se explicitamente fornecidas
        /// </summary>
        private static void ValidarCoordenadasPartida(PontoCoordenada pontoPartida)
        {
            if (pontoPartida == null)
            {
                throw new DadosInsuficientesException(
                    "Levantamentos fechados exigem coordenadas de partida e chegada reais para calculo de fechamento.");
            }
        }


        private static IReadOnlyList<string> ValidarSequenciaEstacoes(MetadadosCenario metadadosAtuais, List<Estacao> todasEstacoes)
        {
            if (metadadosAtuais.SequenciaEstacoesSelecionadas == null)
            {
                throw new DadosInsuficientesException("Sequencia de estacoes nao foi informada.");
            }

            var sequencia = metadadosAtuais.SequenciaEstacoesSelecionadas
                .Where(nome => !string.IsNullOrWhiteSpace(nome))
                .Select(nome => nome.Trim())
                .ToList();

            if (sequencia.Count == 0)
            {
                throw new DadosInsuficientesException("Sequencia de estacoes nao foi informada.");
            }

            var mapaEstacoes = new HashSet<string>(todasEstacoes.Select(e => e.Nome), StringComparer.OrdinalIgnoreCase);

            // A fi­sica geodsica exige apenas nas origens das visadas
            // O ultimo no da sequencia é o alvo final e nao exige classe Estacao instanciada
            var estacoesDeOrigem = sequencia.Take(sequencia.Count - 1);

            if (estacoesDeOrigem.Any(nome => !mapaEstacoes.Contains(nome)))
            {
                throw new DadosInsuficientesException("A sequencia informada contém estacoes de origem nao carregadas na caderneta fisica.");
            }

            var validadores = new Dictionary<TipoCenarioPoligonal, Action>
            {
                { TipoCenarioPoligonal.Fechada, () => ValidarSequenciaFechada(sequencia[0], sequencia[^1]) },
                { TipoCenarioPoligonal.Enquadrada, () => ValidarSequenciaEnquadrada(sequencia[0], sequencia[^1], metadadosAtuais) }
            };

            if (validadores.TryGetValue(metadadosAtuais.TipoCenario, out var validar))
            {
                validar();
            }

            return sequencia;
        }

        private static void ValidarSequenciaFechada(string primeira, string ultima)
        {
            if (!string.Equals(primeira, ultima, StringComparison.OrdinalIgnoreCase))
            {
                throw new DadosInsuficientesException("Poligonal Fechada exige que a estacao de partida seja a mesma de fechamento");
            }
        }

        private static void ValidarSequenciaEnquadrada(string primeira, string ultima, MetadadosCenario metadadosAtuais)
        {
            if (string.Equals(primeira, ultima, StringComparison.OrdinalIgnoreCase))
            {
                throw new DadosInsuficientesException("Poligonal Enquadrada exige que a estacao de partida seja diferente da estacao de chegada.");
            }

            if (metadadosAtuais.ChegadaX is null || metadadosAtuais.ChegadaY is null || metadadosAtuais.ChegadaZ is null)
            {
                throw new DadosInsuficientesException("Poligonal enquadrada exige coordenadas conhecidas de chegada.");
            }

            if (string.IsNullOrWhiteSpace(metadadosAtuais.NomeChegada) || !string.Equals(metadadosAtuais.NomeChegada, ultima, StringComparison.OrdinalIgnoreCase))
            {
                throw new DadosInsuficientesException("Poligonal enquadrada exige que a estacao final corresponda ao nome de chegada informado.");
            }
        }

        public ResultadoLevantamento Processar(List<SequenciaPoligonal> sequencias, List<Estacao> todasEstacoes, Dictionary<string, PontoCoordenada>? pontosConhecidos)
        {
            if (sequencias == null || !sequencias.Any())
            {
                throw new DadosInsuficientesException("Nenhuma sequência poligonal foi informada.");
            }

            var principal = sequencias.FirstOrDefault(s => s.EhPrincipal) ?? sequencias.First();

            pontosConhecidos ??= new Dictionary<string, PontoCoordenada>(StringComparer.OrdinalIgnoreCase);

            var resultadoPrincipal = ProcessarUnico(principal, todasEstacoes, pontosConhecidos);

            var poligonaisCompensadas = new List<PontoCoordenada>(resultadoPrincipal.Poligonal);
            var poligonaisBrutas = new List<PontoCoordenada>(resultadoPrincipal.PoligonalBruta);

            foreach (var p in resultadoPrincipal.Poligonal)
            {
                pontosConhecidos[p.Nome] = p;
            }

            var secundarias = sequencias.Where(s => s != principal).ToList();

            // T6: a secundária se apoia nos vértices compensados da principal; sem principal aprovada, não calcula.
            var rede = new CalculoRedePoligonal();
            rede.RegistrarCalculoPrincipal(resultadoPrincipal.Poligonal, resultadoPrincipal.AprovadoNorma);
            foreach (var sec in secundarias)
            {
                rede.ExigirPrincipalAprovada(string.IsNullOrWhiteSpace(sec.Nome) ? "secundária" : sec.Nome);
            }

            foreach (var sec in secundarias)
            {
                if (string.IsNullOrWhiteSpace(sec.EstacaoAncoragemNome) || !pontosConhecidos.ContainsKey(sec.EstacaoAncoragemNome))
                {
                    throw new DadosInsuficientesException($"Caderneta inconsistente: a estação de ancoragem '{sec.EstacaoAncoragemNome}' para a poligonal secundária '{sec.Nome}' não existe ou não foi compensada na poligonal principal.");
                }

                var ancoragem = pontosConhecidos[sec.EstacaoAncoragemNome];
                sec.Metadados.PartidaX = ancoragem.X;
                sec.Metadados.PartidaY = ancoragem.Y;
                sec.Metadados.PartidaZ = ancoragem.Z;

                var resSec = ProcessarUnico(sec, todasEstacoes, pontosConhecidos);
                poligonaisCompensadas.AddRange(resSec.Poligonal);
                poligonaisBrutas.AddRange(resSec.PoligonalBruta);

                foreach (var p in resSec.Poligonal)
                {
                    pontosConhecidos[p.Nome] = p;
                }
            }

            double azimuteInicialPrincipal = resultadoPrincipal.OrientacaoPartida?.AzimuteGraus
                ?? principal.Metadados.ResolverOrientacaoPartida().AzimuteGraus;

            foreach (var seq in sequencias)
            {
                if (seq.Metadados != null &&
                    seq.Metadados.UsarCoordenadaRe &&
                    !string.IsNullOrWhiteSpace(seq.Metadados.NomeRe) &&
                    !pontosConhecidos.ContainsKey(seq.Metadados.NomeRe))
                {
                    pontosConhecidos[seq.Metadados.NomeRe] = new PontoCoordenada
                    {
                        Nome = seq.Metadados.NomeRe,
                        X = seq.Metadados.ReX,
                        Y = seq.Metadados.ReY,
                        Z = seq.Metadados.ReZ
                    };
                }
            }

            var irradiacoes = OrquestrarCalculoIrradiacoes(poligonaisCompensadas, todasEstacoes, pontosConhecidos, azimuteInicialPrincipal);
            MarcarCotasSobSuspeita(irradiacoes, resultadoPrincipal.LancesRedundantes);
            ClassificadorNomesRepetidos.ClassificarEAplicar(irradiacoes, (principal.Metadados.Tolerancias ?? ParametrosTolerancia.Padrao).LimiteNomeRepetidoEfetivoMetros);

            return new ResultadoLevantamento
            {
                PoligonalBruta = poligonaisBrutas,
                Poligonal = poligonaisCompensadas,
                Irradiacoes = irradiacoes,
                OrientacaoPartida = resultadoPrincipal.OrientacaoPartida,
                VersaoPrincipal = rede.VersaoPrincipal,
                AngulosCombinados = resultadoPrincipal.AngulosCombinados,
                LancesRedundantes = resultadoPrincipal.LancesRedundantes,
                Alertas = resultadoPrincipal.Alertas,
                AvisosNaoBloqueantes = resultadoPrincipal.AvisosNaoBloqueantes,
                AprovadoNorma = resultadoPrincipal.AprovadoNorma,
                ErroAngular = resultadoPrincipal.ErroAngular,
                NumeroEstacoesAngulares = resultadoPrincipal.NumeroEstacoesAngulares,
                ErroLinear = resultadoPrincipal.ErroLinear,
                Precisao = resultadoPrincipal.Precisao,
                ErroFechamentoX = resultadoPrincipal.ErroFechamentoX,
                ErroFechamentoY = resultadoPrincipal.ErroFechamentoY,
                ErroFechamentoZ = resultadoPrincipal.ErroFechamentoZ,
                ErroFechamentoLinearXY = resultadoPrincipal.ErroFechamentoLinearXY,
                PrecisaoBruta = resultadoPrincipal.PrecisaoBruta,
                Perimetro = resultadoPrincipal.Perimetro,
                TipoCenario = resultadoPrincipal.TipoCenario,
                PoligonalFechada = resultadoPrincipal.PoligonalFechada,
                Tolerancias = resultadoPrincipal.Tolerancias,
                LaudoLinhaBase = resultadoPrincipal.LaudoLinhaBase,
                Memorial = resultadoPrincipal.Memorial
            };
        }

        private ResultadoLevantamento ProcessarUnico(SequenciaPoligonal sequencia, List<Estacao> todasEstacoes, Dictionary<string, PontoCoordenada> pontosConhecidos)
        {
            var metadadosAtuais = sequencia.Metadados;
            
            if (metadadosAtuais == null)
            {
                throw new DadosInsuficientesException("Dados Inciais não foram preenchidos.");
            }

            if (metadadosAtuais.TipoCenario == TipoCenarioPoligonal.Enquadrada)
            {
                if (metadadosAtuais.ChegadaX.HasValue && metadadosAtuais.ChegadaY.HasValue && metadadosAtuais.ChegadaZ.HasValue)
                {
                    pontosConhecidos["CHEGADA"] = new PontoCoordenada
                    {
                        Nome = metadadosAtuais.NomeChegada ?? "CHEGADA",
                        X = metadadosAtuais.ChegadaX.Value,
                        Y = metadadosAtuais.ChegadaY.Value,
                        Z = metadadosAtuais.ChegadaZ.Value
                    };
                }
            }

            if (todasEstacoes == null)
            {
                throw new DadosInsuficientesException("Caderneta de estações não foi informada.");
            }

            var sequenciaEstacoes = ValidarSequenciaEstacoes(metadadosAtuais, todasEstacoes);

            // D8: sem orientação informada o cálculo é recusado aqui, para qualquer chamador (não só a tela).
            var orientacaoPartida = metadadosAtuais.ResolverOrientacaoPartida();
            double azimuteInicial = orientacaoPartida.AzimuteGraus;

            string nomePontoIncial = sequenciaEstacoes.Count > 0
                ? sequenciaEstacoes[0]
                : (todasEstacoes.FirstOrDefault(e => !string.IsNullOrWhiteSpace(e.Nome))?.Nome ?? "Partida");

            var pontoPartida = new PontoCoordenada
            {
                Nome = nomePontoIncial,
                X = metadadosAtuais.PartidaX,
                Y = metadadosAtuais.PartidaY,
                Z = metadadosAtuais.PartidaZ,
                EhPontoPoligonal = true,
                AzimuteChegada = azimuteInicial
            };

            _classificadorGrafo.ClassificarArestasGrafo(todasEstacoes, metadadosAtuais);
            var todasLeituras = OrdenarLeiturasCronologicamente(todasEstacoes.SelectMany(e => e.Leituras));
            var leiturasRe = todasLeituras.Where(l => l.Tipo == TipoLeitura.Re).ToList();
            var leiturasIrradiadas = todasLeituras.Where(l => l.Tipo == TipoLeitura.Irradiacao).ToList();

            var leiturasPoligonal = new List<LeituraEstacaoTotal>();
            var estacoesOrigem = VincularEstacoesDeOrigem(todasEstacoes, sequenciaEstacoes);
            for (int i = 0; i < sequenciaEstacoes.Count - 1; i++)
            {
                string estacaoDe = sequenciaEstacoes[i];
                string estacaoPara = sequenciaEstacoes[i + 1];

                var estacaoOrigem = estacoesOrigem[i];
                var leituraAlvo = estacaoOrigem == null
                    ? null
                    : OrdenarLeiturasCronologicamente(estacaoOrigem.Leituras).FirstOrDefault(l =>
                        l.Tipo == TipoLeitura.Poligonal &&
                        string.Equals(l.PontoVisado, estacaoPara, StringComparison.OrdinalIgnoreCase));

                if (leituraAlvo != null)
                {
                    leiturasPoligonal.Add(leituraAlvo);
                }
                else
                {
                    throw new DadosInsuficientesException($"Caderneta inconsistente: não há visada registrada de '{estacaoDe}' para '{estacaoPara}'. Verifique a caderneta.");
                }
            }

            var reducoesPoligonal = CalcularReducoesPoligonal(leiturasPoligonal, todasEstacoes);

            // D7/D9 (NBR 13133:2021, 3.42 e 5.2.11): ângulo medido em mais de uma série → média das séries aceitas.
            var perfilInstrumento = metadadosAtuais.PerfilInstrumentoEfetivo;
            var angulosCombinados = new List<AnguloCombinadoDto>();
            var angulosAdotados = new double?[leiturasPoligonal.Count];
            for (int i = 0; i < leiturasPoligonal.Count; i++)
            {
                var leitura = leiturasPoligonal[i];
                string? nomeRe = ObterLeituraReAtiva(estacoesOrigem[i], leitura, todasEstacoes)?.PontoVisado;
                var combinado = CombinadorSeriesAngulares.Combinar(
                    todasEstacoes, sequenciaEstacoes[i], nomeRe ?? string.Empty, sequenciaEstacoes[i + 1], perfilInstrumento);
                if (combinado == null) continue;
                angulosCombinados.Add(combinado);
                angulosAdotados[i] = combinado.AnguloAdotadoGraus;
            }

            // D9: lance medido mais de uma vez (ida, volta, séries) → distância e desnível adotados pelas medições
            // redundantes, com a exclusão proposta pré-aplicada até o usuário decidir.
            var lancesRedundantes = new List<LanceRedundanteDto>();
            for (int i = 0; i < leiturasPoligonal.Count; i++)
            {
                var lance = AvaliadorMedicoesLance.Avaliar(
                    todasEstacoes, sequenciaEstacoes[i], sequenciaEstacoes[i + 1], perfilInstrumento, metadadosAtuais.DecisoesExclusao);
                if (lance == null) continue;
                lancesRedundantes.Add(lance);
                reducoesPoligonal[i] = (lance.DistanciaHorizontal.ValorAdotado, lance.Desnivel.ValorAdotado);
            }

            var poligonalBrutaLocal = CalcularMalhaBruta(pontoPartida, leiturasPoligonal, estacoesOrigem, todasEstacoes, reducoesPoligonal, angulosAdotados);

            double minX = poligonalBrutaLocal.Min(p => p.X);
            double maxX = poligonalBrutaLocal.Max(p => p.X);
            double minY = poligonalBrutaLocal.Min(p => p.Y);
            double maxY = poligonalBrutaLocal.Max(p => p.Y);

            double dimensaoX = maxX - minX;
            double dimensaoY = maxY - minY;

            double diagonalPlanoMetros = Math.Sqrt((dimensaoX * dimensaoX) + (dimensaoY * dimensaoY));
            double diagonalPlanoKm = diagonalPlanoMetros / 1000.0;

            if (diagonalPlanoKm > 35.0)
            {
                throw new NotSupportedException(
                $"OPERAÇÃO ABORTADA: A dimensão máxima deste levantamento ({diagonalPlanoKm:F2} km) " +
                $"excede o limite físico de 35 km do plano topográfico. " +
                $"Para distâncias maiores, a Topografia clássica não garante a exatidão e " +
                $"é estritamente necessário utilizar cálculos e reduções geodésicas."
                );
            }

            double perimetro = 0;
            if (poligonalBrutaLocal.Count > 1)
            {
                for (int idx = 0; idx < leiturasPoligonal.Count; idx++)
                {
                    perimetro += reducoesPoligonal[idx].DistanciaHorizontal;
                }
            }

            if (metadadosAtuais.TipoCenario == TipoCenarioPoligonal.AbertaOrientada)
            {
                var lancesAberta = new List<PassoLanceGeometricoDto>();
                for (int i = 0; i < leiturasPoligonal.Count && i + 1 < poligonalBrutaLocal.Count; i++)
                {
                    var l = leiturasPoligonal[i];
                    var orig = poligonalBrutaLocal[i];
                    var vant = poligonalBrutaLocal[i + 1];
                    double dh = GeometriaTopograficaHelper.CalcularDistanciaHorizontal(l.DistanciaInclinada, l.AnguloVertical);
                    double dn = GeometriaTopograficaHelper.CalcularDesnivel(l.DistanciaInclinada, l.AnguloVertical, l.AlturaInstrumento, l.AlturaPrisma);
                    string pRe = i == 0 ? (metadadosAtuais.NomeRe ?? "RÉ") : poligonalBrutaLocal[i - 1].Nome;
                    double azRe = i == 0 ? GeometriaTopograficaHelper.Normalizar360(azimuteInicial + 180) : GeometriaTopograficaHelper.Normalizar360(orig.AzimuteChegada + 180);

                    lancesAberta.Add(new PassoLanceGeometricoDto
                    {
                        OrdemLance = i + 1,
                        EstacaoOrigem = orig.Nome,
                        PontoRe = pRe,
                        EstacaoVante = vant.Nome,
                        AnguloHzGraus = l.AnguloHorizontal,
                        AnguloVGraus = l.AnguloVertical,
                        DistanciaInclinada = l.DistanciaInclinada,
                        AlturaInstrumento = l.AlturaInstrumento,
                        AlturaAlvo = l.AlturaPrisma,
                        DistanciaHorizontal = dh,
                        DeltaZ = dn,
                        AzimuteReGraus = azRe,
                        AzimuteVanteGraus = vant.AzimuteChegada,
                        DeltaEBruto = vant.X - orig.X,
                        DeltaNBruto = vant.Y - orig.Y,
                        CoordenadaEBruta = vant.X,
                        CoordenadaNBruta = vant.Y,
                        CoordenadaZBruta = vant.Z
                    });
                }

                var rateiosAberta = new List<MemoriaRateioVerticeDto>();
                double distAcum = 0;
                foreach (var pt in poligonalBrutaLocal)
                {
                    rateiosAberta.Add(new MemoriaRateioVerticeDto
                    {
                        NomeVertice = pt.Nome,
                        DistanciaAcumulada = distAcum,
                        CorrecaoEMilimetros = 0,
                        CorrecaoNMilimetros = 0,
                        CorrecaoZMilimetros = 0,
                        CoordenadaECompensada = pt.X,
                        CoordenadaNCompensada = pt.Y,
                        CoordenadaZCompensada = pt.Z
                    });
                }

                var memorialAberta = new MemorialRastreabilidadePericial
                {
                    TrilhaTopologica = _organizador.ConstruirTrilhaTopologica(
                        todasEstacoes,
                        todasEstacoes,
                        metadadosAtuais,
                        pontosConhecidos,
                        metadadosAtuais.SentinelasDescartadas),
                    Lances = new MemorialLancesDto
                    {
                        Lances = lancesAberta,
                        PerimetroTotal = perimetro
                    },
                    Ajustamento = new MemoriaAjustamentoDto
                    {
                        Tipo = TipoEstrategiaAjustamento.SemAjustamento,
                        CenarioTopologico = TipoCenarioPoligonal.AbertaOrientada,
                        AngularAprovado = true,
                        LinearAprovado = true,
                        AltimetricoAprovado = true,
                        RateioVertices = rateiosAberta
                    }
                };

                return new ResultadoLevantamento
                {
                    PoligonalBruta = poligonalBrutaLocal,
                    OrientacaoPartida = orientacaoPartida,
                    AngulosCombinados = angulosCombinados,
                    LancesRedundantes = lancesRedundantes,
                    Tolerancias = metadadosAtuais.Tolerancias ?? ParametrosTolerancia.Padrao,
                    Poligonal = poligonalBrutaLocal,
                    TipoCenario = TipoCenarioPoligonal.AbertaOrientada,
                    PoligonalFechada = false,
                    Perimetro = perimetro,
                    ErroFechamentoX = 0,
                    ErroFechamentoY = 0,
                    ErroFechamentoZ = 0,
                    ErroFechamentoLinearXY = 0,
                    PrecisaoBruta = 0,
                    ErroLinear = 0,
                    Precisao = 0,
                    Memorial = memorialAberta
                };
            }

            var (anguloFechamento, possuiVisadaFechamentoExterna) = ResolverFechamentoAngular(
                metadadosAtuais,
                pontoPartida,
                sequenciaEstacoes,
                leiturasPoligonal,
                estacoesOrigem,
                todasEstacoes,
                todasLeituras);

            int nEstacoesAngulares = metadadosAtuais.TipoCenario == TipoCenarioPoligonal.Fechada && possuiVisadaFechamentoExterna
                ? leiturasPoligonal.Count + 1
                : leiturasPoligonal.Count;

            PontoCoordenada pontoChegada = pontoPartida;
            if (metadadosAtuais.TipoCenario == TipoCenarioPoligonal.Enquadrada ||
                metadadosAtuais.TipoCenario == TipoCenarioPoligonal.VerificacaoLinhaBase)
            {
                if (metadadosAtuais.ChegadaX.HasValue && metadadosAtuais.ChegadaY.HasValue && metadadosAtuais.ChegadaZ.HasValue)
                {
                    pontoChegada = new PontoCoordenada
                    {
                        Nome = metadadosAtuais.NomeChegada ?? "Chegada",
                        X = metadadosAtuais.ChegadaX.Value,
                        Y = metadadosAtuais.ChegadaY.Value,
                        Z = metadadosAtuais.ChegadaZ.Value,
                        EhPontoPoligonal = true
                    };
                }
                else if (!string.IsNullOrWhiteSpace(metadadosAtuais.NomeChegada) &&
                         pontosConhecidos.TryGetValue(metadadosAtuais.NomeChegada, out var ptConhecidoChegada))
                {
                    pontoChegada = ptConhecidoChegada;
                }
            }

            var entrada = new CompensacaoPoligonalInputDTO
            {
                Metadados = metadadosAtuais,
                PontoPartida = pontoPartida,
                PontoChegada = pontoChegada,
                AzimuteInicial = pontoPartida.AzimuteChegada,
                AzimuteChegada = metadadosAtuais.AzimuteChegada,
                AnguloFechamento = anguloFechamento,
                NumeroEstacoesAngulares = nEstacoesAngulares,
                PossuiVisadaFechamentoExterna = possuiVisadaFechamentoExterna,
                ReducoesReciprocas = reducoesPoligonal,
                Leituras = leiturasPoligonal,
                PoligonalBruta = poligonalBrutaLocal,
                Tolerancias = metadadosAtuais.Tolerancias ?? ParametrosTolerancia.Padrao
            };

            var estrategia = _compensacaoStrategyFactory.Criar(metadadosAtuais.TipoCenario);
            var compensacao = estrategia.Compensar(entrada);

            var poligonalCompensadaLocal = compensacao.PoligonalCompensada != null ? compensacao.PoligonalCompensada.ToList() : new List<PontoCoordenada>();
            var alertasLocal = new List<string>();
            if (!compensacao.AprovadoNorma) alertasLocal.Add(compensacao.AlertaReprovacao);

            // Condições de execução do nivelamento trigonométrico (Tabela 6 / 5.5.3.1): avisos, não reprovação.
            var lancesNivelamento = new List<CondicoesNivelamentoTrigonometrico.Lance>(leiturasPoligonal.Count);
            foreach (var leitura in leiturasPoligonal)
            {
                lancesNivelamento.Add(new CondicoesNivelamentoTrigonometrico.Lance(
                    leitura.EstacaoOcupada ?? string.Empty,
                    leitura.PontoVisado ?? string.Empty,
                    leitura.DistanciaInclinada,
                    ObterLeituraReReciproca(leitura, todasEstacoes) != null));
            }
            var avisosNaoBloqueantes = CondicoesNivelamentoTrigonometrico.Avaliar(
                lancesNivelamento, metadadosAtuais.Tolerancias ?? ParametrosTolerancia.Padrao).ToList();
            avisosNaoBloqueantes.AddRange(angulosCombinados.Where(a => a.Aviso != null).Select(a => a.Aviso!));
            avisosNaoBloqueantes.AddRange(lancesRedundantes.SelectMany(l => l.Grandezas).Where(g => g.Aviso != null).Select(g => g.Aviso!));

            // D9: a exclusão entra no cálculo já aplicada, mas a poligonal só é aprovada depois da confirmação.
            var pendentes = lancesRedundantes
                .SelectMany(l => l.Grandezas.Where(g => g.ExclusaoEmVigor && g.Decisao == DecisaoExclusaoEnum.Pendente)
                    .Select(g => $"{l.De} → {l.Para} ({g.NomeGrandeza}): {g.ExclusaoProposta!.Rotulo}"))
                .ToList();
            bool aprovadoNorma = compensacao.AprovadoNorma && pendentes.Count == 0;
            if (compensacao.AprovadoNorma && pendentes.Count > 0)
            {
                alertasLocal.Add(
                    $"PENDENTE DE CONFIRMAÇÃO: {pendentes.Count} medição(ões) repetida(s) foram excluídas por discordarem das demais. " +
                    "A poligonal só é aprovada depois que o usuário confirmar ou reverter cada exclusão: " + string.Join("; ", pendentes) + ".");
            }
            alertasLocal.AddRange(avisosNaoBloqueantes);

            var trilha = _organizador.ConstruirTrilhaTopologica(
                todasEstacoes,
                todasEstacoes,
                metadadosAtuais,
                pontosConhecidos,
                metadadosAtuais.SentinelasDescartadas);

            var memorialCompleto = new MemorialRastreabilidadePericial
            {
                TrilhaTopologica = trilha,
                Lances = compensacao.Memorial?.Lances ?? new MemorialLancesDto(),
                Ajustamento = compensacao.Memorial?.Ajustamento ?? new MemoriaAjustamentoDto()
            };

            return new ResultadoLevantamento
            {
                PoligonalBruta = poligonalBrutaLocal,
                OrientacaoPartida = orientacaoPartida,
                AngulosCombinados = angulosCombinados,
                Tolerancias = metadadosAtuais.Tolerancias ?? ParametrosTolerancia.Padrao,
                Poligonal = poligonalCompensadaLocal,
                PoligonalFechada = metadadosAtuais.TipoCenario == TipoCenarioPoligonal.Fechada,
                Alertas = alertasLocal,
                AvisosNaoBloqueantes = avisosNaoBloqueantes,
                AprovadoNorma = aprovadoNorma,
                LancesRedundantes = lancesRedundantes,
                ErroAngular = compensacao.ErroAngular,
                NumeroEstacoesAngulares = compensacao.NumeroEstacoesAngulares > 0 ? compensacao.NumeroEstacoesAngulares : nEstacoesAngulares,
                ErroLinear = compensacao.ErroLinearTotal,
                Precisao = compensacao.PrecisaoRelativa,
                ErroFechamentoX = compensacao.ErroX,
                ErroFechamentoY = compensacao.ErroY,
                ErroFechamentoZ = compensacao.ErroAltimetrico,
                ErroFechamentoLinearXY = compensacao.ErroLinearTotal,
                PrecisaoBruta = compensacao.PrecisaoRelativa,
                Perimetro = perimetro,
                TipoCenario = metadadosAtuais.TipoCenario,
                LaudoLinhaBase = compensacao.LaudoLinhaBase,
                Memorial = memorialCompleto
            };
        }

        private bool ProcessarFechada(ResultadoLevantamento resultado, List<PontoCoordenada> poligonalBruta, PontoCoordenada pontoPartida, double perimetro)
        {
            if (poligonalBruta.Count <= 1) return false;
            var pontoChegada = poligonalBruta.Last();

            bool fechouPorNome = pontoChegada.Nome.Equals(pontoPartida.Nome, StringComparison.OrdinalIgnoreCase);
            double dx = pontoChegada.X - pontoPartida.X;
            double dy = pontoChegada.Y - pontoPartida.Y;
            double distanciaFechamento = Math.Sqrt(dx * dx + dy * dy);

            bool fechouPorCoordenada = distanciaFechamento <= ToleranciaFechamento;

            bool fechou = fechouPorNome || fechouPorCoordenada;

            var erros = GeometriaTopograficaHelper.CalcularErroFechamento(pontoChegada, pontoPartida, perimetro);

            System.Diagnostics.Debug.WriteLine(
                $"[Fechamento Bruto] fx={erros.erroX:F4} fy={erros.erroY:F4} fz={pontoChegada.Z - pontoPartida.Z:F4} " +
                $"fLinearXY={erros.erroLinearTotal:F4} precisao={erros.precisaoRelativa:F4} " +
                $"fechou={fechou} (nome={fechouPorNome}, coord={fechouPorCoordenada}, dist={distanciaFechamento:F4})");

            return fechou;
        }

        private IReadOnlyList<PontoCoordenada> OrquestrarCalculoIrradiacoes(IReadOnlyList<PontoCoordenada> poligonal, List<Estacao> todasEstacoes, Dictionary<string, PontoCoordenada>? pontosConhecidos, double azimuteInicial)
        {
            var visitante = new CalculoIrradiacaoVisitor(poligonal.ToList(), pontosConhecidos, azimuteInicial);

            foreach (var estacao in todasEstacoes)
            {
                estacao.Accept(visitante);
            }

            return visitante.IrradiacoesCalculadas;
        }

        /// <summary>
        /// D9: irradiações feitas numa ocupação cujo desnível foi excluído de um lance (pendente ou confirmado) ficam
        /// com a cota sob suspeita — a causa provável é a altura do instrumento daquela ocupação.
        /// </summary>
        private static void MarcarCotasSobSuspeita(IReadOnlyList<PontoCoordenada> irradiacoes, IReadOnlyList<LanceRedundanteDto> lances)
        {
            var leiturasSuspeitas = lances
                .Select(l => l.Desnivel)
                .Where(g => g.ExclusaoEmVigor && g.ExclusaoProposta?.Ocupacao != null)
                .SelectMany(g => g.ExclusaoProposta!.Ocupacao!.Leituras)
                .ToHashSet();
            if (leiturasSuspeitas.Count == 0) return;

            foreach (var p in irradiacoes)
            {
                if (p.LeituraOrigem != null && leiturasSuspeitas.Contains(p.LeituraOrigem))
                    p.CotaSobSuspeita = true;
            }
        }

        private static List<Estacao?> VincularEstacoesDeOrigem(List<Estacao> todasEstacoes, IReadOnlyList<string> sequencia)
        {
            var usadasPorNome = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var estacoesConsumidas = new HashSet<Estacao>();
            var origemPorAresta = new List<Estacao?>();

            for (int i = 0; i < sequencia.Count - 1; i++)
            {
                string nomeOrigem = sequencia[i].Trim();
                string nomeDestino = sequencia[i + 1].Trim();
                usadasPorNome.TryGetValue(nomeOrigem, out int usadas);

                var estacoesComNome = todasEstacoes
                    .Where(e => string.Equals(e.Nome, nomeOrigem, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                var comLeituras = estacoesComNome.Where(e => e.Leituras.Count > 0).ToList();
                var fonte = comLeituras.Count > 0 ? comLeituras : estacoesComNome;

                var estacao = fonte.FirstOrDefault(e =>
                        !estacoesConsumidas.Contains(e) &&
                        e.Leituras.Any(l =>
                            l.Tipo == TipoLeitura.Poligonal &&
                            string.Equals(l.PontoVisado, nomeDestino, StringComparison.OrdinalIgnoreCase)))
                    ?? fonte.FirstOrDefault(e =>
                        e.Leituras.Any(l =>
                            l.Tipo == TipoLeitura.Poligonal &&
                            string.Equals(l.PontoVisado, nomeDestino, StringComparison.OrdinalIgnoreCase)))
                    ?? fonte.Skip(usadas).FirstOrDefault();

                if (estacao != null)
                {
                    estacoesConsumidas.Add(estacao);
                }

                origemPorAresta.Add(estacao);
                usadasPorNome[nomeOrigem] = usadas + 1;
            }

            return origemPorAresta;
        }

        public ResultadoLevantamento GerarEsbocoBruto(List<SequenciaPoligonal> sequencias, List<Estacao> todasEstacoes)
        {
            if (sequencias == null || !sequencias.Any() || todasEstacoes == null || todasEstacoes.Count == 0)
                return new ResultadoLevantamento { AprovadoNorma = false };

            var principal = sequencias.FirstOrDefault(s => s.EhPrincipal);
            if (principal == null || principal.Metadados == null)
                return new ResultadoLevantamento { AprovadoNorma = false };

            var dicionarioBruto = new Dictionary<string, PontoCoordenada>(StringComparer.OrdinalIgnoreCase);

            var poligonaisBrutasTotais = new List<PontoCoordenada>();

            try
            {
                _classificadorGrafo.ClassificarArestasGrafo(todasEstacoes, principal.Metadados);

                // 2. Resolve a Geometria Bruta da Poligonal Principal (Fase 1)
                var seqEstacoesPrincipal = (principal.Metadados.SequenciaEstacoesSelecionadas ?? Enumerable.Empty<string>())
                    .Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim()).ToList();

                var nomePartida = seqEstacoesPrincipal.FirstOrDefault() ?? "E1";
                double azimuteInicialPrincipal = principal.Metadados.ResolverOrientacaoPartida().AzimuteGraus;

                var pontoPartida = new PontoCoordenada
                {
                    Nome = nomePartida,
                    X = principal.Metadados.PartidaX,
                    Y = principal.Metadados.PartidaY,
                    Z = principal.Metadados.PartidaZ,
                    EhPontoPoligonal = true,
                    AzimuteChegada = azimuteInicialPrincipal,
                    XBruto = principal.Metadados.PartidaX,
                    YBruto = principal.Metadados.PartidaY,
                    ZBruto = principal.Metadados.PartidaZ
                };
                dicionarioBruto[pontoPartida.Nome] = pontoPartida;
                if (principal.Metadados.UsarCoordenadaRe && !string.IsNullOrWhiteSpace(principal.Metadados.NomeRe))
                {
                    dicionarioBruto[principal.Metadados.NomeRe] = new PontoCoordenada
                    {
                        Nome = principal.Metadados.NomeRe,
                        X = principal.Metadados.ReX,
                        Y = principal.Metadados.ReY,
                        Z = principal.Metadados.ReZ
                    };
                }

                var estacoesOrigemPrin = VincularEstacoesDeOrigem(todasEstacoes, seqEstacoesPrincipal);
                var leiturasPoligonalPrin = new List<LeituraEstacaoTotal>();
                var estacoesOrigemPrinAlinhadas = new List<Estacao?>();

                for (int i = 0; i < seqEstacoesPrincipal.Count - 1; i++)
                {
                    string estacaoPara = seqEstacoesPrincipal[i + 1];
                    var estacaoOrigem = estacoesOrigemPrin[i];
                    var leituraAlvo = estacaoOrigem == null
                        ? null
                        : OrdenarLeiturasCronologicamente(estacaoOrigem.Leituras).FirstOrDefault(l =>
                            l.Tipo == TipoLeitura.Poligonal &&
                            string.Equals(l.PontoVisado, estacaoPara, StringComparison.OrdinalIgnoreCase));

                    if (leituraAlvo != null)
                    {
                        leiturasPoligonalPrin.Add(leituraAlvo);
                        estacoesOrigemPrinAlinhadas.Add(estacaoOrigem);
                    }
                    else
                    {
                        break;
                    }
                }

                var malhaBrutaPrincipal = CalcularMalhaBruta(pontoPartida, leiturasPoligonalPrin, estacoesOrigemPrinAlinhadas, todasEstacoes);
                poligonaisBrutasTotais.AddRange(malhaBrutaPrincipal);

                foreach (var p in malhaBrutaPrincipal)
                {
                    dicionarioBruto[p.Nome] = p;
                }

                // 3. Resolve a Geometria Bruta das Poligonais Secundárias/Auxiliares (Fase 2 - DAG)
                var secundarias = sequencias.Where(s => !s.EhPrincipal).ToList();
                foreach (var sec in secundarias)
                {
                    if (string.IsNullOrWhiteSpace(sec.EstacaoAncoragemNome) || !dicionarioBruto.ContainsKey(sec.EstacaoAncoragemNome))
                        continue;

                    var ancoragemBruta = dicionarioBruto[sec.EstacaoAncoragemNome];
                    
                    double azimuteInicialSec = sec.Metadados.ResolverOrientacaoPartida(ancoragemBruta.X, ancoragemBruta.Y).AzimuteGraus;

                    var pontoPartidaSec = new PontoCoordenada
                    {
                        Nome = ancoragemBruta.Nome,
                        X = ancoragemBruta.X,
                        Y = ancoragemBruta.Y,
                        Z = ancoragemBruta.Z,
                        EhPontoPoligonal = true,
                        AzimuteChegada = azimuteInicialSec,
                        XBruto = ancoragemBruta.X,
                        YBruto = ancoragemBruta.Y,
                        ZBruto = ancoragemBruta.Z
                    };

                    var seqEstacoesSec = (sec.Metadados.SequenciaEstacoesSelecionadas ?? Enumerable.Empty<string>())
                        .Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim()).ToList();

                    var estacoesOrigemSec = VincularEstacoesDeOrigem(todasEstacoes, seqEstacoesSec);
                    var leiturasPoligonalSec = new List<LeituraEstacaoTotal>();
                    var estacoesOrigemSecAlinhadas = new List<Estacao?>();

                    for (int i = 0; i < seqEstacoesSec.Count - 1; i++)
                    {
                        string estacaoPara = seqEstacoesSec[i + 1];
                        var estacaoOrigem = estacoesOrigemSec[i];
                        var leituraAlvo = estacaoOrigem == null
                            ? null
                            : OrdenarLeiturasCronologicamente(estacaoOrigem.Leituras).FirstOrDefault(l =>
                                l.Tipo == TipoLeitura.Poligonal &&
                                string.Equals(l.PontoVisado, estacaoPara, StringComparison.OrdinalIgnoreCase));

                        if (leituraAlvo != null)
                        {
                            leiturasPoligonalSec.Add(leituraAlvo);
                            estacoesOrigemSecAlinhadas.Add(estacaoOrigem);
                        }
                        else
                        {
                            break;
                        }
                    }

                    var malhaBrutaSec = CalcularMalhaBruta(pontoPartidaSec, leiturasPoligonalSec, estacoesOrigemSecAlinhadas, todasEstacoes);
                    poligonaisBrutasTotais.AddRange(malhaBrutaSec);

                    foreach (var p in malhaBrutaSec)
                    {
                        dicionarioBruto[p.Nome] = p;
                    }
                }

                // 4. Calcula os Erros de Fechamento Brutos da Poligonal Principal para amostragem prévia
                double perimetro = 0;
                foreach (var leitura in leiturasPoligonalPrin)
                {
                    perimetro += GeometriaTopograficaHelper.CalcularDistanciaHorizontal(leitura.DistanciaInclinada, leitura.AnguloVertical);
                }

                double erroFechamentoX = 0;
                double erroFechamentoY = 0;
                double erroFechamentoZ = 0;
                double erroLinearTotal = 0;
                double precisaoRelativa = 0;

                if (malhaBrutaPrincipal.Count > 1)
                {
                    var pontoFinalBruto = malhaBrutaPrincipal.Last();
                    if (principal.Metadados.TipoCenario == TipoCenarioPoligonal.Fechada)
                    {
                        erroFechamentoX = pontoFinalBruto.X - pontoPartida.X;
                        erroFechamentoY = pontoFinalBruto.Y - pontoPartida.Y;
                        erroFechamentoZ = pontoFinalBruto.Z - pontoPartida.Z;
                        erroLinearTotal = Math.Sqrt((erroFechamentoX * erroFechamentoX) + (erroFechamentoY * erroFechamentoY));
                        precisaoRelativa = perimetro > 0.0001 ? erroLinearTotal / perimetro : 0;
                    }
                    else if (principal.Metadados.TipoCenario == TipoCenarioPoligonal.Enquadrada && principal.Metadados.ChegadaX.HasValue)
                    {
                        erroFechamentoX = pontoFinalBruto.X - principal.Metadados.ChegadaX.GetValueOrDefault();
                        erroFechamentoY = pontoFinalBruto.Y - principal.Metadados.ChegadaY.GetValueOrDefault();
                        erroFechamentoZ = pontoFinalBruto.Z - principal.Metadados.ChegadaZ.GetValueOrDefault();
                        erroLinearTotal = Math.Sqrt((erroFechamentoX * erroFechamentoX) + (erroFechamentoY * erroFechamentoY));
                        precisaoRelativa = perimetro > 0.0001 ? erroLinearTotal / perimetro : 0;
                    }
                }

                var irradiacoesBrutas = OrquestrarCalculoIrradiacoes(poligonaisBrutasTotais, todasEstacoes, dicionarioBruto, azimuteInicialPrincipal);
                ClassificadorNomesRepetidos.ClassificarEAplicar(irradiacoesBrutas, (principal.Metadados.Tolerancias ?? ParametrosTolerancia.Padrao).LimiteNomeRepetidoEfetivoMetros);

                // Preenche os atributos brutos de cada ponto irradiado para auditoria visual
                foreach (var irr in irradiacoesBrutas)
                {
                    irr.XBruto = irr.X;
                    irr.YBruto = irr.Y;
                    irr.ZBruto = irr.Z;
                }

                return new ResultadoLevantamento
                {
                    PoligonalBruta = poligonaisBrutasTotais,
                    Poligonal = poligonaisBrutasTotais, // No esboço, a malha de desenho assume a malha bruta
                    Irradiacoes = irradiacoesBrutas,
                    ErroFechamentoX = erroFechamentoX,
                    ErroFechamentoY = erroFechamentoY,
                    ErroFechamentoZ = erroFechamentoZ,
                    ErroLinear = erroLinearTotal,
                    Precisao = precisaoRelativa,
                    Perimetro = perimetro,
                    TipoCenario = principal.Metadados.TipoCenario,
                    AprovadoNorma = false, // Indica estado pré-ajustamento
                    EhEsboco = true
                };
            }
            catch (DadosInsuficientesException ex)
            {
                // Falha controlada de domínio: dados de campo insuficientes ou sequência inválida.
                // Retorna esboço vazio com o alerta descritivo para exibição ao operador.
                return new ResultadoLevantamento
                {
                    AprovadoNorma = false,
                    EhEsboco = true,
                    Alertas = new[] { $"[ESBOÇO] Dado insuficiente: {ex.Message}" }
                };
            }
            // Exceções inesperadas do CLR (OutOfMemoryException, etc.) NÃO são capturadas:
            // deixamos propagar para não mascarar falhas críticas de infraestrutura (Fail-Fast).
        }

        private static List<(double DistanciaHorizontal, double Desnivel)> CalcularReducoesPoligonal(
            IReadOnlyList<LeituraEstacaoTotal> leiturasPoligonal,
            IReadOnlyList<Estacao> todasEstacoes)
        {
            var resultado = new List<(double, double)>(leiturasPoligonal.Count);
            foreach (var leitura in leiturasPoligonal)
            {
                double dhAv = GeometriaTopograficaHelper.CalcularDistanciaHorizontal(leitura.DistanciaInclinada, leitura.AnguloVertical);
                double dnAv = GeometriaTopograficaHelper.CalcularDesnivel(leitura.DistanciaInclinada, leitura.AnguloVertical, leitura.AlturaInstrumento, leitura.AlturaPrisma);

                var reInversa = ObterLeituraReReciproca(leitura, todasEstacoes);
                if (reInversa != null)
                {
                    double dhRe = GeometriaTopograficaHelper.CalcularDistanciaHorizontal(reInversa.DistanciaInclinada, reInversa.AnguloVertical);
                    double dnRe = GeometriaTopograficaHelper.CalcularDesnivel(reInversa.DistanciaInclinada, reInversa.AnguloVertical, reInversa.AlturaInstrumento, reInversa.AlturaPrisma);
                    resultado.Add(((dhAv + dhRe) * 0.5, (dnAv - dnRe) * 0.5));
                }
                else
                {
                    resultado.Add((dhAv, dnAv));
                }
            }
            return resultado;
        }

        private static LeituraEstacaoTotal? ObterLeituraReReciproca(LeituraEstacaoTotal vante, IReadOnlyList<Estacao> todasEstacoes)
        {
            if (string.IsNullOrWhiteSpace(vante.EstacaoOcupada) || string.IsNullOrWhiteSpace(vante.PontoVisado))
            {
                return null;
            }

            return todasEstacoes
                .Where(e => string.Equals(e.Nome, vante.PontoVisado, StringComparison.OrdinalIgnoreCase))
                .SelectMany(e => OrdenarLeiturasCronologicamente(e.Leituras))
                .LastOrDefault(l =>
                    EhLeituraRe(l) &&
                    l.DistanciaInclinada > 0.0 &&
                    string.Equals(l.PontoVisado, vante.EstacaoOcupada, StringComparison.OrdinalIgnoreCase));
        }

        private static List<PontoCoordenada> CalcularMalhaBruta(
            PontoCoordenada pontoPartida,
            List<LeituraEstacaoTotal> leiturasPoligonal,
            IReadOnlyList<Estacao?>? estacoesOrigem = null,
            IReadOnlyList<Estacao>? todasEstacoes = null,
            IReadOnlyList<(double DistanciaHorizontal, double Desnivel)>? reducoes = null,
            IReadOnlyList<double?>? angulosAdotados = null)
        {
            var poligonalBruta = new List<PontoCoordenada>
            {
                new PontoCoordenada
                {
                    Nome = pontoPartida.Nome,
                    X = pontoPartida.X,
                    Y = pontoPartida.Y,
                    Z = pontoPartida.Z,
                    EhPontoPoligonal = true,
                    AzimuteChegada = pontoPartida.AzimuteChegada
                }
            };

            double azimuteVigente = pontoPartida.AzimuteChegada;

            for (int i = 0; i < leiturasPoligonal.Count; i++)
            {
                var leitura = leiturasPoligonal[i];
                var estacaoOrigem = estacoesOrigem != null && i < estacoesOrigem.Count ? estacoesOrigem[i] : null;
                var leituraRe = ObterLeituraReAtiva(estacaoOrigem, leitura, todasEstacoes);
                double hzRe = leituraRe?.AnguloHorizontal ?? 0.0;
                double anguloHorizontalLiquido = angulosAdotados != null && i < angulosAdotados.Count && angulosAdotados[i] is double adotado
                    ? adotado
                    : GeometriaTopograficaHelper.Normalizar360(leitura.AnguloHorizontal - hzRe);

                var (dh, dn) = reducoes != null && i < reducoes.Count
                    ? reducoes[i]
                    : (GeometriaTopograficaHelper.CalcularDistanciaHorizontal(leitura.DistanciaInclinada, leitura.AnguloVertical),
                       GeometriaTopograficaHelper.CalcularDesnivel(leitura.DistanciaInclinada, leitura.AnguloVertical, leitura.AlturaInstrumento, leitura.AlturaPrisma));

                azimuteVigente = GeometriaTopograficaHelper.Normalizar360(azimuteVigente + anguloHorizontalLiquido);
                var (dx, dy) = GeometriaTopograficaHelper.CalcularProjecao(dh, azimuteVigente);

                var pontoAnterior = poligonalBruta[^1];
                poligonalBruta.Add(new PontoCoordenada
                {
                    Nome = leitura.PontoVisado,
                    X = pontoAnterior.X + dx,
                    Y = pontoAnterior.Y + dy,
                    Z = pontoAnterior.Z + dn,
                    EhPontoPoligonal = true,
                    AzimuteChegada = azimuteVigente
                });
                azimuteVigente = GeometriaTopograficaHelper.Normalizar360(azimuteVigente + 180);
            }
            return poligonalBruta;
        }

        private static List<LeituraEstacaoTotal> OrdenarLeiturasCronologicamente(IEnumerable<LeituraEstacaoTotal> leituras)
        {
            return leituras
                .Select((leitura, indice) => (leitura, indice))
                .OrderBy(item => item.leitura.OrdemArquivo)
                .ThenBy(item => item.indice)
                .Select(item => item.leitura)
                .ToList();
        }

        private static LeituraEstacaoTotal? ObterLeituraReAtiva(
            Estacao? estacaoOrigem,
            LeituraEstacaoTotal leituraVante,
            IReadOnlyList<Estacao>? todasEstacoes = null)
        {
            if (estacaoOrigem == null || estacaoOrigem.Leituras.Count == 0)
            {
                return null;
            }

            var ordenadas = OrdenarLeiturasCronologicamente(estacaoOrigem.Leituras);
            int indiceVante = ordenadas.FindIndex(r => ReferenceEquals(r, leituraVante) || r.Id == leituraVante.Id);
            if (indiceVante > 0)
            {
                var anteriores = ordenadas.Take(indiceVante).ToList();
                if (!string.IsNullOrWhiteSpace(leituraVante.SetupId))
                {
                    var reSetup = anteriores.LastOrDefault(r => r.SetupId == leituraVante.SetupId && EhLeituraRe(r));
                    if (reSetup != null)
                    {
                        return reSetup;
                    }

                    var reSemSetup = anteriores.LastOrDefault(r => string.IsNullOrWhiteSpace(r.SetupId) && EhLeituraRe(r));
                    if (reSemSetup != null)
                    {
                        return reSemSetup;
                    }
                }
                else
                {
                    var reLocal = anteriores.LastOrDefault(EhLeituraRe);
                    if (reLocal != null)
                    {
                        return reLocal;
                    }
                }
            }

            if (todasEstacoes != null)
            {
                int idxEstacao = -1;
                for (int k = 0; k < todasEstacoes.Count; k++)
                {
                    if (ReferenceEquals(todasEstacoes[k], estacaoOrigem))
                    {
                        idxEstacao = k;
                        break;
                    }
                }

                for (int k = idxEstacao - 1; k >= 0; k--)
                {
                    var anterior = todasEstacoes[k];
                    if (!string.Equals(anterior.Nome, estacaoOrigem.Nome, StringComparison.OrdinalIgnoreCase) ||
                        Math.Abs(anterior.AlturaInstrumento - estacaoOrigem.AlturaInstrumento) > 1e-6)
                    {
                        break;
                    }

                    var ordenadasAnterior = OrdenarLeiturasCronologicamente(anterior.Leituras);
                    var reAnterior = !string.IsNullOrWhiteSpace(leituraVante.SetupId)
                        ? ordenadasAnterior.LastOrDefault(r => (r.SetupId == leituraVante.SetupId || string.IsNullOrWhiteSpace(r.SetupId)) && EhLeituraRe(r))
                        : ordenadasAnterior.LastOrDefault(EhLeituraRe);
                    if (reAnterior != null)
                    {
                        return reAnterior;
                    }
                }
            }

            return null;
        }

        private static (double AnguloFechamento, bool PossuiVisadaFechamentoExterna) ResolverFechamentoAngular(
            MetadadosCenario metadadosAtuais,
            PontoCoordenada pontoPartida,
            IReadOnlyList<string> sequenciaEstacoes,
            IReadOnlyList<LeituraEstacaoTotal> leiturasPoligonal,
            IReadOnlyList<Estacao?> estacoesOrigem,
            List<Estacao> todasEstacoes,
            List<LeituraEstacaoTotal> todasLeituras)
        {
            if (metadadosAtuais.TipoCenario == TipoCenarioPoligonal.Enquadrada ||
                (metadadosAtuais.TipoCenario == TipoCenarioPoligonal.VerificacaoLinhaBase &&
                 sequenciaEstacoes.Count >= 2 &&
                 !string.Equals(sequenciaEstacoes[0], sequenciaEstacoes[^1], StringComparison.OrdinalIgnoreCase)))
            {
                return (CalcularAnguloFechamentoEnquadrada(sequenciaEstacoes, leiturasPoligonal, todasEstacoes), false);
            }

            var leituraVanteInicial = leiturasPoligonal.FirstOrDefault();
            var estacaoPartida = estacoesOrigem.FirstOrDefault();
            string nomeEstacaoInicial = !string.IsNullOrWhiteSpace(leituraVanteInicial?.EstacaoOcupada)
                ? leituraVanteInicial.EstacaoOcupada
                : pontoPartida.Nome;

            var reInicial = (leituraVanteInicial != null
                    ? ObterLeituraReAtiva(estacaoPartida, leituraVanteInicial, todasEstacoes)
                    : null)
                ?? todasLeituras.FirstOrDefault(r => string.Equals(r.EstacaoOcupada, nomeEstacaoInicial, StringComparison.OrdinalIgnoreCase) && r.Tipo == TipoLeitura.Re)
                ?? todasLeituras.FirstOrDefault(r => string.Equals(r.EstacaoOcupada, nomeEstacaoInicial, StringComparison.OrdinalIgnoreCase) && EhLeituraRe(r))
                ?? todasEstacoes.FirstOrDefault(e => string.Equals(e.Nome, nomeEstacaoInicial, StringComparison.OrdinalIgnoreCase))?.Leituras.FirstOrDefault(EhLeituraRe);

            string? nomePontoReInicial = !string.IsNullOrWhiteSpace(reInicial?.PontoVisado)
                ? reInicial.PontoVisado
                : metadadosAtuais.NomeRe;

            if (string.IsNullOrWhiteSpace(nomePontoReInicial))
            {
                return (0.0, false);
            }

            string penultimaEstacao = leiturasPoligonal.LastOrDefault()?.EstacaoOcupada
                ?? (sequenciaEstacoes.Count >= 2 ? sequenciaEstacoes[^2] : string.Empty);

            int idxEstacaoPartida = estacaoPartida != null ? todasEstacoes.IndexOf(estacaoPartida) : -1;
            int ordemVanteInicial = leituraVanteInicial?.OrdemArquivo ?? 0;

            var sessoesReocupacao = todasEstacoes
                .Select((estacao, idx) => (estacao, idx))
                .Where(item =>
                    !ReferenceEquals(item.estacao, estacaoPartida) &&
                    item.estacao.Leituras.Count > 0 &&
                    string.Equals(item.estacao.Nome, nomeEstacaoInicial, StringComparison.OrdinalIgnoreCase) &&
                    (ordemVanteInicial > 0
                        ? item.estacao.Leituras.Any(r => r.OrdemArquivo > ordemVanteInicial || (r.OrdemArquivo <= 0 && item.idx > idxEstacaoPartida))
                        : (idxEstacaoPartida < 0 || item.idx > idxEstacaoPartida)))
                .Select(item => item.estacao)
                .ToList();

            LeituraEstacaoTotal? leituraFechamento = null;
            LeituraEstacaoTotal? leituraReSessao = null;

            var candidatasPorSessao = sessoesReocupacao
                .AsEnumerable()
                .Reverse()
                .Select(sessao => OrdenarLeiturasCronologicamente(sessao.Leituras)
                    .Where(r =>
                        (reInicial == null || (!ReferenceEquals(r, reInicial) && r.Id != reInicial.Id)) &&
                        !EhLeituraRe(r) &&
                        r.Tipo != TipoLeitura.Auxiliar &&
                        !string.Equals(r.Purpose, "check", StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(r.PontoVisado, nomePontoReInicial, StringComparison.OrdinalIgnoreCase) &&
                        (ordemVanteInicial <= 0 || r.OrdemArquivo <= 0 || r.OrdemArquivo > ordemVanteInicial))
                    .ToList())
                .ToList();

            foreach (var candidatas in candidatasPorSessao)
            {
                var fechamentoExplicito = candidatas.LastOrDefault(EhLeituraVanteFechamento);
                if (fechamentoExplicito != null)
                {
                    leituraFechamento = fechamentoExplicito;
                    leituraReSessao = ObterLeituraReSessaoFechamento(
                        leituraFechamento,
                        nomeEstacaoInicial,
                        nomePontoReInicial,
                        penultimaEstacao,
                        todasEstacoes,
                        todasLeituras);
                    break;
                }
            }

            if (leituraFechamento == null)
            {
                foreach (var candidatas in candidatasPorSessao)
                {
                    var fechamentoImplicito = candidatas.LastOrDefault();
                    if (fechamentoImplicito != null)
                    {
                        var reImplicita = ObterLeituraReSessaoFechamento(
                            fechamentoImplicito,
                            nomeEstacaoInicial,
                            nomePontoReInicial,
                            penultimaEstacao,
                            todasEstacoes,
                            todasLeituras);
                        if (reImplicita != null)
                        {
                            leituraFechamento = fechamentoImplicito;
                            leituraReSessao = reImplicita;
                            break;
                        }
                    }
                }
            }

            if (leituraFechamento == null && estacaoPartida != null)
            {
                var ordenadasPartida = OrdenarLeiturasCronologicamente(estacaoPartida.Leituras);
                int idxVantePartida = leituraVanteInicial != null
                    ? ordenadasPartida.FindIndex(r => ReferenceEquals(r, leituraVanteInicial) || r.Id == leituraVanteInicial.Id)
                    : -1;

                leituraFechamento = ordenadasPartida
                    .Where((r, idx) =>
                        idx > idxVantePartida &&
                        (reInicial == null || (!ReferenceEquals(r, reInicial) && r.Id != reInicial.Id)) &&
                        !EhLeituraRe(r) &&
                        string.Equals(r.PontoVisado, nomePontoReInicial, StringComparison.OrdinalIgnoreCase) &&
                        EhLeituraVanteFechamento(r))
                    .LastOrDefault();

                if (leituraFechamento != null)
                {
                    leituraReSessao = ObterLeituraReSessaoFechamento(
                        leituraFechamento,
                        nomeEstacaoInicial,
                        nomePontoReInicial,
                        penultimaEstacao,
                        todasEstacoes,
                        todasLeituras);
                }
            }

            if (leituraFechamento == null)
            {
                return (0.0, false);
            }

            double hzRe = leituraReSessao?.AnguloHorizontal ?? 0.0;
            return (GeometriaTopograficaHelper.Normalizar360(leituraFechamento.AnguloHorizontal - hzRe), true);
        }

        private static double CalcularAnguloFechamentoEnquadrada(
            IReadOnlyList<string> sequenciaEstacoes,
            IReadOnlyList<LeituraEstacaoTotal> leiturasPoligonal,
            List<Estacao> todasEstacoes)
        {
            if (sequenciaEstacoes.Count < 2)
            {
                return 0.0;
            }

            string nomeEstacaoChegada = sequenciaEstacoes[^1];
            string penultimaEstacao = leiturasPoligonal.LastOrDefault()?.EstacaoOcupada
                ?? sequenciaEstacoes[^2];

            Estacao? estacaoChegada = null;
            List<LeituraEstacaoTotal>? ordenadasChegada = null;
            LeituraEstacaoTotal? leituraFechamento = null;

            foreach (var estacao in Enumerable.Reverse(todasEstacoes))
            {
                if (!string.Equals(estacao.Nome, nomeEstacaoChegada, StringComparison.OrdinalIgnoreCase) ||
                    estacao.Leituras.Count == 0)
                {
                    continue;
                }

                var ordenadas = OrdenarLeiturasCronologicamente(estacao.Leituras);
                var candidata = ordenadas.LastOrDefault(l =>
                    !EhLeituraRe(l) &&
                    !string.Equals(l.Purpose, "check", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(l.PontoVisado, penultimaEstacao, StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(l.PontoVisado, nomeEstacaoChegada, StringComparison.OrdinalIgnoreCase) &&
                    EhLeituraVanteFechamento(l));

                if (candidata != null)
                {
                    estacaoChegada = estacao;
                    ordenadasChegada = ordenadas;
                    leituraFechamento = candidata;
                    break;
                }
            }

            if (estacaoChegada == null || ordenadasChegada == null || leituraFechamento == null)
            {
                return 0.0;
            }

            int idxFechamento = ordenadasChegada.FindIndex(r => ReferenceEquals(r, leituraFechamento) || r.Id == leituraFechamento.Id);
            LeituraEstacaoTotal? leituraRe = null;

            if (idxFechamento > 0)
            {
                var candidatas = ordenadasChegada.Take(idxFechamento).ToList();
                if (!string.IsNullOrWhiteSpace(leituraFechamento.SetupId))
                {
                    leituraRe = SelecionarUltimaReFechamento(
                        candidatas.Where(r => r.SetupId == leituraFechamento.SetupId).ToList(),
                        penultimaEstacao)
                        ?? SelecionarUltimaReFechamento(
                            candidatas.Where(r => string.IsNullOrWhiteSpace(r.SetupId)).ToList(),
                            penultimaEstacao);
                }
                else
                {
                    leituraRe = SelecionarUltimaReFechamento(candidatas, penultimaEstacao);
                }
            }

            if (leituraRe == null)
            {
                leituraRe = BuscarReEmBlocosConsecutivosAnteriores(
                    estacaoChegada,
                    leituraFechamento,
                    penultimaEstacao,
                    excluirPonto: null,
                    todasEstacoes);
            }

            double hzRe = leituraRe?.AnguloHorizontal ?? 0.0;
            return GeometriaTopograficaHelper.Normalizar360(leituraFechamento.AnguloHorizontal - hzRe);
        }

        private static bool EhLeituraVanteFechamento(LeituraEstacaoTotal r)
        {
            return r.Tipo == TipoLeitura.Poligonal ||
                   string.Equals(r.Purpose, "vante", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(r.Purpose, "fechamento", StringComparison.OrdinalIgnoreCase);
        }

        private static bool EhLeituraRe(LeituraEstacaoTotal r)
        {
            return r.Tipo == TipoLeitura.Re ||
                   r.Tipo == TipoLeitura.ReLocal ||
                   string.Equals(r.Purpose, "re", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(r.Purpose, "ré", StringComparison.OrdinalIgnoreCase);
        }

        private static LeituraEstacaoTotal? ObterLeituraReSessaoFechamento(
            LeituraEstacaoTotal leituraFechamento,
            string nomeEstacaoInicial,
            string nomePontoReInicial,
            string penultimaEstacao,
            List<Estacao> todasEstacoes,
            List<LeituraEstacaoTotal> todasLeituras)
        {
            var estacaoFechamento = todasEstacoes.LastOrDefault(e =>
                e.Leituras.Any(l => l.Id == leituraFechamento.Id || ReferenceEquals(l, leituraFechamento)));

            IEnumerable<LeituraEstacaoTotal> fonteSessao = estacaoFechamento != null
                ? estacaoFechamento.Leituras
                : todasLeituras.Where(r =>
                    string.Equals(r.EstacaoOcupada, nomeEstacaoInicial, StringComparison.OrdinalIgnoreCase) ||
                    todasEstacoes.Any(e => string.Equals(e.Nome, nomeEstacaoInicial, StringComparison.OrdinalIgnoreCase) && e.Leituras.Contains(r)));

            var ordenadas = OrdenarLeiturasCronologicamente(fonteSessao);
            int indiceFechamento = ordenadas.FindIndex(r => ReferenceEquals(r, leituraFechamento) || r.Id == leituraFechamento.Id);

            bool excluirReInicial = !string.Equals(nomePontoReInicial, penultimaEstacao, StringComparison.OrdinalIgnoreCase);

            if (indiceFechamento > 0)
            {
                var candidatas = ordenadas
                    .Take(indiceFechamento)
                    .Where(r => !excluirReInicial || !string.Equals(r.PontoVisado, nomePontoReInicial, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                if (!string.IsNullOrWhiteSpace(leituraFechamento.SetupId))
                {
                    var candidatasSetup = candidatas.Where(r => r.SetupId == leituraFechamento.SetupId).ToList();
                    var reSetup = SelecionarUltimaReFechamento(candidatasSetup, penultimaEstacao);
                    if (reSetup != null)
                    {
                        return reSetup;
                    }

                    var candidatasSemSetup = candidatas.Where(r => string.IsNullOrWhiteSpace(r.SetupId)).ToList();
                    var reSemSetup = SelecionarUltimaReFechamento(candidatasSemSetup, penultimaEstacao);
                    if (reSemSetup != null)
                    {
                        return reSemSetup;
                    }
                }
                else
                {
                    var reNaSessao = SelecionarUltimaReFechamento(candidatas, penultimaEstacao);
                    if (reNaSessao != null)
                    {
                        return reNaSessao;
                    }
                }
            }

            if (estacaoFechamento != null)
            {
                var reBlocoAnterior = BuscarReEmBlocosConsecutivosAnteriores(
                    estacaoFechamento,
                    leituraFechamento,
                    penultimaEstacao,
                    excluirReInicial ? nomePontoReInicial : null,
                    todasEstacoes);
                if (reBlocoAnterior != null)
                {
                    return reBlocoAnterior;
                }
            }

            if (!string.IsNullOrWhiteSpace(leituraFechamento.SetupId))
            {
                var ordenadasGlobal = OrdenarLeiturasCronologicamente(todasLeituras);
                int idxGlobal = ordenadasGlobal.FindIndex(r => ReferenceEquals(r, leituraFechamento) || r.Id == leituraFechamento.Id);
                if (idxGlobal > 0)
                {
                    var candidatasGlobalSetup = ordenadasGlobal
                        .Take(idxGlobal)
                        .Where(r => r.SetupId == leituraFechamento.SetupId &&
                                    (!excluirReInicial || !string.Equals(r.PontoVisado, nomePontoReInicial, StringComparison.OrdinalIgnoreCase)))
                        .ToList();
                    var reGlobalSetup = SelecionarUltimaReFechamento(candidatasGlobalSetup, penultimaEstacao);
                    if (reGlobalSetup != null)
                    {
                        return reGlobalSetup;
                    }
                }
            }

            return null;
        }

        private static LeituraEstacaoTotal? BuscarReEmBlocosConsecutivosAnteriores(
            Estacao estacaoReferencia,
            LeituraEstacaoTotal leituraAlvo,
            string penultimaEstacao,
            string? excluirPonto,
            IReadOnlyList<Estacao> todasEstacoes)
        {
            int idxEstacao = -1;
            for (int k = 0; k < todasEstacoes.Count; k++)
            {
                if (ReferenceEquals(todasEstacoes[k], estacaoReferencia))
                {
                    idxEstacao = k;
                    break;
                }
            }

            for (int k = idxEstacao - 1; k >= 0; k--)
            {
                var anterior = todasEstacoes[k];
                if (!string.Equals(anterior.Nome, estacaoReferencia.Nome, StringComparison.OrdinalIgnoreCase) ||
                    Math.Abs(anterior.AlturaInstrumento - estacaoReferencia.AlturaInstrumento) > 1e-6)
                {
                    break;
                }

                var ordenadas = OrdenarLeiturasCronologicamente(anterior.Leituras)
                    .Where(r => string.IsNullOrWhiteSpace(excluirPonto) || !string.Equals(r.PontoVisado, excluirPonto, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                if (!string.IsNullOrWhiteSpace(leituraAlvo.SetupId))
                {
                    var reSetup = SelecionarUltimaReFechamento(
                        ordenadas.Where(r => r.SetupId == leituraAlvo.SetupId).ToList(),
                        penultimaEstacao)
                        ?? SelecionarUltimaReFechamento(
                            ordenadas.Where(r => string.IsNullOrWhiteSpace(r.SetupId)).ToList(),
                            penultimaEstacao);
                    if (reSetup != null)
                    {
                        return reSetup;
                    }
                }
                else
                {
                    var reBloco = SelecionarUltimaReFechamento(ordenadas, penultimaEstacao);
                    if (reBloco != null)
                    {
                        return reBloco;
                    }
                }
            }

            return null;
        }

        private static LeituraEstacaoTotal? SelecionarUltimaReFechamento(
            IReadOnlyList<LeituraEstacaoTotal> candidatas,
            string penultimaEstacao)
        {
            var reExplicita = candidatas.LastOrDefault(EhLeituraRe);
            if (reExplicita != null)
            {
                return reExplicita;
            }

            if (string.IsNullOrEmpty(penultimaEstacao))
            {
                return null;
            }

            return candidatas.LastOrDefault(r =>
                string.Equals(r.PontoVisado, penultimaEstacao, StringComparison.OrdinalIgnoreCase) &&
                r.Tipo != TipoLeitura.Poligonal &&
                !string.Equals(r.Purpose, "vante", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(r.Purpose, "check", StringComparison.OrdinalIgnoreCase));
        }
    }
}

