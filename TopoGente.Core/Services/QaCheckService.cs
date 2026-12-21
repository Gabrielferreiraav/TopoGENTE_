using System;
using System.Collections.Generic;
using System.Linq;
using TopoGente.Core.Entities;
using TopoGente.Core.Interfaces;
using TopoGente.Core.Utilities;

namespace TopoGente.Core.Services
{
    public sealed class QaCheckService : IQaCheckService
    {
        public RelatorioQA GerarRelatorioQaChecks(
            List<Estacao> estacoesOrganizadas,
            ResultadoLevantamento resultado,
            Dictionary<string, PontoCoordenada> pontosConhecidos,
            ParametrosTolerancia tolerancias)
        {
            ArgumentNullException.ThrowIfNull(tolerancias);

            var rel = GerarRelatorioQaChecks(
                estacoesOrganizadas,
                resultado,
                pontosConhecidos,
                tolerancias.ToleranciaCheckDeltaXY,
                tolerancias.ToleranciaCheckDeltaZ,
                tolerancias.LimiteNomeRepetidoEfetivoMetros);

            if (resultado != null)
            {
                int nEstacoes = resultado.NumeroEstacoesAngulares > 0
                    ? resultado.NumeroEstacoesAngulares
                    : (resultado.Poligonal != null && resultado.Poligonal.Count > 1 &&
                       resultado.Poligonal[0].Nome.Equals(resultado.Poligonal[^1].Nome, StringComparison.OrdinalIgnoreCase)
                        ? resultado.Poligonal.Count - 1
                        : (resultado.Poligonal?.Count ?? 0));

                double perimetro = resultado.Perimetro;

                rel.ErroAngular = resultado.ErroAngular;
                rel.ErroLinear = resultado.ErroLinear;
                rel.ErroAltimetrico = resultado.ErroFechamentoZ;

                rel.ToleranciasAplicadas = tolerancias;
                rel.ModoAvaliacaoLinearUtilizado = tolerancias.ModoAvaliacaoLinear;

                rel.ToleranciaAngularAdmissivel = tolerancias.CalcularToleranciaAngularGraus(nEstacoes);
                rel.ToleranciaAngularSegundos = tolerancias.CalcularToleranciaAngularSegundos(nEstacoes);
                rel.AngularConforme = tolerancias.AvaliarConformidadeAngular(rel.ErroAngular, nEstacoes);
                rel.NumeroEstacoesAngulares = nEstacoes;
                rel.PerimetroMetros = perimetro;

                rel.ToleranciaLinearAbsolutaMetros = tolerancias.CalcularToleranciaLinearAbsolutaMetros(perimetro);
                rel.ToleranciaLinearRelativaMetros = tolerancias.CalcularToleranciaLinearRelativaMetros(perimetro);
                rel.ToleranciaLinearAdmissivel = tolerancias.CalcularToleranciaLinearMetros(perimetro);
                rel.ToleranciaAltimetricaAdmissivel = tolerancias.CalcularToleranciaAltimetricaMetros(perimetro);

                var (aprovadoGeral, aprovadoRelativo, aprovadoAbsoluto) =
                    tolerancias.AvaliarConformidadeLinear(resultado.ErroLinear, perimetro);

                rel.AprovadoRelativo = aprovadoRelativo;
                rel.AprovadoAbsoluto = aprovadoAbsoluto;
                rel.AprovadoLinearGeral = aprovadoGeral;

                rel.PrecisaoLinearObtidaDenominador = (resultado.ErroLinear > 1e-9 && perimetro > 0.001)
                    ? perimetro / resultado.ErroLinear
                    : 0.0;

                rel.AltimetricoConforme = tolerancias.AvaliarConformidadeAltimetrica(rel.ErroAltimetrico, perimetro);
            }

            return rel;
        }

