using System;
using System.Collections.Generic;
using TopoGente.Core.Entities;
using TopoGente.Core.Entities.Pericia;
using TopoGente.Core.Utilities;

namespace TopoGente.Core.Strategies
{
    public sealed class CompensacaoEnquadradaStrategy : ICompensacaoPoligonalStrategy
    {
        private const double PrecisaoEquipamentoSegundos = 5.0;
        private const double AngularEpsilonGraus = 1e-10;
        private const double PrecisaoRelativaEpsilon = 1e-12;

        public ResultadoCompensacaoDTO Compensar(CompensacaoPoligonalInputDTO entrada)
        {
            if (entrada.Leituras == null || entrada.Leituras.Count == 0)
            {
                return new ResultadoCompensacaoDTO
                {
                    AprovadoNorma = false,
                    AlertaReprovacao = "Nenhuma leitura fornecida. Compensação não realizada.",
                    PoligonalCompensada = new List<PontoCoordenada> { entrada.PontoPartida },
                    Memorial = new MemorialRastreabilidadePericial
                    {
                        Ajustamento = new MemoriaAjustamentoDto
                        {
                            Tipo = TipoEstrategiaAjustamento.SemAjustamento,
                            AngularAprovado = false,
                            LinearAprovado = false,
                            AltimetricoAprovado = false
                        }
                    }
                };
            }

            var pontoChegada = ObterPontoChegada(entrada);
            if (pontoChegada == null)
            {
                return new ResultadoCompensacaoDTO
                {
                    AprovadoNorma = false,
                    AlertaReprovacao = "Poligonal enquadrada exige coordenadas de chegada (X, Y, Z).",
                    PoligonalCompensada = new List<PontoCoordenada> { entrada.PontoPartida },
                    Memorial = new MemorialRastreabilidadePericial
                    {
                        Ajustamento = new MemoriaAjustamentoDto
                        {
                            Tipo = TipoEstrategiaAjustamento.SemAjustamento,
                            AngularAprovado = false,
                            LinearAprovado = false,
                            AltimetricoAprovado = false
                        }
                    }
                };
            }

            var poligonalBruta = entrada.PoligonalBruta;
            if (poligonalBruta == null || poligonalBruta.Count == 0)
            {
                return new ResultadoCompensacaoDTO
                {
                    AprovadoNorma = false,
                    AlertaReprovacao = "Poligonal bruta ausente. Compensação não realizada.",
                    PoligonalCompensada = new List<PontoCoordenada> { entrada.PontoPartida },
                    Memorial = new MemorialRastreabilidadePericial
                    {
                        Ajustamento = new MemoriaAjustamentoDto
                        {
                            Tipo = TipoEstrategiaAjustamento.SemAjustamento,
                            AngularAprovado = false,
                            LinearAprovado = false,
                            AltimetricoAprovado = false
                        }
                    }
                };
            }

            int nEstacoes = entrada.Leituras.Count;
            double erroAngular = CalcularErroAngularEnquadrada(entrada);
            var tolerancias = entrada.Tolerancias ?? ParametrosTolerancia.Padrao;
            double toleranciaGraus = tolerancias.CalcularToleranciaAngularGraus(nEstacoes);

            if (Ultrapassa(Math.Abs(erroAngular), toleranciaGraus, AngularEpsilonGraus))
            {
                double erroXAngular = poligonalBruta[^1].X - pontoChegada.X;
                double erroYAngular = poligonalBruta[^1].Y - pontoChegada.Y;
                double erroLinearAngular = Math.Sqrt((erroXAngular * erroXAngular) + (erroYAngular * erroYAngular));

                var memorialLances = CriarMemorialLances(entrada);
                var rateiosNulos = CriarRateioNulo(entrada);
                var memoriaAjuste = CriarMemoriaAjustamento(
                    TipoEstrategiaAjustamento.PoligonalEnquadrada,
                    erroAngular,
                    erroLinearAngular,
                    0,
                    0,
                    nEstacoes,
                    memorialLances.PerimetroTotal,
                    tolerancias,
                    rateiosNulos,
                    aprovadoGeral: false);

                return new ResultadoCompensacaoDTO
                {
                    ErroAngular = erroAngular,
                    ErroX = erroXAngular,
                    ErroY = erroYAngular,
                    ErroLinearTotal = erroLinearAngular,
                    PrecisaoRelativa = 0,
                    ErroAltimetrico = 0,
                    AprovadoNorma = false,
                    AlertaReprovacao = $"Erro de fechamento angular ({Math.Abs(erroAngular) * 3600.0:F1}\") acima da tolerância ({toleranciaGraus * 3600.0:F1}\"): poligonal não compensada.",
                    PoligonalCompensada = poligonalBruta,
                    Memorial = new MemorialRastreabilidadePericial
                    {
                        Lances = memorialLances,
                        Ajustamento = memoriaAjuste
                    }
                };
            }

            double[] azimutesCompensados = CalcularAzimutesCompensados(poligonalBruta, erroAngular, nEstacoes);
            var elementos = CalcularElementos(entrada, azimutesCompensados);

            double xFinal = entrada.PontoPartida.X + Somar(elementos.DeltaX);
            double yFinal = entrada.PontoPartida.Y + Somar(elementos.DeltaY);
            double zFinal = entrada.PontoPartida.Z + elementos.SomaDesnivel;

            double erroX = xFinal - pontoChegada.X;
            double erroY = yFinal - pontoChegada.Y;
            double erroAltimetrico = zFinal - pontoChegada.Z;
            double erroLinearTotal = Math.Sqrt((erroX * erroX) + (erroY * erroY));
            double precisaoRelativa = elementos.PerimetroTotal > 0.0001 ? erroLinearTotal / elementos.PerimetroTotal : 0;

            if (!tolerancias.AvaliarConformidadeLinear(erroLinearTotal, elementos.PerimetroTotal).AprovadoGeral)
            {
                var memorialLances = CriarMemorialLances(entrada, elementos);
                var rateiosNulos = CriarRateioNulo(entrada);
                var memoriaAjuste = CriarMemoriaAjustamento(
                    TipoEstrategiaAjustamento.PoligonalEnquadrada,
                    erroAngular,
                    erroLinearTotal,
                    erroAltimetrico,
                    precisaoRelativa,
                    nEstacoes,
                    elementos.PerimetroTotal,
                    tolerancias,
                    rateiosNulos,
                    aprovadoGeral: false);

                var dtoReprovado = ReprovarPorPrecisaoLinear(erroAngular, erroX, erroY, erroLinearTotal, precisaoRelativa, erroAltimetrico, poligonalBruta, tolerancias);
                dtoReprovado.Memorial = new MemorialRastreabilidadePericial
                {
                    Lances = memorialLances,
                    Ajustamento = memoriaAjuste
                };
                return dtoReprovado;
            }

            // Mesma regra da poligonal fechada: altimetria (5.5.3 / Tabela 6) julgada à parte da
            // planimetria (5.6.5). Reprovada, a planimetria aprovada é compensada e o erro altimétrico
            // não é distribuído (5.6.4): as cotas ficam brutas.
            double toleranciaAltimetrica = tolerancias.CalcularToleranciaAltimetricaMetros(elementos.PerimetroTotal);
            bool altimetricoExcedido = !tolerancias.AvaliarConformidadeAltimetrica(erroAltimetrico, elementos.PerimetroTotal);
            double erroAltimetricoDistribuido = altimetricoExcedido ? 0.0 : erroAltimetrico;

            var poligonalCompensada = ConstruirPoligonalCompensada(entrada, azimutesCompensados, elementos, erroX, erroY, erroAltimetricoDistribuido);
            var memorialLancesAprovado = CriarMemorialLances(entrada, elementos);
            var rateiosAprovados = CriarRateioVertices(entrada, poligonalCompensada, elementos, erroX, erroY, erroAltimetricoDistribuido);
            var memoriaAjusteAprovado = CriarMemoriaAjustamento(
                TipoEstrategiaAjustamento.PoligonalEnquadrada,
                erroAngular,
                erroLinearTotal,
                erroAltimetrico,
                precisaoRelativa,
                nEstacoes,
                elementos.PerimetroTotal,
                tolerancias,
                rateiosAprovados,
                aprovadoGeral: true);

            return new ResultadoCompensacaoDTO
            {
                ErroAngular = erroAngular,
                ErroX = erroX,
                ErroY = erroY,
                ErroLinearTotal = erroLinearTotal,
                PrecisaoRelativa = precisaoRelativa,
                ErroAltimetrico = erroAltimetrico,
                AprovadoNorma = !altimetricoExcedido,
                AlertaReprovacao = altimetricoExcedido
                    ? $"Erro de fechamento altimétrico ({Math.Abs(erroAltimetrico) * 1000.0:F1} mm) acima da tolerância ({toleranciaAltimetrica * 1000.0:F1} mm): " +
                      "planimetria compensada; cotas não compensadas."
                    : string.Empty,
                PoligonalCompensada = poligonalCompensada,
                Memorial = new MemorialRastreabilidadePericial
                {
                    Lances = memorialLancesAprovado,
                    Ajustamento = memoriaAjusteAprovado
                }
            };
        }

