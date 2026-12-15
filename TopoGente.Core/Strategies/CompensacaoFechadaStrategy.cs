using System;
using System.Collections.Generic;
using TopoGente.Core.Entities;
using TopoGente.Core.Entities.Pericia;
using TopoGente.Core.Utilities;

namespace TopoGente.Core.Strategies
{
    public sealed class CompensacaoFechadaStrategy : ICompensacaoPoligonalStrategy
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

            int nEstacoes = entrada.Leituras.Count;
            int nEstacoesAngulares = entrada.NumeroEstacoesAngulares > 0
                ? entrada.NumeroEstacoesAngulares
                : (entrada.PossuiVisadaFechamentoExterna == true ? nEstacoes + 1 : nEstacoes);
            double erroAngular = CalcularErroAngularFechada(entrada);
            var tolerancias = entrada.Tolerancias ?? ParametrosTolerancia.Padrao;
            double toleranciaGraus = tolerancias.CalcularToleranciaAngularGraus(nEstacoesAngulares);

            double[] azimutesCompensados = CalcularAzimutesCompensados(entrada.PoligonalBruta, erroAngular, nEstacoesAngulares);
            var elementos = CalcularElementos(entrada, azimutesCompensados);

            double erroX = Somar(elementos.DeltaX);
            double erroY = Somar(elementos.DeltaY);
            double erroAltimetrico = elementos.SomaDesnivel;
            double erroLinearTotal = Math.Sqrt((erroX * erroX) + (erroY * erroY));
            double precisaoRelativa = elementos.PerimetroTotal > 0.0001 ? erroLinearTotal / elementos.PerimetroTotal : 0;

            if (Ultrapassa(Math.Abs(erroAngular), toleranciaGraus, AngularEpsilonGraus))
            {
                var memorialLances = CriarMemorialLances(entrada, elementos);
                var rateiosNulos = CriarRateioNulo(entrada);
                var memoriaAjuste = CriarMemoriaAjustamento(
                    TipoEstrategiaAjustamento.Bowditch,
                    erroAngular,
                    erroLinearTotal,
                    erroAltimetrico,
                    precisaoRelativa,
                    nEstacoesAngulares,
                    elementos.PerimetroTotal,
                    tolerancias,
                    rateiosNulos,
                    aprovadoGeral: false);

                return new ResultadoCompensacaoDTO
                {
                    ErroAngular = erroAngular,
                    NumeroEstacoesAngulares = nEstacoesAngulares,
                    ErroX = erroX,
                    ErroY = erroY,
                    ErroLinearTotal = erroLinearTotal,
                    PrecisaoRelativa = precisaoRelativa,
                    ErroAltimetrico = erroAltimetrico,
                    AprovadoNorma = false,
                    AlertaReprovacao = $"Erro de fechamento angular ({Math.Abs(erroAngular) * 3600.0:F1}\") acima da tolerância ({toleranciaGraus * 3600.0:F1}\"): poligonal não compensada.",
                    PoligonalCompensada = entrada.PoligonalBruta,
                    Memorial = new MemorialRastreabilidadePericial
                    {
                        Lances = memorialLances,
                        Ajustamento = memoriaAjuste
                    }
                };
            }

            if (!tolerancias.AvaliarConformidadeLinear(erroLinearTotal, elementos.PerimetroTotal).AprovadoGeral)
            {
                var memorialLances = CriarMemorialLances(entrada, elementos);
                var rateiosNulos = CriarRateioNulo(entrada);
                var memoriaAjuste = CriarMemoriaAjustamento(
                    TipoEstrategiaAjustamento.Bowditch,
                    erroAngular,
                    erroLinearTotal,
                    erroAltimetrico,
                    precisaoRelativa,
                    nEstacoesAngulares,
                    elementos.PerimetroTotal,
                    tolerancias,
                    rateiosNulos,
                    aprovadoGeral: false);

                var dtoReprovado = ReprovarPorPrecisaoLinear(erroAngular, erroX, erroY, erroLinearTotal, precisaoRelativa, erroAltimetrico, entrada.PoligonalBruta, tolerancias);
                dtoReprovado.Memorial = new MemorialRastreabilidadePericial
                {
                    Lances = memorialLances,
                    Ajustamento = memoriaAjuste
                };
                return dtoReprovado;
            }

            // Altimetria (NBR 13133:2021, 5.5.3 / Tabela 6) é julgada à parte da planimetria (5.6.5):
            // reprovada, a planimetria aprovada continua compensada por Bowditch, mas o erro altimétrico
            // NÃO é distribuído (5.6.4: ajusta-se apenas o que atende à tolerância). As cotas ficam brutas.
            double toleranciaAltimetrica = tolerancias.CalcularToleranciaAltimetricaMetros(elementos.PerimetroTotal);
            bool altimetricoExcedido = !tolerancias.AvaliarConformidadeAltimetrica(erroAltimetrico, elementos.PerimetroTotal);
            double erroAltimetricoDistribuido = altimetricoExcedido ? 0.0 : erroAltimetrico;

