using System;
using System.Collections.Generic;
using System.Linq;
using TopoGente.Core.Entities;

namespace TopoGente.Core.Services
{
    /// <summary>O que significa um nome repetido entre as irradiações.</summary>
    public enum TipoNomeRepetido
    {
        /// <summary>Mesmo ponto físico medido de novo (distância até o limite do projeto): só o 1º entra no MDT.</summary>
        MesmoPontoMedidoDeNovo,

        /// <summary>Outro ponto físico que recebeu o mesmo nome (acima do limite): os dois entram no MDT.</summary>
        PontoDiferente
    }

    /// <summary>Uma visada cujo nome já tinha aparecido, comparada ao ponto anterior de mesmo nome mais próximo.</summary>
    public sealed record OcorrenciaNomeRepetido(
        string Nome,
        PontoCoordenada Referencia,
        PontoCoordenada Ponto,
        TipoNomeRepetido Tipo,
        double DistanciaHorizontalMetros,
        double DiferencaCotaMetros);

    /// <summary>Dois pontos de nomes diferentes praticamente no mesmo lugar (possível ponto medido duas vezes com nomes distintos).</summary>
    public sealed record PontosNoMesmoLugar(
        PontoCoordenada Primeiro,
        PontoCoordenada Segundo,
        double DistanciaHorizontalMetros);

    public sealed class ClassificacaoNomesRepetidos
    {
        private readonly HashSet<PontoCoordenada> _medidosDeNovo;
        private readonly Dictionary<PontoCoordenada, int> _ordemPontoDiferente;

        internal ClassificacaoNomesRepetidos(
            double limiteMetros,
            IReadOnlyList<OcorrenciaNomeRepetido> ocorrencias,
            IReadOnlyList<PontosNoMesmoLugar> noMesmoLugar)
        {
            LimiteMetros = limiteMetros;
            Ocorrencias = ocorrencias;
            NoMesmoLugar = noMesmoLugar;
            _medidosDeNovo = new HashSet<PontoCoordenada>(
                ocorrencias.Where(o => o.Tipo == TipoNomeRepetido.MesmoPontoMedidoDeNovo).Select(o => o.Ponto),
                ReferenceEqualityComparer.Instance);

            // Pontos diferentes que dividem um nome recebem 2, 3, … na ordem da caderneta.
            _ordemPontoDiferente = new Dictionary<PontoCoordenada, int>(ReferenceEqualityComparer.Instance);
            var contagem = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var o in ocorrencias.Where(o => o.Tipo == TipoNomeRepetido.PontoDiferente))
            {
                int n = contagem.TryGetValue(o.Nome, out int atual) ? atual + 1 : 2;
                contagem[o.Nome] = n;
                _ordemPontoDiferente[o.Ponto] = n;
            }
        }

        /// <summary>Ordem do ponto entre pontos diferentes de mesmo nome (2, 3, …); 0 se não se aplica.</summary>
        public int OrdemPontoDiferente(PontoCoordenada ponto) =>
            _ordemPontoDiferente.TryGetValue(ponto, out int n) ? n : 0;

        /// <summary>Nome do ponto no desenho segundo esta classificação (ex.: "74 (2)").</summary>
        public string NomeExibicao(PontoCoordenada ponto)
        {
            int n = OrdemPontoDiferente(ponto);
            return n >= 2 ? $"{ponto.Nome} ({n})" : ponto.Nome;
        }

        public double LimiteMetros { get; }
        public IReadOnlyList<OcorrenciaNomeRepetido> Ocorrencias { get; }
        public IReadOnlyList<PontosNoMesmoLugar> NoMesmoLugar { get; }

        public int QuantidadeMedidosDeNovo => Ocorrencias.Count(o => o.Tipo == TipoNomeRepetido.MesmoPontoMedidoDeNovo);
        public int QuantidadePontosDiferentes => Ocorrencias.Count(o => o.Tipo == TipoNomeRepetido.PontoDiferente);

        /// <summary>Pontos que não entram no MDT: repetições do mesmo ponto físico.</summary>
        public IReadOnlySet<PontoCoordenada> MedidosDeNovo => _medidosDeNovo;