        private static PontoCoordenada? ObterPontoChegada(CompensacaoPoligonalInputDTO entrada)
        {
            if (entrada.Metadados.ChegadaX is not null &&
                entrada.Metadados.ChegadaY is not null &&
                entrada.Metadados.ChegadaZ is not null)
            {
                return new PontoCoordenada
                {
                    Nome = entrada.Metadados.NomeChegada ?? entrada.PontoChegada.Nome,
                    X = entrada.Metadados.ChegadaX.Value,
                    Y = entrada.Metadados.ChegadaY.Value,
                    Z = entrada.Metadados.ChegadaZ.Value,
                    EhPontoPoligonal = true
                };
            }

            bool metadadosDeclararamChegada =
                entrada.Metadados.ChegadaX is not null ||
                entrada.Metadados.ChegadaY is not null ||
                entrada.Metadados.ChegadaZ is not null ||
                !string.IsNullOrWhiteSpace(entrada.Metadados.NomeChegada);

            return metadadosDeclararamChegada ? null : entrada.PontoChegada;
        }

        private static double CalcularErroAngularEnquadrada(CompensacaoPoligonalInputDTO entrada)
        {
            double azimuteCalculadoFinal = entrada.PoligonalBruta[^1].AzimuteChegada;
            double azimuteCalculadoChegada = GeometriaTopograficaHelper.Normalizar360(
                GeometriaTopograficaHelper.Normalizar360(azimuteCalculadoFinal + 180) + entrada.AnguloFechamento);

            return GeometriaTopograficaHelper.NormalizarErroAngular(
                azimuteCalculadoChegada - entrada.AzimuteChegada.GetValueOrDefault());
        }

