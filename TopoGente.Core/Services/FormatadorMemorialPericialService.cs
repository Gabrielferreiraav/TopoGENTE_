using System;
using TopoGente.Core.Entities;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using TopoGente.Core.Utilities;
using TopoGente.Core.Entities.Pericia;
using TopoGente.Core.Interfaces;

namespace TopoGente.Core.Services
{
    /// <summary>
    /// Capítulos de cálculo do relatório da poligonal (texto monoespaçado): 1. Estações ocupadas,
    /// 2. Cálculo lance a lance, 3. Compensação. O vocabulário segue o da planilha de cálculo que o
    /// agrimensor já usa (coordenadas parciais, correção angular, correção linear, coordenadas compensadas);
    /// o resultado e as tolerâncias ficam no início do relatório, montado pela camada de apresentação.
    /// </summary>
    public sealed class FormatadorMemorialPericialService : IFormatadorMemorialPericialService
    {
        /// <summary>Largura única de todas as réguas do relatório.</summary>
        public const int LarguraRelatorio = 120;

        private static readonly string Regua = new('=', LarguraRelatorio);

        public string FormatarMemorialCompleto(MemorialRastreabilidadePericial memorial)
        {
            if (memorial == null) return string.Empty;

            var sb = new StringBuilder();
            sb.AppendLine(FormatarCapitulo1TrilhaTopologica(memorial.TrilhaTopologica));
            sb.AppendLine();
            sb.AppendLine(FormatarCapitulo2MemorialLances(memorial.MemorialLances));
            sb.AppendLine();
            sb.AppendLine(FormatarCapitulo3Ajustamento(memorial.MemoriaAjustamento));
            return sb.ToString();
        }

        public string FormatarCapitulo1TrilhaTopologica(TrilhaTopologicaDto trilha)
        {
            var sb = new StringBuilder();
            Titulo(sb, "1. ESTAÇÕES OCUPADAS");

            if (trilha == null)
            {
                sb.AppendLine("  (Estações não disponíveis.)");
                return sb.ToString().TrimEnd();
            }

            if (!string.IsNullOrWhiteSpace(trilha.ResumoClassificacaoGrafo))
            {
                sb.AppendLine($"Resumo: {trilha.ResumoClassificacaoGrafo}");
                sb.AppendLine();
            }

            sb.AppendLine("1.1 Ocupações, na ordem da caderneta:");
            if (trilha.Estacoes == null || trilha.Estacoes.Count == 0)
            {
                sb.AppendLine("  (Nenhuma estação registrada.)");
            }
            else
            {
                const string borda = "+---------+----------+--------+-------------------------+---------+-------------+--------------+----------------------------------------------+";
                sb.AppendLine(borda);
                sb.AppendLine("| Estação | Ocupação | AI (m) | Função                  | Ré      | Irradiações | Linhas       | Observação                                   |");
                sb.AppendLine(borda);

                foreach (var est in trilha.Estacoes)
                {
                    var obs = QuebrarTexto(est.Justificativa, 44);
                    string ocupacao = $"{est.NumeroSessao}ª";
                    string re = string.IsNullOrWhiteSpace(est.PontoReReferencia) ? "---" : est.PontoReReferencia;
                    sb.AppendLine($"| {Truncar(est.NomeEstacao, 7),-7} | {ocupacao,8} | {F(est.AlturaInstrumento, 3),6} | {FormatarFuncao(est.Papel),-23} | {Truncar(re, 7),-7} | {est.TotalIrradiacoesVinculadas,11} | {FormatarLinhasOrigem(est.LinhasArquivoOrigem),-12} | {obs[0],-44} |");
                    for (int k = 1; k < obs.Count; k++)
                    {
                        sb.AppendLine($"| {"",-7} | {"",8} | {"",6} | {"",-23} | {"",-7} | {"",11} | {"",-12} | {obs[k],-44} |");
                    }
                }

                sb.AppendLine(borda);
                sb.AppendLine("AI = altura do instrumento. Linhas = linhas da caderneta lidas para a ocupação.");
            }
            sb.AppendLine();

            int nomesRepetidos = trilha.Homologos?.Count ?? 0;
            sb.AppendLine(nomesRepetidos == 0
                ? "1.2 Nomes usados em mais de uma visada: nenhum."
                : $"1.2 Nomes usados em mais de uma visada: {nomesRepetidos}. Se cada um é o mesmo ponto medido duas vezes ou são pontos diferentes,\n" +
                  "    com as distâncias e as linhas da caderneta, está em 4.2 e 4.3.");
            sb.AppendLine();

            sb.AppendLine("1.3 Linhas da caderneta ignoradas:");
            if (trilha.Sentinelas == null || trilha.Sentinelas.Count == 0)
            {
                sb.AppendLine("  (Nenhuma.)");
            }
            else
            {
                const string borda = "+-------+---------------------------------+----------------------------------------------------------+";
                sb.AppendLine(borda);
                sb.AppendLine("| Linha | Conteúdo                        | Motivo                                                   |");
                sb.AppendLine(borda);

                foreach (var s in trilha.Sentinelas)
                {
                    var motivo = QuebrarTexto(s.MotivoDescarte, 56);
                    sb.AppendLine($"| {s.LinhaArquivo,5} | {Truncar(s.ConteudoBruto, 31),-31} | {motivo[0],-56} |");
                    for (int k = 1; k < motivo.Count; k++)
                    {
                        sb.AppendLine($"| {"",5} | {"",-31} | {motivo[k],-56} |");
                    }
                }

                sb.AppendLine(borda);
            }

            return sb.ToString().TrimEnd();
        }