            var poligonalCompensada = ConstruirPoligonalCompensada(entrada, azimutesCompensados, elementos, erroX, erroY, erroAltimetricoDistribuido);
            var memorialLancesCompensado = CriarMemorialLances(entrada, elementos);
            var rateiosAprovados = CriarRateioVertices(entrada, poligonalCompensada, elementos, erroX, erroY, erroAltimetricoDistribuido);
            var memoriaAjusteCompensado = CriarMemoriaAjustamento(
                TipoEstrategiaAjustamento.Bowditch,
                erroAngular,
                erroLinearTotal,
                erroAltimetrico,
                precisaoRelativa,
                nEstacoesAngulares,
                elementos.PerimetroTotal,
                tolerancias,
                rateiosAprovados,
                aprovadoGeral: !altimetricoExcedido);

            if (altimetricoExcedido)
            {
                return new ResultadoCompensacaoDTO
                {
                    ErroAngular = erroAngular,
                    ErroX = erroX,
                    ErroY = erroY,
                    ErroLinearTotal = erroLinearTotal,
                    PrecisaoRelativa = precisaoRelativa,
                    ErroAltimetrico = erroAltimetrico,
                    NumeroEstacoesAngulares = nEstacoesAngulares,
                    AprovadoNorma = false,
                    AlertaReprovacao = $"Erro de fechamento altimétrico ({Math.Abs(erroAltimetrico) * 1000.0:F1} mm) acima da tolerância ({toleranciaAltimetrica * 1000.0:F1} mm): " +
                                       "planimetria compensada; cotas não compensadas.",
                    PoligonalCompensada = poligonalCompensada,
                    Memorial = new MemorialRastreabilidadePericial
                    {
                        Lances = memorialLancesCompensado,
                        Ajustamento = memoriaAjusteCompensado
                    }
                };
            }