        private static double[] CalcularAzimutesCompensados(List<PontoCoordenada> poligonalBruta, double erroAngular, int nEstacoes)
        {
            double correcaoAngularUnitaria = -erroAngular / nEstacoes;
            var azimutesCompensados = new double[nEstacoes];

            for (int i = 0; i < nEstacoes; i++)
            {
                double azimuteCalculado = poligonalBruta[i + 1].AzimuteChegada;
                azimutesCompensados[i] = GeometriaTopograficaHelper.Normalizar360(azimuteCalculado + ((i + 1) * correcaoAngularUnitaria));
            }

            return azimutesCompensados;
        }

        /// <summary>
        /// Reduz cada lance a distância horizontal e desnível. Quando o processador fornece as reduções
        /// recíprocas (média vante/ré), elas são usadas, como na poligonal fechada: a média cancela o erro
        /// de índice vertical e, em boa parte, curvatura e refração (NBR 13133:2021, 5.5.3.1).
        /// </summary>
        private static ElementosPoligonal CalcularElementos(CompensacaoPoligonalInputDTO entrada, double[] azimutesCompensados)
        {
            var leituras = entrada.Leituras;
            int nEstacoes = leituras.Count;
            var deltaX = new double[nEstacoes];
            var deltaY = new double[nEstacoes];
            var distanciasHorizontais = new double[nEstacoes];
            var desniveis = new double[nEstacoes];
            double perimetroTotal = 0;
            double somaDesnivel = 0;

            for (int i = 0; i < nEstacoes; i++)
            {
                var leitura = leituras[i];
                var (dh, dn) = entrada.ReducoesReciprocas != null && i < entrada.ReducoesReciprocas.Count
                    ? entrada.ReducoesReciprocas[i]
                    : (GeometriaTopograficaHelper.CalcularDistanciaHorizontal(leitura.DistanciaInclinada, leitura.AnguloVertical),
                       GeometriaTopograficaHelper.CalcularDesnivel(leitura.DistanciaInclinada, leitura.AnguloVertical, leitura.AlturaInstrumento, leitura.AlturaPrisma));

                distanciasHorizontais[i] = dh;
                desniveis[i] = dn;
                perimetroTotal += dh;
                somaDesnivel += dn;

                var (dx, dy) = GeometriaTopograficaHelper.CalcularProjecao(dh, azimutesCompensados[i]);
                deltaX[i] = dx;
                deltaY[i] = dy;
            }

            return new ElementosPoligonal(deltaX, deltaY, distanciasHorizontais, desniveis, perimetroTotal, somaDesnivel);
        }