        public string FormatarCapitulo2MemorialLances(MemorialLancesDto lances)
        {
            var sb = new StringBuilder();
            Titulo(sb, "2. CÁLCULO LANCE A LANCE (ANTES DA COMPENSAÇÃO)");
            sb.AppendLine("Abreviaturas: AH = ângulo horizontal | Z = ângulo zenital | DI = distância inclinada | DH = distância horizontal");
            sb.AppendLine("              AI = altura do instrumento | AP = altura do prisma | DN = desnível | Az = azimute");
            sb.AppendLine("Fórmulas: DH = DI · sen Z   |   DN = DI · cos Z + AI − AP   |   ΔE = DH · sen Az   |   ΔN = DH · cos Az");
            sb.AppendLine();

            if (lances == null || lances.Lances == null || lances.Lances.Count == 0)
            {
                sb.AppendLine("  (Nenhum lance de poligonal registrado.)");
                return sb.ToString().TrimEnd();
            }

            sb.AppendLine("2.1 Observações de campo e reduções:");
            const string borda1 = "+----+----------------+---------+--------------+--------------+----------+--------+--------+----------+----------+--------------+";
            sb.AppendLine(borda1);
            sb.AppendLine("| N° | De → Para      | Ré      | AH           | Z            | DI (m)   | AI (m) | AP (m) | DH (m)   | DN (m)   | Az (vante)   |");
            sb.AppendLine(borda1);

            bool algumAdotado = false;
            foreach (var l in lances.Lances)
            {
                string dePara = Truncar($"{l.EstacaoOrigem} → {l.EstacaoVante}", 14);
                // DH/DN adotados (média de séries/medições, D9) não saem de DI e Z desta linha: marca a linha.
                bool adotado = Math.Abs(l.DistanciaHorizontal - GeometriaTopograficaHelper.CalcularDistanciaHorizontal(l.DistanciaInclinada, l.AnguloVGraus)) > 0.0005 ||
                               Math.Abs(l.DeltaZ - GeometriaTopograficaHelper.CalcularDesnivel(l.DistanciaInclinada, l.AnguloVGraus, l.AlturaInstrumento, l.AlturaAlvo)) > 0.0005;
                algumAdotado |= adotado;
                string numero = adotado ? $"{l.OrdemLance}*" : l.OrdemLance.ToString(CultureInfo.InvariantCulture);
                sb.AppendLine($"| {numero,2} | {dePara,-14} | {Truncar(l.PontoRe, 7),-7} | {FormatarGms(l.AnguloHzGraus),12} | {FormatarGms(l.AnguloVGraus),12} | {F(l.DistanciaInclinada, 4),8} | {F(l.AlturaInstrumento, 3),6} | {F(l.AlturaAlvo, 3),6} | {F(l.DistanciaHorizontal, 4),8} | {FS(l.DeltaZ, 4),8} | {FormatarGms(l.AzimuteVanteGraus),12} |");
            }

            sb.AppendLine(borda1);
            if (algumAdotado)
            {
                sb.AppendLine("* Lance com medições repetidas: DH e DN são os valores adotados (média das medições do lance, D9 — ver");
                sb.AppendLine("  MEDIÇÕES REDUNDANTES DOS LANCES); AH, Z e DI mostram a 1ª medição de campo, por isso DH ≠ DI · sen Z");
                sb.AppendLine("  nessa linha. O Az (vante) usa o ângulo adotado (média das séries — ver SÉRIES REPETIDAS), não o AH mostrado.");
            }
            sb.AppendLine($"Perímetro (soma das DH): {F(lances.PerimetroTotal, 3)} m");
            sb.AppendLine();

            sb.AppendLine("2.2 Coordenadas calculadas, sem compensação:");
            const string borda2 = "+----+---------+----------------+----------------+----------------+----------------+--------------+";
            sb.AppendLine(borda2);
            sb.AppendLine("| N° | Vértice | ΔE parcial (m) | ΔN parcial (m) | Este (m)       | Norte (m)      | Cota (m)     |");
            sb.AppendLine(borda2);

            var primeiro = lances.Lances[0];
            double eOrigem = primeiro.CoordenadaEBruta - primeiro.DeltaEBruto;
            double nOrigem = primeiro.CoordenadaNBruta - primeiro.DeltaNBruto;
            double zOrigem = primeiro.CoordenadaZBruta - primeiro.DeltaZ;

            sb.AppendLine($"|  0 | {Truncar(primeiro.EstacaoOrigem, 7),-7} | {"---",14} | {"---",14} | {F(eOrigem, 4),14} | {F(nOrigem, 4),14} | {F(zOrigem, 4),12} |");
            foreach (var l in lances.Lances)
            {
                sb.AppendLine($"| {l.OrdemLance,2} | {Truncar(l.EstacaoVante, 7),-7} | {FS(l.DeltaEBruto, 4),14} | {FS(l.DeltaNBruto, 4),14} | {F(l.CoordenadaEBruta, 4),14} | {F(l.CoordenadaNBruta, 4),14} | {F(l.CoordenadaZBruta, 4),12} |");
            }

            sb.AppendLine(borda2);
            sb.AppendLine("Em poligonal fechada, a diferença de cota entre o último vértice e a partida é o erro altimétrico. A diferença em");
            sb.AppendLine("Este/Norte ainda inclui o efeito do erro angular: o erro linear julgado pela norma é medido depois da correção");
            sb.AppendLine("angular (capítulo 3), por isso não é igual a essa diferença.");

            return sb.ToString().TrimEnd();
        }

