using System.Globalization;
using System.IO;
using System.Text;
using TopoGente.Core.Entities;
using TopoGente.Core.Interfaces;

namespace TopoGente.Infrastructure.Adapters.Exportadores
{
    public class ExportarTxtService : IExportarTxtService
    {
        public void ExportarCoordenadasGestor(ResultadoLevantamento resultado, string caminhoArquivo)
        {
            var ic = CultureInfo.InvariantCulture;
            using var writer = new StreamWriter(caminhoArquivo, append: false, encoding: new UTF8Encoding(false));

            // NBR 13133:2021, 5.6.7: o desvio-padrão acompanha as coordenadas (colunas no fim; vazias se não calculado).
            writer.WriteLine("Nome Ponto;X (E) ;Y (N) ;Z (Cota);Descricao;Sigma Horizontal (mm);Sigma Cota (mm)");

            foreach (var ponto in resultado.TodosOsPontos)
            {
                var linha = $"{ponto.NomeExibicao};{ponto.X.ToString("F3", ic)};{ponto.Y.ToString("F3", ic)};{ponto.Z.ToString("F3", ic)};{ponto.TipoDescricao};{ponto.Precisao?.Sigma2DMm.ToString("F1", ic)};{ponto.Precisao?.SigmaZMm.ToString("F1", ic)}";
                writer.WriteLine(linha);
            }
        }

        /// <summary>Azimute partida → ré e de onde ele veio (D8), no mesmo estilo das demais linhas da memória.</summary>
        internal static string LinhaOrientacao(OrientacaoPartida orientacao, CultureInfo ic)
        {
            string re = string.IsNullOrWhiteSpace(orientacao.NomeRe) ? "re" : orientacao.NomeRe;
            string origem = orientacao.Origem switch
            {
                OrigemOrientacaoEnum.CoordenadaRe => "calculado pelas coordenadas da partida e da re",
                OrigemOrientacaoEnum.AzimuteCaderneta => orientacao.LinhaCaderneta is int linha
                    ? $"comando AZ da caderneta, linha {linha}"
                    : "comando AZ da caderneta",
                OrigemOrientacaoEnum.AzimuteInformado => Math.Abs(orientacao.AzimuteGraus) < 1e-12
                    ? "informado pelo usuario, sistema local"
                    : "informado pelo usuario",
                _ => "origem nao informada"
            };
            return $"Az(partida -> {re}) = {orientacao.AzimuteGraus.ToString("F6", ic)}º ({origem})";
        }

        /// <summary>
        /// D9: medições redundantes excluídas (ou mantidas pelo usuário) e as cotas sob suspeita. Sem isso, quem recebe
        /// só a memória não sabe que o fechamento foi obtido sem uma das medições de campo.
        /// </summary>
        internal static void EscreverMedicoesExcluidas(TextWriter writer, ResultadoLevantamento resultado, CultureInfo ic)
        {
            var propostas = resultado.LancesRedundantes
                .SelectMany(l => l.Grandezas.Where(g => g.ExclusaoProposta != null).Select(g => (Lance: l, G: g)))
                .ToList();
            if (propostas.Count == 0) return;

            writer.WriteLine("MEDICOES REPETIDAS - DECISOES DE EXCLUSAO DE MEDICAO DISCORDANTE (NBR 13133:2021) : ");
            foreach (var (l, g) in propostas)
            {
                string situacao = g.Decisao switch
                {
                    Core.Services.DecisaoExclusaoEnum.Confirmada => $"excluida, confirmada por {g.DecisaoUsuario?.Usuario} em {g.DecisaoUsuario?.Data.ToString("dd/MM/yyyy HH:mm", ic)}",
                    Core.Services.DecisaoExclusaoEnum.Revertida => $"mantida por {g.DecisaoUsuario?.Usuario} em {g.DecisaoUsuario?.Data.ToString("dd/MM/yyyy HH:mm", ic)} (media de todas)",
                    _ => "excluida, PENDENTE DE CONFIRMACAO"
                };
                writer.WriteLine($"{l.De} -> {l.Para} ({g.NomeGrandeza}) : {g.ExclusaoProposta!.Rotulo}, desvio {Math.Abs(g.DesvioPropostaMm).ToString("F1", ic)} mm > limite 3σ {g.LimiteMm.ToString("F1", ic)} mm; {situacao}; adotado {g.ValorAdotado.ToString("F4", ic)} m");
            }
            int suspeitas = resultado.Irradiacoes.Count(p => p.CotaSobSuspeita);
            if (suspeitas > 0)
            {
                writer.WriteLine($"Cotas sob suspeita : {suspeitas} irradiacoes da ocupacao cujo desnivel foi excluido (marcadas na lista de pontos)");
            }
            writer.WriteLine();
        }

        /// <summary>T10: PS cujos vértices e irradiações estão na lista de pontos (cada PS tem relatório próprio).</summary>
        internal static void EscreverSecundarias(TextWriter writer, ResultadoLevantamento resultado)
        {
            if (resultado.SecundariasAplicadas.Count == 0) return;
            writer.WriteLine("POLIGONAIS SECUNDARIAS (vertices e irradiacoes na lista de pontos; relatorio proprio de cada uma) : ");
            foreach (var ps in resultado.SecundariasAplicadas)
            {
                var pontos = resultado.Irradiacoes.Where(p => string.Equals(p.PoligonalOrigem, ps, StringComparison.OrdinalIgnoreCase)).ToList();
                writer.WriteLine($"{ps} : {pontos.Count(p => p.EhPontoPoligonal)} vertices compensados, {pontos.Count(p => !p.EhPontoPoligonal)} irradiacoes");
            }
            writer.WriteLine();
        }