        private static List<PontoCoordenada> ConstruirPoligonalCompensada(
            CompensacaoPoligonalInputDTO entrada,
            double[] azimutesCompensados,
            ElementosPoligonal elementos,
            double erroX,
            double erroY,
            double erroAltimetrico)
        {
            var poligonalCompensada = new List<PontoCoordenada>
            {
                new PontoCoordenada
                {
                    Nome = entrada.PontoPartida.Nome,
                    X = entrada.PontoPartida.X,
                    Y = entrada.PontoPartida.Y,
                    Z = entrada.PontoPartida.Z,
                    EhPontoPoligonal = true,
                    AzimuteChegada = entrada.AzimuteInicial
                }
            };

            double xAtual = entrada.PontoPartida.X;
            double yAtual = entrada.PontoPartida.Y;
            double zAtual = entrada.PontoPartida.Z;

            for (int j = 0; j < entrada.Leituras.Count; j++)
            {
                var (dxCompensado, dyCompensado) = CompensarPlanimetriaBowditch(
                    elementos.DeltaX[j],
                    elementos.DeltaY[j],
                    elementos.DistanciasHorizontais[j],
                    erroX,
                    erroY,
                    elementos.PerimetroTotal);

                double dzCompensado = CompensarAltimetriaProporcional(
                    elementos.Desniveis[j],
                    elementos.DistanciasHorizontais[j],
                    erroAltimetrico,
                    elementos.PerimetroTotal,
                    entrada.Leituras.Count);

                xAtual += dxCompensado;
                yAtual += dyCompensado;
                zAtual += dzCompensado;

                poligonalCompensada.Add(new PontoCoordenada
                {
                    Nome = entrada.Leituras[j].PontoVisado,
                    X = xAtual,
                    Y = yAtual,
                    Z = zAtual,
                    EhPontoPoligonal = true,
                    AzimuteChegada = azimutesCompensados[j]
                });
            }

            return poligonalCompensada;
        }