        public string FormatarCapitulo3Ajustamento(MemoriaAjustamentoDto ajustamento)
        {
            var sb = new StringBuilder();
            Titulo(sb, "3. COMPENSAÇÃO DA POLIGONAL");

            if (ajustamento == null)
            {
                sb.AppendLine("  (Compensação não disponível.)");
                return sb.ToString().TrimEnd();
            }

            if (ajustamento.Tipo == TipoEstrategiaAjustamento.VerificacaoLinhaBase && ajustamento.LaudoLinhaBase != null)
            {
                var l = ajustamento.LaudoLinhaBase;
                sb.AppendLine("Verificação de linha de base: a poligonal é transportada até um marco de coordenadas conhecidas e");
                sb.AppendLine("comparada com ele. As coordenadas não são compensadas.");
                sb.AppendLine();
                sb.AppendLine($"  Partida:                     {l.NomePontoPartida}");
                sb.AppendLine($"  Marco de chegada:            {l.NomePontoChegada}");
                sb.AppendLine($"  Distância pelas coordenadas: {F(l.DistanciaTeórica, 3)} m");
                sb.AppendLine($"  Azimute pelas coordenadas:   {FormatarGms(l.AzimuteTeóricoGraus)}   |   medido: {FormatarGms(l.AzimuteMedidoGraus)}");
                sb.AppendLine($"  Diferença angular:           {F(l.ErroAngularSegundos, 1)}\"  (tolerância {F(l.ToleranciaAngularSegundos, 1)}\")  -> {Situacao(ajustamento.AngularAprovado)}");
                sb.AppendLine($"  Diferença de coordenadas:    ΔE = {FS(l.DeltaEsteMetros * 1000.0, 1)} mm | ΔN = {FS(l.DeltaNorteMetros * 1000.0, 1)} mm | ΔCota = {FS(l.DeltaZMetros * 1000.0, 1)} mm");
                sb.AppendLine($"  Diferença linear:            {F(l.ErroLinearMm, 1)} mm  (tolerância {F(l.ToleranciaLinearMm, 1)} mm)  -> {Situacao(ajustamento.LinearAprovado)}");
                double denomLinha = l.PrecisaoRelativa > 0 ? Math.Round(1.0 / l.PrecisaoRelativa) : 0;
                sb.AppendLine($"  Precisão:                    1:{FormatarMilhar(denomLinha)}");
                return sb.ToString().TrimEnd();
            }

            if (ajustamento.Tipo == TipoEstrategiaAjustamento.Bowditch || ajustamento.Tipo == TipoEstrategiaAjustamento.PoligonalEnquadrada)
            {
                string metodo = ajustamento.Tipo == TipoEstrategiaAjustamento.PoligonalEnquadrada
                    ? "poligonal enquadrada, compensada entre os pontos de partida e de chegada"
                    : "poligonal fechada";
                sb.AppendLine($"Método: Bowditch ({metodo}). O erro angular é dividido igualmente entre as estações; o erro linear é");
                // Fechada e enquadrada distribuem a cota pela distância acumulada. A NBR 13133:2021 não fixa o método de
                // ajustamento do nivelamento trigonométrico (5.5.3); o critério é o do 5.5.2.12 (nivelamento geométrico),
                // adotado por analogia, e o 5.6.4 admite qualquer método de ajustamento para poligonais.
                sb.AppendLine("distribuído proporcionalmente à distância acumulada, assim como o erro de cota. Para a cota, a norma");
                sb.AppendLine("não fixa o método no nivelamento trigonométrico; adotou-se o critério do item 5.5.2.12 (proporcional");
                sb.AppendLine("à distância), por analogia ao nivelamento geométrico.");
                if (!ajustamento.AltimetricoAprovado)
                {
                    sb.AppendLine("ATENÇÃO: o fechamento altimétrico ficou fora da tolerância. A planimetria foi compensada; as cotas NÃO foram");
                    sb.AppendLine("compensadas e permanecem as calculadas (ver 2.2).");
                }
                sb.AppendLine();

                if (ajustamento.RateioVertices == null || ajustamento.RateioVertices.Count == 0)
                {
                    sb.AppendLine("  (Nenhum vértice compensado registrado.)");
                    return sb.ToString().TrimEnd();
                }

                FormatarTabelaCompensacao(sb, ajustamento.RateioVertices);
                return sb.ToString().TrimEnd();
            }

            // O cenário decide o texto: uma fechada reprovada nunca pode ser descrita como "aberta",
            // mesmo que a tolerância não tenha sido registrada no DTO.
            if (ajustamento.CenarioTopologico == TipoCenarioPoligonal.AbertaOrientada)
            {
                sb.AppendLine("Não compensada: poligonal aberta, sem ponto de chegada para medir o erro de fechamento. As coordenadas são as de 2.2.");
                return sb.ToString().TrimEnd();
            }

            if (!ajustamento.AngularAprovado || !ajustamento.LinearAprovado)
            {
                string motivo = !ajustamento.AngularAprovado
                    ? "o erro de fechamento angular ficou fora da tolerância"
                    : "o erro de fechamento linear ficou fora da tolerância";
                sb.AppendLine($"Não compensada: {motivo}.");
                sb.AppendLine("As coordenadas são as calculadas em 2.2, sem nenhuma correção. Corrija ou repita as observações antes de usá-las.");
                return sb.ToString().TrimEnd();
            }

            sb.AppendLine("Não compensada. As coordenadas são as calculadas em 2.2.");
            return sb.ToString().TrimEnd();
        }