        public RelatorioQA GerarRelatorioQaChecks(
            List<Estacao> estacoesOrganizadas,
            ResultadoLevantamento resultado,
            Dictionary<string, PontoCoordenada> pontosConhecidos,
            double toleranciaDeltaXY = 0.01,
            double toleranciaDeltaZ = 0.02,
            double limiteNomeRepetidoMetros = ParametrosTolerancia.LimiteNomeRepetidoPadraoMetros)
        {
            var rel = new RelatorioQA
            {
                ToleranciaCheckDeltaXY = toleranciaDeltaXY,
                ToleranciaCheckDeltaZ = toleranciaDeltaZ,
                LimiteNomeRepetidoMetros = ParametrosTolerancia.LimiteNomeRepetidoValido(limiteNomeRepetidoMetros)
                    ? limiteNomeRepetidoMetros
                    : ParametrosTolerancia.LimiteNomeRepetidoPadraoMetros,
                MemorialRastreabilidade = resultado?.Memorial
            };

            if (resultado?.Poligonal == null || resultado.Poligonal.Count == 0 || estacoesOrganizadas == null)
            {
                return rel;
            }

            var pontosDoMotor = IndexarIrradiacoesPorLeitura(resultado.Irradiacoes);

            foreach (var estacao in estacoesOrganizadas)
            {
                var checks = estacao.Leituras
                    .Where(l => string.Equals(l.Purpose, "check", StringComparison.OrdinalIgnoreCase))
                    .ToList();

                foreach (var check in checks)
                {
                    if (!pontosConhecidos.TryGetValue(check.PontoVisado, out var pConhecido))
                    {
                        rel.Checks.Add(new EventoQACheck
                        {
                            SetupId = check.SetupId ?? estacao.Id,
                            TargetPoint = check.PontoVisado,
                            TimeStamp = check.TimeStamp,
                            EstacaoOcupada = estacao.Nome,
                            Tipo = TipoConferenciaQa.PontoControle,
                            SemCoordenadaConhecida = true,
                            Mensagem = $"Ponto de controle '{check.PontoVisado}' sem coordenada conhecida: conferência não feita."
                        });
                        continue;
                    }

                    // Ponto calculado pelo motor para esta leitura; sem ele (estação sem coordenada) não há o que conferir.
                    var pObs = BuscarPontoDoMotor(pontosDoMotor, check);
                    if (pObs == null) continue;

                    var dx = pObs.X - pConhecido.X;
                    var dy = pObs.Y - pConhecido.Y;
                    var deltaXY = Math.Sqrt(dx * dx + dy * dy);
                    var deltaZ = Math.Abs(pObs.Z - pConhecido.Z);

                    rel.Checks.Add(new EventoQACheck
                    {
                        SetupId = check.SetupId ?? estacao.Id,
                        TargetPoint = check.PontoVisado,
                        TimeStamp = check.TimeStamp,
                        EstacaoOcupada = estacao.Nome,
                        DeltaXY = deltaXY,
                        DeltaZ = deltaZ,
                        ExcedeuDeltaXY = deltaXY > rel.ToleranciaCheckDeltaXY,
                        ExcedeuDeltaZ = deltaZ > rel.ToleranciaCheckDeltaZ,
                        Tipo = TipoConferenciaQa.PontoControle,
                        Mensagem = $"Ponto de controle '{check.PontoVisado}' visado de '{estacao.Nome}': posição difere da conhecida em {deltaXY * 1000.0:F1} mm, cota em {deltaZ * 1000.0:F1} mm."
                    });
                }
            }

            AuditarAmarracaoRePartida(estacoesOrganizadas, resultado, pontosConhecidos, rel);
            AuditarNomesRepetidos(resultado.Irradiacoes, rel);

            return rel;
        }

