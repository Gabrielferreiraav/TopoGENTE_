using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using TopoGente.Core.Entities;

namespace TopoGente.Test.Builders
{
    /// <summary>
    /// T11: resultados do Civil 3D guardados em readme/POLIGONAIS (PRINCIPAL, SECUNDARIA01, SECUNDARIA02), lidos dos
    /// próprios arquivos exportados — "Adjusted Coordinates.trv", "Raw Closure.trv", "Vertical Adjustment.trv" e o
    /// arquivo de entrada ".lsi" (observações que o Civil usou).
    /// </summary>
    public static class ReferenciaCivil3D
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static string Pasta
        {
            get
            {
                var dir = new DirectoryInfo(AppContext.BaseDirectory);
                while (dir != null)
                {
                    var candidato = Path.Combine(dir.FullName, "readme", "POLIGONAIS");
                    if (Directory.Exists(candidato)) return candidato;
                    dir = dir.Parent;
                }
                throw new DirectoryNotFoundException($"readme/POLIGONAIS não encontrada acima de {AppContext.BaseDirectory}.");
            }
        }

        private static string[] Linhas(string arquivo) => File.ReadAllLines(Path.Combine(Pasta, arquivo));

        /// <summary>"{poligonal} Adjusted Coordinates.trv": 1ª linha é um contador; depois Nome,E,N,Z,...</summary>
        public static List<PontoCoordenada> CoordenadasAjustadas(string poligonal) =>
            Linhas($"{poligonal} Adjusted Coordinates.trv")
                .Skip(1)
                .Where(l => l.Contains(','))
                .Select(l => l.Split(','))
                .Select(c => new PontoCoordenada
                {
                    Nome = c[0].Trim(),
                    X = double.Parse(c[1], Inv),
                    Y = double.Parse(c[2], Inv),
                    Z = double.Parse(c[3], Inv)
                })
                .ToList();

        /// <summary>Fechamento bruto ("Raw Closure.trv"). Erros com o sinal do Civil (correção a aplicar).</summary>
        public sealed record FechamentoBruto(double ErroCota, double ErroNorte, double ErroLeste, double ErroAbsoluto, double Perimetro, double Precisao);

        public static FechamentoBruto Fechamento(string poligonal)
        {
            var v = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var l in Linhas($"{poligonal} Raw Closure.trv"))
            {
                int i = l.IndexOf(':');
                if (i > 0) v.TryAdd(l[..i].Trim(), l[(i + 1)..].Trim());
            }
            double N(string chave) => double.Parse(v[chave].Split(' ')[0], Inv);
            double precisao = double.Parse(v["Precision"].Split(' ', StringSplitOptions.RemoveEmptyEntries)[^1], Inv); // "1 in 38358.5719"
            return new FechamentoBruto(N("Elevation error"), N("Error North"), N("Error East"), N("Absolute error"), N("Perimeter"), precisao);
        }

        /// <summary>"Vertical Adjustment.trv": ponto → (cota bruta, cota ajustada), na ordem do caminhamento.</summary>
        public static List<(string Ponto, double Bruta, double Ajustada)> AjusteVertical(string poligonal) =>
            Linhas($"{poligonal} Vertical Adjustment.trv")
                .Select(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                .Where(c => c.Length == 4 && double.TryParse(c[1], NumberStyles.Float, Inv, out _))
                .Select(c => (c[0], double.Parse(c[1], Inv), double.Parse(c[2], Inv)))
                .ToList();

        /// <summary>Observações do ".lsi": A (ré, estação, vante, graus), D (estação, alvo, metros), AZ (estação, alvo, graus).</summary>
        public sealed record ObservacoesLsi(
            IReadOnlyList<(string De, string Em, string Para, double Graus)> Angulos,
            IReadOnlyList<(string Em, string Para, double Metros)> Distancias,
            IReadOnlyList<(string Em, string Para, double Graus)> Azimutes);

        public static ObservacoesLsi Observacoes(string poligonal)
        {
            var angulos = new List<(string, string, string, double)>();
            var distancias = new List<(string, string, double)>();
            var azimutes = new List<(string, string, double)>();
            foreach (var l in Linhas($"{poligonal}.lsi").Where(l => !l.StartsWith('!')))
            {
                var c = l.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (c.Length == 0) continue;
                switch (c[0])
                {
                    case "A" when c.Length >= 5: angulos.Add((c[1], c[2], c[3], double.Parse(c[4], Inv))); break;
                    case "D" when c.Length >= 4: distancias.Add((c[1], c[2], double.Parse(c[3], Inv))); break;
                    case "AZ" when c.Length >= 4: azimutes.Add((c[1], c[2], double.Parse(c[3], Inv))); break;
                }
            }
            return new ObservacoesLsi(angulos, distancias, azimutes);
        }
    }
}