        /// <summary>
        /// Tabela de compensação. A correção total de cada vértice (compensada − calculada) é a soma da correção
        /// angular com a linear; a angular é obtida pela diferença, sem novo cálculo.
        /// </summary>
        private static void FormatarTabelaCompensacao(StringBuilder sb, IReadOnlyList<MemoriaRateioVerticeDto> rateios)
        {
            const string borda = "+---------+-----------+-------------------+-------------------+--------+-------------------+------------------------------------------+";
            sb.AppendLine(borda);
            sb.AppendLine("| Vértice | Dist.     | Correção angular  | Correção linear   | Corr.  | Correção total    | Coordenadas compensadas (m)              |");
            sb.AppendLine("|         | acum. (m) | ΔE mm    ΔN mm    | ΔE mm    ΔN mm    | cota mm| ΔE mm    ΔN mm    | Este          Norte          Cota        |");
            sb.AppendLine(borda);

            foreach (var r in rateios)
            {
                // A angular é a diferença dos valores JÁ ARREDONDADOS, para que angular + linear = total na linha impressa.
                double angE = R1(r.DeslocamentoTotalEMilimetros) - R1(r.CorrecaoEMilimetros);
                double angN = R1(r.DeslocamentoTotalNMilimetros) - R1(r.CorrecaoNMilimetros);
                string coords = $"{F(r.CoordenadaECompensada, 3),-13} {F(r.CoordenadaNCompensada, 3),-14} {F(r.CoordenadaZCompensada, 3),-11}";
                sb.AppendLine($"| {Truncar(r.NomeVertice, 7),-7} | {F(r.DistanciaAcumulada, 3),9} | {FS(angE, 1),-8} {FS(angN, 1),-8} | {FS(r.CorrecaoEMilimetros, 1),-8} {FS(r.CorrecaoNMilimetros, 1),-8} | {FS(r.CorrecaoZMilimetros, 1),6} | {FS(r.DeslocamentoTotalEMilimetros, 1),-8} {FS(r.DeslocamentoTotalNMilimetros, 1),-8} | {coords,-40} |");
            }

            sb.AppendLine(borda);
            sb.AppendLine("Correção total = correção angular + correção linear = coordenada compensada − coordenada calculada (2.2).");
            sb.AppendLine("Correção angular: efeito, em cada vértice, de corrigir os azimutes. Correção linear: distribuição do erro de fechamento");
            sb.AppendLine("linear proporcional à distância acumulada (Bowditch).");
        }