        private static void AuditarAmarracaoRePartida(
            List<Estacao> estacoesOrganizadas,
            ResultadoLevantamento resultado,
            Dictionary<string, PontoCoordenada> pontosConhecidos,
            RelatorioQA rel)
        {
            var estPartida = estacoesOrganizadas.FirstOrDefault();
            var pPartida = resultado.Poligonal.FirstOrDefault();
            if (estPartida == null || pPartida == null || pontosConhecidos == null) return;

            var re = estPartida.Leituras.LastOrDefault(l =>
                (l.Tipo == TipoLeitura.Re || l.Tipo == TipoLeitura.ReLocal ||
                 string.Equals(l.Purpose, "re", StringComparison.OrdinalIgnoreCase)) &&
                l.DistanciaInclinada > 0.0);

            if (re == null || !pontosConhecidos.TryGetValue(re.PontoVisado, out var pReConhecido)) return;

            double dhMedido = GeometriaTopograficaHelper.CalcularDistanciaHorizontal(re.DistanciaInclinada, re.AnguloVertical);
            double dx = pReConhecido.X - pPartida.X;
            double dy = pReConhecido.Y - pPartida.Y;
            double dhTeorico = Math.Sqrt((dx * dx) + (dy * dy));
            double deltaXY = Math.Abs(dhMedido - dhTeorico);
            double deltaZ = Math.Abs((pPartida.Z + GeometriaTopograficaHelper.CalcularDesnivel(re.DistanciaInclinada, re.AnguloVertical, re.AlturaInstrumento, re.AlturaPrisma)) - pReConhecido.Z);

            rel.Checks.Add(new EventoQACheck
            {
                SetupId = re.SetupId ?? estPartida.Id,
                TargetPoint = re.PontoVisado,
                TimeStamp = re.TimeStamp,
                EstacaoOcupada = estPartida.Nome,
                LinhaCaderneta = re.OrdemArquivo,
                DeltaXY = deltaXY,
                DeltaZ = deltaZ,
                ExcedeuDeltaXY = deltaXY > rel.ToleranciaCheckDeltaXY,
                ExcedeuDeltaZ = deltaZ > rel.ToleranciaCheckDeltaZ,
                Tipo = TipoConferenciaQa.ConferenciaRe,
                DistanciaMedidaMetros = dhMedido,
                DistanciaCalculadaMetros = dhTeorico,
                Mensagem = $"Conferência da ré '{estPartida.Nome}' → '{re.PontoVisado}': distância medida {dhMedido:F3} m, calculada pelas coordenadas {dhTeorico:F3} m (diferença {deltaXY * 1000.0:F1} mm); cota da ré difere da conhecida em {deltaZ * 1000.0:F1} mm."
            });
        }