        public bool FoiMedidoDeNovo(PontoCoordenada ponto) => _medidosDeNovo.Contains(ponto);
    }

    /// <summary>
    /// Regra única para nomes de ponto repetidos entre as irradiações (trilha, conferência, MDT e desenho usam esta).
    ///
    /// Para cada visada cujo nome já apareceu, mede-se a distância horizontal até os pontos anteriores de mesmo nome
    /// que são pontos físicos distintos. Se o mais próximo está a até o limite do projeto, é o mesmo ponto medido de novo;
    /// senão, é outro ponto com o mesmo nome e recebe a próxima ordem ("74 (2)").
    /// O limite é critério do projeto: a NBR 13133 não o define.
    /// </summary>
    public static class ClassificadorNomesRepetidos
    {
        /// <summary>Pontos de nomes diferentes a menos disto (m) são apontados como possivelmente o mesmo ponto.</summary>
        public const double DistanciaPontoDuplicadoMetros = 0.01;

        public static ClassificacaoNomesRepetidos Classificar(IReadOnlyList<PontoCoordenada>? irradiacoes, double limiteMetros)
        {
            double limite = ParametrosTolerancia.LimiteNomeRepetidoValido(limiteMetros)
                ? limiteMetros
                : ParametrosTolerancia.LimiteNomeRepetidoPadraoMetros;

            var pontos = (irradiacoes ?? Array.Empty<PontoCoordenada>())
                .Where(EntraNaClassificacao)
                .ToList();

            var ocorrencias = new List<OcorrenciaNomeRepetido>();
            var distintosPorNome = new Dictionary<string, List<PontoCoordenada>>(StringComparer.OrdinalIgnoreCase);

            foreach (var p in pontos)
            {
                string nome = p.Nome.Trim();
                if (!distintosPorNome.TryGetValue(nome, out var distintos))
                {
                    distintosPorNome[nome] = new List<PontoCoordenada> { p };
                    continue;
                }

                var maisProximo = distintos.MinBy(q => DistanciaHorizontal(p, q))!;
                double d = DistanciaHorizontal(p, maisProximo);
                var tipo = d <= limite + 1e-12 ? TipoNomeRepetido.MesmoPontoMedidoDeNovo : TipoNomeRepetido.PontoDiferente;

                ocorrencias.Add(new OcorrenciaNomeRepetido(nome, maisProximo, p, tipo, d, p.Z - maisProximo.Z));
                if (tipo == TipoNomeRepetido.PontoDiferente)
                {
                    distintos.Add(p);
                }
            }

            return new ClassificacaoNomesRepetidos(limite, ocorrencias, DetectarNoMesmoLugar(pontos));
        }

        /// <summary>
        /// Numera os pontos diferentes que dividem um nome (2, 3, …) para o desenho e as exportações.
        /// Zera a numeração de todos os pontos da lista antes, para refletir um limite alterado.
        /// </summary>
        public static void AplicarNomesDeExibicao(IReadOnlyList<PontoCoordenada>? irradiacoes, ClassificacaoNomesRepetidos classificacao)
        {
            ArgumentNullException.ThrowIfNull(classificacao);
            if (irradiacoes == null) return;

            foreach (var p in irradiacoes) p.OcorrenciaNomeRepetido = classificacao.OrdemPontoDiferente(p);
        }

        public static ClassificacaoNomesRepetidos ClassificarEAplicar(IReadOnlyList<PontoCoordenada>? irradiacoes, double limiteMetros)
        {
            var c = Classificar(irradiacoes, limiteMetros);
            AplicarNomesDeExibicao(irradiacoes, c);
            return c;
        }

        /// <summary>Visadas de detalhe com nome; ré, vante e pontos de controle têm conferências próprias.</summary>
        private static bool EntraNaClassificacao(PontoCoordenada p)
        {
            if (p == null || p.EhPontoPoligonal || string.IsNullOrWhiteSpace(p.Nome)) return false;
            string? purpose = p.LeituraOrigem?.Purpose;
            return !string.Equals(purpose, "re", StringComparison.OrdinalIgnoreCase) &&
                   !string.Equals(purpose, "vante", StringComparison.OrdinalIgnoreCase) &&
                   !string.Equals(purpose, "check", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Pares de nomes diferentes a menos de 1 cm, por grade espacial (linear no número de pontos).</summary>
        private static List<PontosNoMesmoLugar> DetectarNoMesmoLugar(List<PontoCoordenada> pontos)
        {
            const double celula = DistanciaPontoDuplicadoMetros;
            var grade = new Dictionary<(long, long), List<PontoCoordenada>>();
            var pares = new List<PontosNoMesmoLugar>();

            foreach (var p in pontos)
            {
                long cx = (long)Math.Floor(p.X / celula);
                long cy = (long)Math.Floor(p.Y / celula);

                for (long dx = -1; dx <= 1; dx++)
                for (long dy = -1; dy <= 1; dy++)
                {
                    if (!grade.TryGetValue((cx + dx, cy + dy), out var vizinhos)) continue;
                    foreach (var q in vizinhos)
                    {
                        if (string.Equals(p.Nome.Trim(), q.Nome.Trim(), StringComparison.OrdinalIgnoreCase)) continue;
                        double d = DistanciaHorizontal(p, q);
                        if (d < DistanciaPontoDuplicadoMetros) pares.Add(new PontosNoMesmoLugar(q, p, d));
                    }
                }

                if (!grade.TryGetValue((cx, cy), out var lista)) grade[(cx, cy)] = lista = new List<PontoCoordenada>();
                lista.Add(p);
            }

            return pares;
        }

        private static double DistanciaHorizontal(PontoCoordenada a, PontoCoordenada b)
        {
            double dx = a.X - b.X, dy = a.Y - b.Y;
            return Math.Sqrt(dx * dx + dy * dy);
        }
    }
}