        private static (double dxCompensado, double dyCompensado) CompensarPlanimetriaBowditch(
            double deltaX,
            double deltaY,
            double distanciaHorizontal,
            double erroX,
            double erroY,
            double perimetroTotal)
        {
            if (perimetroTotal <= 0)
            {
                return (deltaX, deltaY);
            }

            double fator = distanciaHorizontal / perimetroTotal;
            return (deltaX - (erroX * fator), deltaY - (erroY * fator));
        }

        /// <summary>
        /// Erro altimétrico distribuído proporcionalmente à distância horizontal do lance, a mesma regra da poligonal
        /// fechada. A NBR 13133:2021 não fixa o método para o nivelamento trigonométrico (5.5.3); o critério vem do
        /// 5.5.2.12 (nivelamento geométrico), por analogia, e o 5.6.4 admite qualquer método. Perímetro nulo: divisão igual por lance.
        /// </summary>
        private static double CompensarAltimetriaProporcional(
            double desnivel, double distanciaHorizontal, double erroAltimetrico, double perimetroTotal, int nEstacoes)
        {
            double fator = perimetroTotal > 0 ? (distanciaHorizontal / perimetroTotal) : (1.0 / nEstacoes);
            return desnivel - (erroAltimetrico * fator);
        }

        private static ResultadoCompensacaoDTO ReprovarPorPrecisaoLinear(
            double erroAngular,
            double erroX,
            double erroY,
            double erroLinearTotal,
            double precisaoRelativa,
            double erroAltimetrico,
            List<PontoCoordenada> poligonalBruta,
            ParametrosTolerancia tolerancias)
        {
            double denominadorPrecisao = precisaoRelativa > 0 ? (1.0 / precisaoRelativa) : 0.0;
            double denominadorArredondado = Math.Round(denominadorPrecisao, 0, MidpointRounding.AwayFromZero);
            return new ResultadoCompensacaoDTO
            {
                ErroAngular = erroAngular,
                ErroX = erroX,
                ErroY = erroY,
                ErroLinearTotal = erroLinearTotal,
                PrecisaoRelativa = precisaoRelativa,
                ErroAltimetrico = erroAltimetrico,
                AprovadoNorma = false,
                AlertaReprovacao = $"Erro de fechamento linear ({erroLinearTotal * 1000.0:F1} mm, precisão 1:{denominadorArredondado}) acima da tolerância (precisão mínima 1:{tolerancias.DenominadorPrecisaoLinear}): poligonal não compensada.",
                PoligonalCompensada = poligonalBruta
            };
        }

        private static MemorialLancesDto CriarMemorialLances(
            CompensacaoPoligonalInputDTO entrada,
            ElementosPoligonal? elementos = null)
        {
            var lances = new List<PassoLanceGeometricoDto>();
            var poligonalBruta = entrada.PoligonalBruta;
            if (poligonalBruta == null || poligonalBruta.Count < 2 || entrada.Leituras == null)
            {
                return new MemorialLancesDto();
            }

            double perimetroTotal = 0;

            for (int i = 0; i < entrada.Leituras.Count; i++)
            {
                var leitura = entrada.Leituras[i];
                var verticeOrigem = poligonalBruta[i];
                var verticeVante = poligonalBruta[i + 1];

                double dh = elementos?.DistanciasHorizontais[i]
                    ?? GeometriaTopograficaHelper.CalcularDistanciaHorizontal(leitura.DistanciaInclinada, leitura.AnguloVertical);
                double dn = elementos?.Desniveis[i]
                    ?? GeometriaTopograficaHelper.CalcularDesnivel(leitura.DistanciaInclinada, leitura.AnguloVertical, leitura.AlturaInstrumento, leitura.AlturaPrisma);

                perimetroTotal += dh;

                string pontoRe = (i == 0)
                    ? (entrada.Metadados?.NomeRe ?? "RÉ")
                    : poligonalBruta[i - 1].Nome;

                double azimuteRe = (i == 0)
                    ? GeometriaTopograficaHelper.Normalizar360(entrada.AzimuteInicial + 180.0)
                    : GeometriaTopograficaHelper.Normalizar360(poligonalBruta[i].AzimuteChegada + 180.0);

                double azimuteVante = verticeVante.AzimuteChegada;

                lances.Add(new PassoLanceGeometricoDto
                {
                    OrdemLance = i + 1,
                    EstacaoOrigem = verticeOrigem.Nome,
                    PontoRe = pontoRe,
                    EstacaoVante = verticeVante.Nome,

                    AnguloHzGraus = leitura.AnguloHorizontal,
                    AnguloVGraus = leitura.AnguloVertical,
                    DistanciaInclinada = leitura.DistanciaInclinada,
                    AlturaInstrumento = leitura.AlturaInstrumento,
                    AlturaAlvo = leitura.AlturaPrisma,

                    DistanciaHorizontal = dh,
                    DeltaZ = dn,

                    AzimuteReGraus = azimuteRe,
                    AzimuteVanteGraus = azimuteVante,

                    DeltaEBruto = verticeVante.X - verticeOrigem.X,
                    DeltaNBruto = verticeVante.Y - verticeOrigem.Y,

                    CoordenadaEBruta = verticeVante.X,
                    CoordenadaNBruta = verticeVante.Y,
                    CoordenadaZBruta = verticeVante.Z
                });
            }

            return new MemorialLancesDto
            {
                Lances = lances,
                PerimetroTotal = perimetroTotal
            };
        }