        /// <summary>
        /// Nomes repetidos e pontos no mesmo lugar, pela regra única do <see cref="ClassificadorNomesRepetidos"/>,
        /// sobre os pontos que o motor calculou (os mesmos do desenho e do MDT).
        /// </summary>
        private static void AuditarNomesRepetidos(IReadOnlyList<PontoCoordenada>? irradiacoes, RelatorioQA rel)
        {
            var classificacao = ClassificadorNomesRepetidos.Classificar(irradiacoes, rel.LimiteNomeRepetidoMetros);

            foreach (var o in classificacao.Ocorrencias)
            {
                string estacao = o.Ponto.LeituraOrigem?.EstacaoOcupada ?? string.Empty;
                string estacaoRef = o.Referencia.LeituraOrigem?.EstacaoOcupada ?? string.Empty;
                double dz = Math.Abs(o.DiferencaCotaMetros);

                if (o.Tipo == TipoNomeRepetido.MesmoPontoMedidoDeNovo)
                {
                    rel.Checks.Add(new EventoQACheck
                    {
                        SetupId = o.Ponto.LeituraOrigem?.SetupId ?? estacao,
                        TargetPoint = o.Nome,
                        TimeStamp = o.Ponto.LeituraOrigem?.TimeStamp,
                        EstacaoOcupada = estacao,
                        PontoRelacionado = estacaoRef,
                        LinhaCaderneta = o.Ponto.LeituraOrigem?.OrdemArquivo ?? 0,
                        LinhaCadernetaRelacionada = o.Referencia.LeituraOrigem?.OrdemArquivo ?? 0,
                        DeltaXY = o.DistanciaHorizontalMetros,
                        DeltaZ = dz,
                        ExcedeuDeltaXY = o.DistanciaHorizontalMetros > rel.ToleranciaCheckDeltaXY,
                        ExcedeuDeltaZ = dz > rel.ToleranciaCheckDeltaZ,
                        Tipo = TipoConferenciaQa.DuplaVisada,
                        Mensagem = $"Ponto '{o.Nome}' medido de novo de '{estacao}' (1ª vez de '{estacaoRef}'): as duas medidas diferem {o.DistanciaHorizontalMetros * 1000.0:F1} mm na posição e {dz * 1000.0:F1} mm na cota; só a 1ª entra no MDT."
                    });
                }
                else
                {
                    rel.Checks.Add(new EventoQACheck
                    {
                        SetupId = o.Ponto.LeituraOrigem?.SetupId ?? estacao,
                        TargetPoint = o.Nome,
                        TimeStamp = o.Ponto.LeituraOrigem?.TimeStamp,
                        EstacaoOcupada = estacao,
                        PontoRelacionado = estacaoRef,
                        NomeExibicao = classificacao.NomeExibicao(o.Ponto),
                        LinhaCaderneta = o.Ponto.LeituraOrigem?.OrdemArquivo ?? 0,
                        LinhaCadernetaRelacionada = o.Referencia.LeituraOrigem?.OrdemArquivo ?? 0,
                        DeltaXY = o.DistanciaHorizontalMetros,
                        DeltaZ = dz,
                        Tipo = TipoConferenciaQa.NomeRepetidoPontosDiferentes,
                        Mensagem = $"Nome '{o.Nome}' usado em dois pontos diferentes, a {o.DistanciaHorizontalMetros:F3} m um do outro (visados de '{estacaoRef}' e de '{estacao}'); os dois entram no MDT."
                    });
                }
            }

            foreach (var par in classificacao.NoMesmoLugar)
            {
                rel.Checks.Add(new EventoQACheck
                {
                    SetupId = par.Segundo.LeituraOrigem?.SetupId ?? string.Empty,
                    TargetPoint = classificacao.NomeExibicao(par.Segundo),
                    TimeStamp = par.Segundo.LeituraOrigem?.TimeStamp,
                    EstacaoOcupada = par.Segundo.LeituraOrigem?.EstacaoOcupada ?? string.Empty,
                    PontoRelacionado = classificacao.NomeExibicao(par.Primeiro),
                    LinhaCaderneta = par.Segundo.LeituraOrigem?.OrdemArquivo ?? 0,
                    LinhaCadernetaRelacionada = par.Primeiro.LeituraOrigem?.OrdemArquivo ?? 0,
                    DeltaXY = par.DistanciaHorizontalMetros,
                    DeltaZ = Math.Abs(par.Segundo.Z - par.Primeiro.Z),
                    Tipo = TipoConferenciaQa.PontosNoMesmoLugar,
                    Mensagem = $"Pontos '{classificacao.NomeExibicao(par.Primeiro)}' e '{classificacao.NomeExibicao(par.Segundo)}' a {par.DistanciaHorizontalMetros * 1000.0:F1} mm um do outro: podem ser o mesmo ponto medido com dois nomes."
                });
            }
        }

        private sealed record PontosDoMotor(
            Dictionary<LeituraEstacaoTotal, PontoCoordenada> PorLeitura,
            Dictionary<(string Estacao, int Ordem, string Nome), PontoCoordenada> PorOrdem);

        private static PontosDoMotor IndexarIrradiacoesPorLeitura(IReadOnlyList<PontoCoordenada>? irradiacoes)
        {
            var porLeitura = new Dictionary<LeituraEstacaoTotal, PontoCoordenada>(ReferenceEqualityComparer.Instance);
            var porOrdem = new Dictionary<(string, int, string), PontoCoordenada>();

            foreach (var p in irradiacoes ?? Array.Empty<PontoCoordenada>())
            {
                var l = p.LeituraOrigem;
                if (l == null) continue;
                porLeitura.TryAdd(l, p);
                if (l.OrdemArquivo > 0)
                    porOrdem.TryAdd(ChaveOrdem(l), p);
            }

            return new PontosDoMotor(porLeitura, porOrdem);
        }

