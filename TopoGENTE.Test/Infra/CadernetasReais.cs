using System;
using System.IO;

namespace TopoGente.Test.Builders
{
    /// <summary>
    /// Cadernetas de campo reais da pasta readme/ (113503.FBK, 121377.FBK), localizadas subindo
    /// a partir da pasta de saída dos testes. Fonte única para os testes que usam arquivo real.
    /// </summary>
    public static class CadernetasReais
    {
        public static string Caminho(string arquivo)
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                var candidato = Path.Combine(dir.FullName, "readme", arquivo);
                if (File.Exists(candidato)) return candidato;
                dir = dir.Parent;
            }
            throw new FileNotFoundException($"Caderneta '{arquivo}' não encontrada em nenhuma pasta readme acima de {AppContext.BaseDirectory}.", arquivo);
        }

        public static string[] Linhas(string arquivo) => File.ReadAllLines(Caminho(arquivo));
    }
}