            return new ResultadoCompensacaoDTO
            {
                ErroAngular = erroAngular,
                ErroX = erroX,
                ErroY = erroY,
                ErroLinearTotal = erroLinearTotal,
                PrecisaoRelativa = precisaoRelativa,
                ErroAltimetrico = erroAltimetrico,
                AprovadoNorma = true,
                AlertaReprovacao = string.Empty,
                PoligonalCompensada = poligonalCompensada,
                NumeroEstacoesAngulares = nEstacoesAngulares,
                Memorial = new MemorialRastreabilidadePericial
                {
                    Lances = memorialLancesCompensado,
                    Ajustamento = memoriaAjusteCompensado
                }
            };
        }

        private static double CalcularErroAngularFechada(CompensacaoPoligonalInputDTO entrada)
        {
            if (entrada.PossuiVisadaFechamentoExterna == false && entrada.PoligonalBruta.Count >= 4)
            {
                int nLados = entrada.PoligonalBruta.Count - 1;
                double somaAlfas = 0.0;

                for (int i = 0; i < nLados; i++)
                {
                    double azRe = i == 0
                        ? entrada.AzimuteInicial
                        : GeometriaTopograficaHelper.Normalizar360(entrada.PoligonalBruta[i].AzimuteChegada + 180.0);
                    double azVante = entrada.PoligonalBruta[i + 1].AzimuteChegada;
                    somaAlfas += GeometriaTopograficaHelper.Normalizar360(azVante - azRe);
                }

                double somaInterna = (nLados - 2) * 180.0;
                double somaExterna = (nLados + 2) * 180.0;
                double somaTeorica = Math.Abs(somaAlfas - somaInterna) <= Math.Abs(somaAlfas - somaExterna)
                    ? somaInterna
                    : somaExterna;

                return somaAlfas - somaTeorica;
            }

            double azimuteCalculadoFinal = entrada.PoligonalBruta[^1].AzimuteChegada;
            double azimuteReRetorno = GeometriaTopograficaHelper.Normalizar360(azimuteCalculadoFinal + 180);
            double azimuteCalculadoRetorno = GeometriaTopograficaHelper.Normalizar360(azimuteReRetorno + entrada.AnguloFechamento);
            return GeometriaTopograficaHelper.NormalizarErroAngular(azimuteCalculadoRetorno - entrada.AzimuteInicial);
        }

        private static double[] CalcularAzimutesCompensados(List<PontoCoordenada> poligonalBruta, double erroAngular, int nEstacoesAngulares)
        {
            int nLados = poligonalBruta.Count - 1;
            double correcaoAngularUnitaria = -erroAngular / nEstacoesAngulares;
            var azimutesCompensados = new double[nLados];

            for (int i = 0; i < nLados; i++)
            {
                double azimuteCalculado = poligonalBruta[i + 1].AzimuteChegada;
                azimutesCompensados[i] = GeometriaTopograficaHelper.Normalizar360(azimuteCalculado + ((i + 1) * correcaoAngularUnitaria));
            }

            return azimutesCompensados;
        }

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

        private static double CompensarAltimetriaProporcional(
            double desnivel,
            double distanciaHorizontal,
            double erroAltimetrico,
            double perimetroTotal,
            int nEstacoes)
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
                DeslocamentoTotalEMilimetros = 0.0,
                DeslocamentoTotalNMilimetros = 0.0,
                DeslocamentoTotalZMilimetros = 0.0,
                CoordenadaECompensada = entrada.PontoPartida.X,
                CoordenadaNCompensada = entrada.PontoPartida.Y,
                CoordenadaZCompensada = entrada.PontoPartida.Z
            });

            double distAcumulada = 0.0;
            double perimetroTotal = elementos.PerimetroTotal;
            int totalLeituras = entrada.Leituras.Count;

            for (int i = 0; i < totalLeituras; i++)
            {
                distAcumulada += elementos.DistanciasHorizontais[i];
                var pComp = poligonalCompensada[i + 1];
                var pBruto = (poligonalBruta != null && i + 1 < poligonalBruta.Count) ? poligonalBruta[i + 1] : pComp;

                double fatorDist = perimetroTotal > 0.0001 ? distAcumulada / perimetroTotal : 0.0;
                double bowditchE_mm = -erroX * fatorDist * 1000.0;
                double bowditchN_mm = -erroY * fatorDist * 1000.0;
                // Mesmo rateio aplicado em CompensarAltimetriaProporcional (proporcional à distância; NBR 13133:2021, 5.5.2.12 por analogia).
                // Antes o memorial informava um rateio igual por estação, que não era o aplicado às cotas.
                double fatorZ = perimetroTotal > 0.0001 ? fatorDist : (totalLeituras > 0 ? (double)(i + 1) / totalLeituras : 0.0);
                double bowditchZ_mm = -erroAltimetrico * fatorZ * 1000.0;

                double deltaTotalE_mm = (pComp.X - pBruto.X) * 1000.0;
                double deltaTotalN_mm = (pComp.Y - pBruto.Y) * 1000.0;
                double deltaTotalZ_mm = (pComp.Z - pBruto.Z) * 1000.0;

                rateios.Add(new MemoriaRateioVerticeDto
                {
                    NomeVertice = pComp.Nome,
                    DistanciaAcumulada = distAcumulada,
                    CorrecaoEMilimetros = bowditchE_mm,
                    CorrecaoNMilimetros = bowditchN_mm,
                    CorrecaoZMilimetros = bowditchZ_mm,
                    DeslocamentoTotalEMilimetros = deltaTotalE_mm,
                    DeslocamentoTotalNMilimetros = deltaTotalN_mm,
                    DeslocamentoTotalZMilimetros = deltaTotalZ_mm,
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

            bool eh2021 = tolerancias.EdicaoNorma == EdicaoNorma13133Enum.Nbr13133_2021;
            string descNorma = eh2021 ? "NBR 13133:2021 (Vigente)" : "NBR 13133:1994 (Legado)";
            string formulaAng = eh2021
                ? $"Ta = (3 * {tolerancias.PrecisaoInstrumentoP:0.##}\" * √{nEstacoes}) + {tolerancias.TermoCentragemCa:0.##}\""
                : $"Ta = {tolerancias.CoeficienteAngularB:0.##}\" * √{nEstacoes} + {tolerancias.TermoCentragemCa:0.##}\"";
            string formulaLin = eh2021
                ? $"TP = L / {tolerancias.DenominadorPrecisaoLinear} (Item 5.6.6)"
                : $"TP = {tolerancias.ErroLinearConstanteC:0.###} + {tolerancias.CoeficienteLinearD:0.###}·√L_km";

            return new MemoriaAjustamentoDto
            {
                Tipo = (linearOk && angularOk) ? tipo : TipoEstrategiaAjustamento.SemAjustamento,
                CenarioTopologico = TipoCenarioPoligonal.Fechada,
                NumeroEstacoesAngulares = nEstacoes,
                EdicaoNorma = tolerancias.EdicaoNorma,
                DescricaoNormativa = descNorma,
                FormulaAngularDescricao = formulaAng,
                FormulaLinearDescricao = formulaLin,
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