        private static IReadOnlyList<MemoriaRateioVerticeDto> CriarRateioVertices(
            CompensacaoPoligonalInputDTO entrada,
            List<PontoCoordenada> poligonalCompensada,
            ElementosPoligonal elementos,
            double erroX,
            double erroY,
            double erroAltimetrico)
        {
            var rateios = new List<MemoriaRateioVerticeDto>();
            var poligonalBruta = entrada.PoligonalBruta;

            rateios.Add(new MemoriaRateioVerticeDto
            {
                NomeVertice = entrada.PontoPartida.Nome,
                DistanciaAcumulada = 0.0,
                CorrecaoEMilimetros = 0.0,
                CorrecaoNMilimetros = 0.0,
                CorrecaoZMilimetros = 0.0,
                CoordenadaECompensada = entrada.PontoPartida.X,
                CoordenadaNCompensada = entrada.PontoPartida.Y,
                CoordenadaZCompensada = entrada.PontoPartida.Z
            });

            double distAcumulada = 0.0;
            for (int i = 0; i < entrada.Leituras.Count; i++)
            {
                distAcumulada += elementos.DistanciasHorizontais[i];
                var pComp = poligonalCompensada[i + 1];
                var pBruto = (poligonalBruta != null && i + 1 < poligonalBruta.Count) ? poligonalBruta[i + 1] : pComp;

                double dE_mm = (pComp.X - pBruto.X) * 1000.0;
                double dN_mm = (pComp.Y - pBruto.Y) * 1000.0;
                double dZ_mm = (pComp.Z - pBruto.Z) * 1000.0;

                // Parcela da compensação linear (Bowditch) acumulada até o vértice, separada do deslocamento
                // total (angular + linear), como na poligonal fechada.
                double fatorDist = elementos.PerimetroTotal > 0.0001 ? distAcumulada / elementos.PerimetroTotal : 0.0;
                // Mesmo rateio aplicado em CompensarAltimetriaProporcional (antes: deslocamento total, que não separava o rateio).
                double fatorZ = elementos.PerimetroTotal > 0.0001 ? fatorDist : (double)(i + 1) / entrada.Leituras.Count;

                rateios.Add(new MemoriaRateioVerticeDto
                {
                    NomeVertice = pComp.Nome,
                    DistanciaAcumulada = distAcumulada,
                    CorrecaoEMilimetros = -erroX * fatorDist * 1000.0,
                    CorrecaoNMilimetros = -erroY * fatorDist * 1000.0,
                    CorrecaoZMilimetros = -erroAltimetrico * fatorZ * 1000.0,
                    DeslocamentoTotalEMilimetros = dE_mm,
                    DeslocamentoTotalNMilimetros = dN_mm,
                    DeslocamentoTotalZMilimetros = dZ_mm,
                    CoordenadaECompensada = pComp.X,
                    CoordenadaNCompensada = pComp.Y,
                    CoordenadaZCompensada = pComp.Z
                });
            }

            return rateios;
        }