        /// <summary>
        /// Ponto do motor para a leitura: pela própria instância e, se a caderneta foi relida em outra instância,
        /// pela linha de origem (estação, ordem no arquivo, nome visado).
        /// </summary>
        private static PontoCoordenada? BuscarPontoDoMotor(PontosDoMotor indice, LeituraEstacaoTotal leitura)
        {
            if (indice.PorLeitura.TryGetValue(leitura, out var p)) return p;
            if (leitura.OrdemArquivo > 0 && indice.PorOrdem.TryGetValue(ChaveOrdem(leitura), out p)) return p;
            return null;
        }

        private static (string, int, string) ChaveOrdem(LeituraEstacaoTotal l) =>
            ((l.EstacaoOcupada ?? string.Empty).Trim().ToUpperInvariant(), l.OrdemArquivo, (l.PontoVisado ?? string.Empty).Trim().ToUpperInvariant());

        public static RelatorioQA Avaliar(
            double erroAngularGraus,
            double erroLinearMetros,
            double erroAltimetricoMetros,
            double perimetroTotalMetros,
            int numVertices,
            ParametrosTolerancia tolerancias)
        {
            ArgumentNullException.ThrowIfNull(tolerancias);

            int n = Math.Max(1, numVertices);
            double tolAngularGraus = tolerancias.CalcularToleranciaAngularGraus(n);
            double tolAngularSegundos = tolerancias.CalcularToleranciaAngularSegundos(n);
            double tolLinearAbsoluta = tolerancias.CalcularToleranciaLinearAbsolutaMetros(perimetroTotalMetros);
            double tolLinearRelativa = tolerancias.CalcularToleranciaLinearRelativaMetros(perimetroTotalMetros);
            double tolLinearAdmissivel = tolerancias.CalcularToleranciaLinearMetros(perimetroTotalMetros);
            double tolAltimetrica = tolerancias.CalcularToleranciaAltimetricaMetros(perimetroTotalMetros);

            var (aprovadoGeral, aprovadoRelativo, aprovadoAbsoluto) =
                tolerancias.AvaliarConformidadeLinear(erroLinearMetros, perimetroTotalMetros);

            double pObtido = (erroLinearMetros > 1e-9 && perimetroTotalMetros > 0.001)
                ? perimetroTotalMetros / erroLinearMetros
                : 0.0;

            bool angularConforme = tolerancias.AvaliarConformidadeAngular(erroAngularGraus, n);
            bool altimetricoConforme = tolerancias.AvaliarConformidadeAltimetrica(erroAltimetricoMetros, perimetroTotalMetros);

            return new RelatorioQA
            {
                ErroAngular = erroAngularGraus,
                ErroLinear = erroLinearMetros,
                ErroAltimetrico = erroAltimetricoMetros,
                ToleranciasAplicadas = tolerancias,
                ToleranciaAngularAdmissivel = tolAngularGraus,
                ToleranciaAngularSegundos = tolAngularSegundos,
                ToleranciaLinearAdmissivel = tolLinearAdmissivel,
                ToleranciaLinearAbsolutaMetros = tolLinearAbsoluta,
                ToleranciaLinearRelativaMetros = tolLinearRelativa,
                PrecisaoLinearObtidaDenominador = pObtido,
                ToleranciaAltimetricaAdmissivel = tolAltimetrica,
                AngularConforme = angularConforme,
                AprovadoRelativo = aprovadoRelativo,
                AprovadoAbsoluto = aprovadoAbsoluto,
                AprovadoLinearGeral = aprovadoGeral,
                ModoAvaliacaoLinearUtilizado = tolerancias.ModoAvaliacaoLinear,
                AltimetricoConforme = altimetricoConforme
            };
        }
    }
}
