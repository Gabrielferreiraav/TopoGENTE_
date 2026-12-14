using System;
using System.Collections.Generic;
using System.Globalization;
using TopoGente.Core.Entities;

namespace TopoGente.Core.Services
{
    /// <summary>
    /// Verifica as condições de execução do nivelamento trigonométrico da NBR 13133:2021 que a
    /// tolerância de fechamento (Tabela 6, C·√K) pressupõe. Não decide aprovação: a escolha da classe
    /// é do responsável técnico, então o resultado é uma lista de avisos para o laudo.
    /// <list type="bullet">
    /// <item>Tabela 6, classe 1 (C ≤ 120 mm√km): visadas de até 300 m, em ré e vante (recíprocas).</item>
    /// <item>Tabela 6, classe 2 (C ≤ 200 mm√km): visadas de até 200 m.</item>
    /// <item>5.5.3.1: visadas acima de 125 m exigem correção de curvatura e refração; o sistema não
    /// aplica essa correção, só a média das visadas recíprocas a cancela.</item>
    /// </list>
    /// </summary>
    public static class CondicoesNivelamentoTrigonometrico
    {
        public const double LimiteCurvaturaRefracaoMetros = 125.0;
        public const double VisadaMaximaClasse1Metros = 300.0;
        public const double VisadaMaximaClasse2Metros = 200.0;
        public const double CoeficienteClasse1 = 120.0;
        public const double CoeficienteClasse2 = 200.0;

        /// <summary>Um lance da poligonal: estação, ponto visado, distância inclinada e se houve visada recíproca.</summary>
        public readonly record struct Lance(string Estacao, string PontoVisado, double DistanciaInclinadaMetros, bool PossuiReciproca);

        public static IReadOnlyList<string> Avaliar(IReadOnlyList<Lance> lances, ParametrosTolerancia tolerancias)
        {
            ArgumentNullException.ThrowIfNull(lances);
            ArgumentNullException.ThrowIfNull(tolerancias);

            var avisos = new List<string>();
            if (lances.Count == 0 || tolerancias.EdicaoNorma != EdicaoNorma13133Enum.Nbr13133_2021)
            {
                return avisos;
            }

            double c = tolerancias.C > 0 ? tolerancias.C : CoeficienteClasse1;
            double? visadaMaxima = c <= CoeficienteClasse1 + 1e-9 ? VisadaMaximaClasse1Metros
                : c <= CoeficienteClasse2 + 1e-9 ? VisadaMaximaClasse2Metros
                : null;

            var acimaDoMaximo = new List<string>();
            var longasSemReciproca = new List<string>();
            var semReciproca = new List<string>();

            foreach (var lance in lances)
            {
                string rotulo = $"{lance.Estacao}→{lance.PontoVisado} ({Formatar(lance.DistanciaInclinadaMetros)} m)";

                if (visadaMaxima is double max && lance.DistanciaInclinadaMetros > max)
                {
                    acimaDoMaximo.Add(rotulo);
                }

                if (!lance.PossuiReciproca)
                {
                    semReciproca.Add(rotulo);
                    if (lance.DistanciaInclinadaMetros > LimiteCurvaturaRefracaoMetros)
                    {
                        longasSemReciproca.Add(rotulo);
                    }
                }
            }

            string tz = $"Tz = {Formatar(c)} mm√K";

            if (acimaDoMaximo.Count > 0)
            {
                avisos.Add(
                    $"[NBR 13133:2021, Tabela 6] Visada acima de {Formatar(visadaMaxima!.Value)} m admitida para {tz}: " +
                    $"{string.Join("; ", acimaDoMaximo)}.");
            }

            if (longasSemReciproca.Count > 0)
            {
                avisos.Add(
                    $"[NBR 13133:2021, 5.5.3.1] Visada acima de {Formatar(LimiteCurvaturaRefracaoMetros)} m sem visada recíproca; " +
                    $"curvatura e refração não corrigidas: {string.Join("; ", longasSemReciproca)}.");
            }

            if (c <= CoeficienteClasse1 + 1e-9 && semReciproca.Count > 0)
            {
                avisos.Add(
                    $"[NBR 13133:2021, Tabela 6] {tz} (classe 1) pressupõe visadas em ré e vante; " +
                    $"{semReciproca.Count} de {lances.Count} lance(s) sem recíproca. " +
                    $"Avalie com a classe 2 ({Formatar(CoeficienteClasse2)} mm√K).");
            }

            return avisos;
        }

        private static string Formatar(double valor) => valor.ToString("0.##", CultureInfo.InvariantCulture);
    }
}