        private static IReadOnlyList<MemoriaRateioVerticeDto> CriarRateioNulo(CompensacaoPoligonalInputDTO entrada)
        {
            var rateios = new List<MemoriaRateioVerticeDto>();
            if (entrada.PoligonalBruta == null) return rateios;

            foreach (var p in entrada.PoligonalBruta)
            {
                rateios.Add(new MemoriaRateioVerticeDto
                {
                    NomeVertice = p.Nome,
                    DistanciaAcumulada = 0,
                    CorrecaoEMilimetros = 0,
                    CorrecaoNMilimetros = 0,
                    CorrecaoZMilimetros = 0,
                    CoordenadaECompensada = p.X,
                    CoordenadaNCompensada = p.Y,
                    CoordenadaZCompensada = p.Z
                });
            }
            return rateios;
        }

        private static MemoriaAjustamentoDto CriarMemoriaAjustamento(
            TipoEstrategiaAjustamento tipo,
            double erroAngular,
            double erroLinearTotal,
            double erroAltimetrico,
            double precisaoRelativa,
            int nEstacoes,
            double perimetroTotal,
            ParametrosTolerancia tolerancias,
            IReadOnlyList<MemoriaRateioVerticeDto> rateios,
            bool aprovadoGeral)
        {
            double tolAngularSegundos = tolerancias.CalcularToleranciaAngularSegundos(nEstacoes);
            double tolLinearM = tolerancias.CalcularToleranciaLinearMetros(perimetroTotal);
            double tolAltimetricaM = tolerancias.CalcularToleranciaAltimetricaMetros(perimetroTotal);

            bool angularOk = Math.Abs(erroAngular) <= tolerancias.CalcularToleranciaAngularGraus(nEstacoes) + AngularEpsilonGraus;
            bool linearOk = tolerancias.AvaliarConformidadeLinear(erroLinearTotal, perimetroTotal).AprovadoGeral;
            bool altimetricoOk = tolerancias.AvaliarConformidadeAltimetrica(erroAltimetrico, perimetroTotal);

            return new MemoriaAjustamentoDto
            {
                // O tipo registra o ajustamento planimétrico efetivamente aplicado: reprovação apenas
                // altimétrica mantém a compensação planimétrica (ver Compensar).
                Tipo = aprovadoGeral || (angularOk && linearOk) ? tipo : TipoEstrategiaAjustamento.SemAjustamento,
                ErroFechamentoAngularSegundos = Math.Abs(erroAngular) * 3600.0,
                ToleranciaAngularSegundos = tolAngularSegundos,
                AngularAprovado = angularOk,

                ErroFechamentoLinearMetros = erroLinearTotal,
                ToleranciaLinearMetros = tolLinearM,
                PrecisaoRelativaObtida = precisaoRelativa,
                LinearAprovado = linearOk,

                ErroAltimetricoMetros = erroAltimetrico,
                ToleranciaAltimetricaMetros = tolAltimetricaM,
                AltimetricoAprovado = altimetricoOk,

                RateioVertices = rateios
            };
        }

        private static bool Ultrapassa(double valor, double limite, double epsilon)
            => valor > limite + epsilon;

        private static double Somar(double[] valores)
        {
            double soma = 0;
            for (int i = 0; i < valores.Length; i++)
            {
                soma += valores[i];
            }

            return soma;
        }

        private sealed record ElementosPoligonal(
            double[] DeltaX,
            double[] DeltaY,
            double[] DistanciasHorizontais,
            double[] Desniveis,
            double PerimetroTotal,
            double SomaDesnivel);
    }
}