        private static void Titulo(StringBuilder sb, string titulo)
        {
            sb.AppendLine(Regua);
            sb.AppendLine(titulo);
            sb.AppendLine(Regua);
        }

        private static string Situacao(bool dentro) => dentro ? "dentro da tolerância" : "FORA DA TOLERÂNCIA";

        private static string FormatarFuncao(PapelTopologicoEnum papel) => papel switch
        {
            PapelTopologicoEnum.EstacaoPartida => "Partida",
            PapelTopologicoEnum.FechamentoAnel => "Reocupação (fechamento)",
            PapelTopologicoEnum.VerticeIntermediario => "Vértice da poligonal",
            PapelTopologicoEnum.ReReferencia => "Ré",
            PapelTopologicoEnum.PontoHomologoCheck => "Ponto de controle",
            PapelTopologicoEnum.IrradiacaoCadastral => "Irradiação",
            PapelTopologicoEnum.SentinelaDescartada => "Linha ignorada",
            PapelTopologicoEnum.EstacaoForaDoCalculo => "Estação de secundária",
            _ => papel.ToString()
        };

        private static string FormatarLinhasOrigem(IReadOnlyList<int>? linhas)
        {
            if (linhas == null || linhas.Count == 0) return "---";
            int min = linhas.Min();
            int max = linhas.Max();
            return min == max ? min.ToString(CultureInfo.InvariantCulture) : $"{min}-{max}";
        }