        /// <summary>NBR 13133:2021, 5.6.7: desvios-padrão dos vértices (mm), principal e secundárias.</summary>
        internal static void EscreverPrecisao(TextWriter writer, ResultadoLevantamento resultado, IFormatProvider ic)
        {
            var p = resultado.PrecisaoRede;
            if (p == null || (p.Principal.Count == 0 && p.Avisos.Count == 0)) return;
            writer.WriteLine($"PRECISAO DOS VERTICES (NBR 13133:2021, 5.6.7 e Anexo L; referencia: {p.TextoReferencia}) : ");
            if (p.Principal.Count > 0)
            {
                writer.WriteLine("Poligonal;Vertice;sigma E (mm);sigma N (mm);sigma horizontal (mm);sigma cota (mm)");
                var linhas = p.Principal.Select(v => ("principal", v))
                    .Concat(p.Secundarias.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase).SelectMany(kv => kv.Value.Select(v => (kv.Key, v))));
                foreach (var (pol, v) in linhas)
                    writer.WriteLine($"{pol};{v.Nome};{v.SigmaEMm.ToString("F1", ic)};{v.SigmaNMm.ToString("F1", ic)};{v.Sigma2DMm.ToString("F1", ic)};{v.SigmaZMm.ToString("F1", ic)}");
            }
            foreach (var a in p.Avisos) writer.WriteLine($"Atencao : {a}");
            writer.WriteLine();

            if (resultado.PrecisaoIrradiacoes is not { } irr || irr.ComPrecisao + irr.SemPrecisao == 0) return;
            writer.WriteLine("PRECISAO DAS IRRADIACOES (NBR 13133:2021, 5.6.7; Anexo E.1 e F.3, com o sigma da estacao; sigma de cada ponto na lista de pontos) : ");
            writer.WriteLine("Estacao;Poligonal;Pontos;sigma horizontal da estacao (mm);maior sigma horizontal (mm);maior sigma cota (mm)");
            foreach (var e in irr.PorEstacao)
                writer.WriteLine($"{e.Estacao};{e.Poligonal ?? "principal"};{e.Pontos};{e.SigmaEstacao2DMm.ToString("F1", ic)};{e.MaiorSigma2DMm.ToString("F1", ic)};{e.MaiorSigmaZMm.ToString("F1", ic)}");
            if (irr.SemPrecisao > 0)
                writer.WriteLine($"Sem desvio-padrao : {irr.SemPrecisao} irradiacoes sem visada de re que as orientasse");
            writer.WriteLine();
        }

        public void ExportarMemoriaCalculo(ResultadoLevantamento resultado, string caminhoArquivo)
        {
            var ic = CultureInfo.InvariantCulture;

            using var writer = new StreamWriter(caminhoArquivo, append: false, encoding: new UTF8Encoding(false));

            writer.WriteLine("        MEMORIA CALCULO LEVANTAMENTO TOPOGRAFICO        ");
            writer.WriteLine("---------------------------------------------------------");

            writer.WriteLine($"Cenario Processamneto : {resultado.TipoCenario}");
            if (resultado.OrientacaoPartida is { } orientacao)
            {
                writer.WriteLine($"Orientacao da Partida : {LinhaOrientacao(orientacao, ic)}");
            }
            writer.WriteLine("Perimetro Total Calculado : " + resultado.Perimetro.ToString("F3", ic) + " m");

            writer.WriteLine("ERROS DE FECHAMENTO : ");
            writer.WriteLine($"Erro Angular (eA) : {resultado.ErroAngular.ToString("F4", ic)}º");
            writer.WriteLine($"Erro Linear X (fX) : {resultado.ErroFechamentoX.ToString("F4", ic)}m");
            writer.WriteLine($"Erro Linear Y (fY) : {resultado.ErroFechamentoY.ToString("F4", ic)}m");
            writer.WriteLine($"Erro Altimetrico Z : {resultado.ErroFechamentoZ.ToString("F4", ic)}m");
            writer.WriteLine($"Erro Linear Total : {resultado.ErroLinear.ToString("F4", ic)}m");

            string precisao = resultado.Precisao > 0 ? (1 / resultado.Precisao).ToString("F0", ic) : "∞";
            writer.WriteLine($"Precisao Relativa : 1:{precisao}\n");

            EscreverMedicoesExcluidas(writer, resultado, ic);
            EscreverSecundarias(writer, resultado);
            EscreverPrecisao(writer, resultado, ic);

            writer.WriteLine("COORDENADAS FINAIS (POLIGONAL )  :  ");
            writer.WriteLine("Nome Ponto;X (E) ;Y (N) ;Z (Cota);Azimute Chegada");

            foreach (var ponto in resultado.Poligonal)
            {
                var linha = $"{ponto.Nome};{ponto.X.ToString("F3", ic)};{ponto.Y.ToString("F3", ic)};{ponto.Z.ToString("F3", ic)};{ponto.AzimuteChegada.ToString("F4", ic)}";
                writer.WriteLine(linha);
            }
        }
    }
}