        private static double R1(double valor) => Math.Round(valor, 1, MidpointRounding.AwayFromZero);

        private static string F(double valor, int casas) => valor.ToString("F" + casas, CultureInfo.InvariantCulture);

        /// <summary>Valor com sinal explícito (+/−), para correções e diferenças.</summary>
        private static string FS(double valor, int casas)
        {
            double arredondado = Math.Round(valor, casas, MidpointRounding.AwayFromZero);
            if (arredondado == 0.0) return F(0.0, casas);
            return (arredondado > 0 ? "+" : "-") + F(Math.Abs(arredondado), casas);
        }

        private static string FormatarMilhar(double valor)
        {
            var nfi = new NumberFormatInfo { NumberGroupSeparator = " ", NumberGroupSizes = new[] { 3 } };
            return valor.ToString("#,0", nfi);
        }

        private static List<string> QuebrarTexto(string? texto, int larguraMaxima)
        {
            var linhas = new List<string>();
            if (string.IsNullOrWhiteSpace(texto))
            {
                linhas.Add(string.Empty);
                return linhas;
            }

            var palavras = texto.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var linhaAtual = new StringBuilder();

            foreach (var palavra in palavras)
            {
                if (linhaAtual.Length == 0)
                {
                    linhaAtual.Append(palavra);
                }
                else if (linhaAtual.Length + 1 + palavra.Length <= larguraMaxima)
                {
                    linhaAtual.Append(' ').Append(palavra);
                }
                else
                {
                    linhas.Add(linhaAtual.ToString());
                    linhaAtual.Clear().Append(palavra);
                }
            }

            if (linhaAtual.Length > 0)
            {
                linhas.Add(linhaAtual.ToString());
            }

            return linhas;
        }

        private static string Truncar(string? texto, int limite)
        {
            if (string.IsNullOrEmpty(texto)) return string.Empty;
            return texto.Length <= limite ? texto : texto.Substring(0, limite - 1) + "…";
        }

        private static string FormatarGms(double valorGraus)
        {
            bool negativo = valorGraus < 0;
            double valorAbs = Math.Abs(valorGraus);

            int graus = (int)Math.Floor(valorAbs);
            double restoMinutos = (valorAbs - graus) * 60.0;
            int minutos = (int)Math.Floor(restoMinutos);
            double segundos = (restoMinutos - minutos) * 60.0;

            if (Math.Round(segundos, 1) >= 60.0)
            {
                segundos = 0.0;
                minutos++;
                if (minutos >= 60)
                {
                    minutos = 0;
                    graus++;
                }
            }

            string sinal = negativo ? "-" : "";
            return string.Format(CultureInfo.InvariantCulture, "{0}{1:D2}°{2:D2}'{3:00.0}\"", sinal, graus, minutos, segundos);
        }
    }
}
