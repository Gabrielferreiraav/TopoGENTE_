using System;
using System.Collections.Generic;
using System.Linq;
using TopoGente.Core.Entities;
using TopoGente.Core.Utilities;

namespace TopoGente.Core.Services;

/// <summary>Como as observações de cada lance são tiradas da caderneta.</summary>
public enum ModoObservacoesLanceEnum
{
    /// <summary>Produção: ângulos pela média das séries (5.2.11) e DH/DN pelas medições redundantes (D9).</summary>
    Redundantes,

    /// <summary>Só a visada de vante da 1ª série de cada lance — o que o Civil 3D usa. Para conferir o algoritmo.</summary>
    SoVante
}

/// <summary>
/// T7: calcula uma secundária detectada (T4) a partir da PP aprovada (T6). Pontos fixos (partida, ré, chegada e
/// orientação de chegada) vêm das coordenadas compensadas da PP (D3); tolerâncias da classe PS (D4); sem orientação
/// na chegada, só linear e cota (D2). Registra o cálculo no estado da rede com a versão da PP usada.
/// </summary>
public static class CalculoPoligonalSecundariaService
{
    public static ResultadoPoligonal Calcular(
        CalculoRedePoligonal rede,
        PoligonalDetectada ps,
        IReadOnlyList<Estacao> todasEstacoes,
        IReadOnlyList<PontoCoordenada> principalCompensada,
        PerfilInstrumento perfil,
        IReadOnlyCollection<DecisaoExclusaoMedicao>? decisoes = null,
        ParametrosTolerancia? tolerancias = null)
    {
        ArgumentNullException.ThrowIfNull(rede);
        ArgumentNullException.ThrowIfNull(ps);
        rede.ExigirPrincipalAprovada(ps.Nome);

        var entrada = Preparar(ps, todasEstacoes, principalCompensada, perfil, decisoes, tolerancias, ModoObservacoesLanceEnum.Redundantes)
            with { VersaoPrincipalUsada = rede.VersaoPrincipal };
        var resultado = CalculadoraPoligonalApoiada.Calcular(entrada);
        rede.RegistrarCalculoSecundaria(ps.Nome, resultado.Aprovada, resultado.PendenteAceiteRt);
        return resultado;
    }

    /// <summary>Monta a entrada do cálculo (sem verificar o estado da rede).</summary>
    /// <param name="azimutePartidaReGraus">Para reproduzir outra orientação (ex.: a do Civil); null = pelas coordenadas da PP (D3).</param>
    public static EntradaPoligonalApoiada Preparar(
        PoligonalDetectada ps,
        IReadOnlyList<Estacao> todasEstacoes,
        IReadOnlyList<PontoCoordenada> principalCompensada,
        PerfilInstrumento perfil,
        IReadOnlyCollection<DecisaoExclusaoMedicao>? decisoes,
        ParametrosTolerancia? tolerancias,
        ModoObservacoesLanceEnum modo,
        double? azimutePartidaReGraus = null)
    {
        ArgumentNullException.ThrowIfNull(ps);
        ArgumentNullException.ThrowIfNull(todasEstacoes);
        ArgumentNullException.ThrowIfNull(principalCompensada);
        ArgumentNullException.ThrowIfNull(perfil);

        if (ps.Tipo == TipoPoligonalDetectadaEnum.Aberta || ps.Chegada == null)
            throw new DadosInsuficientesException($"A poligonal '{ps.Nome}' é aberta: não chega a nenhum ponto conhecido e não pode ser compensada.");
        if (string.IsNullOrWhiteSpace(ps.Re))
            throw new DadosInsuficientesException($"A poligonal '{ps.Nome}' não tem ré na partida.");

        var fixos = new Dictionary<string, PontoCoordenada>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in principalCompensada) fixos.TryAdd(p.Nome.Trim(), p);
        PontoCoordenada Fixo(string nome, string papel) => fixos.TryGetValue(nome.Trim(), out var p)
            ? p
            : throw new DadosInsuficientesException($"'{nome}' ({papel} da {ps.Nome}) não é vértice compensado da poligonal principal.");

        var partida = Fixo(ps.Partida, "partida");
        var re = Fixo(ps.Re!, "ré");
        var chegada = Fixo(ps.Chegada, "chegada");

        var lances = new List<ObservacaoLance>();
        for (int k = 0; k < ps.Lances.Count; k++)
        {
            var lance = ps.Lances[k];
            string nomeRe = k == 0 ? ps.Re! : ps.Lances[k - 1].De;
            lances.Add(ObservarLance(lance, nomeRe, todasEstacoes, perfil, decisoes, modo));
        }

        OrientacaoNaChegada? orientacao = null;
        if (ps.OrientacaoChegada != null)
        {
            var angulo = AnguloNaChegada(ps, todasEstacoes)
                ?? throw new DadosInsuficientesException($"A {ps.Nome} tem orientação na chegada ({ps.OrientacaoChegada}), mas a visada não foi encontrada.");
            orientacao = new OrientacaoNaChegada(angulo, Fixo(ps.OrientacaoChegada, "orientação de chegada"));
        }

        double azimute = azimutePartidaReGraus
            ?? GeometriaTopograficaHelper.CalcularAzimutePorCoordenadas(partida.X, partida.Y, re.X, re.Y);

        return new EntradaPoligonalApoiada
        {
            Nome = ps.Nome,
            Tipo = ps.Tipo,
            Partida = partida,
            NomeRe = ps.Re!,
            AzimutePartidaReGraus = azimute,
            OrigemAzimute = azimutePartidaReGraus.HasValue ? "informado" : "coordenadas compensadas da poligonal principal",
            Lances = lances,
            Chegada = chegada,
            OrientacaoChegada = orientacao,
            Tolerancias = tolerancias ?? ParametrosTolerancia.PoligonalSecundariaPS
        };
    }

    private static ObservacaoLance ObservarLance(
        LanceDetectado lance, string nomeRe, IReadOnlyList<Estacao> todasEstacoes, PerfilInstrumento perfil,
        IReadOnlyCollection<DecisaoExclusaoMedicao>? decisoes, ModoObservacoesLanceEnum modo)
    {
        var (estacao, vante) = LeituraPorLinha(todasEstacoes, lance.LinhaVisada)
            ?? throw new DadosInsuficientesException($"Visada {lance.De} → {lance.Para} (linha {lance.LinhaVisada}) não encontrada.");
        var leituraRe = ReAntes(estacao, nomeRe, vante.OrdemArquivo)
            ?? throw new DadosInsuficientesException($"Ré '{nomeRe}' da estação {lance.De} não encontrada antes da linha {vante.OrdemArquivo}.");

        double angulo = GeometriaTopograficaHelper.Normalizar360(vante.AnguloHorizontal - leituraRe.AnguloHorizontal);
        string origemAngulo = "série única";
        double dh = GeometriaTopograficaHelper.CalcularDistanciaHorizontal(vante.DistanciaInclinada, vante.AnguloVertical);
        double hi = vante.AlturaInstrumento > 0 ? vante.AlturaInstrumento : estacao.AlturaInstrumento;
        double dn = GeometriaTopograficaHelper.CalcularDesnivel(vante.DistanciaInclinada, vante.AnguloVertical, hi, vante.AlturaPrisma);
        string origemDistancia = "vante única";

        if (modo == ModoObservacoesLanceEnum.Redundantes)
        {
            var combinado = CombinadorSeriesAngulares.Combinar(todasEstacoes, lance.De, nomeRe, lance.Para, perfil);
            if (combinado != null)
            {
                angulo = combinado.AnguloAdotadoGraus;
                origemAngulo = $"média de {combinado.SeriesAceitas} séries";
            }
            var redundante = AvaliadorMedicoesLance.Avaliar(todasEstacoes, lance.De, lance.Para, perfil, decisoes);
            if (redundante != null)
            {
                dh = redundante.DistanciaHorizontal.ValorAdotado;
                dn = redundante.Desnivel.ValorAdotado;
                origemDistancia = $"média de {redundante.DistanciaHorizontal.Medicoes.Count} medições";
            }
        }

        return new ObservacaoLance(lance.De, lance.Para, angulo, dh, dn, $"ângulo: {origemAngulo}; DH/DN: {origemDistancia}");
    }

    /// <summary>Ângulo medido na reocupação da chegada: da última estação (ré) para o ponto de orientação.</summary>
    private static double? AnguloNaChegada(PoligonalDetectada ps, IReadOnlyList<Estacao> todasEstacoes)
    {
        string ultima = ps.Estacoes[^2];
        int depoisDe = ps.Lances[^1].LinhaVisada;
        foreach (var e in todasEstacoes.Where(e => Mesmo(e.Nome, ps.Chegada)))
        {
            var orient = e.Leituras.Where(l => l.OrdemArquivo > depoisDe && Mesmo(l.PontoVisado, ps.OrientacaoChegada) && l.DistanciaInclinada > 0)
                .OrderBy(l => l.OrdemArquivo).FirstOrDefault();
            if (orient == null) continue;
            var re = ReAntes(e, ultima, orient.OrdemArquivo);
            if (re != null) return GeometriaTopograficaHelper.Normalizar360(orient.AnguloHorizontal - re.AnguloHorizontal);
        }
        return null;
    }

    private static (Estacao Estacao, LeituraEstacaoTotal Leitura)? LeituraPorLinha(IReadOnlyList<Estacao> estacoes, int linha)
    {
        foreach (var e in estacoes)
            foreach (var l in e.Leituras)
                if (l.OrdemArquivo == linha) return (e, l);
        return null;
    }

    /// <summary>Última leitura de ré ao ponto antes da linha; sem leitura marcada como ré, qualquer visada a ele.</summary>
    private static LeituraEstacaoTotal? ReAntes(Estacao estacao, string nomeRe, int linha)
    {
        var antes = estacao.Leituras.Where(l => l.OrdemArquivo < linha && Mesmo(l.PontoVisado, nomeRe)).OrderBy(l => l.OrdemArquivo).ToList();
        return antes.LastOrDefault(EhRe) ?? antes.LastOrDefault();
    }

    private static bool EhRe(LeituraEstacaoTotal l) =>
        l.Tipo is TipoLeitura.Re or TipoLeitura.ReLocal || string.Equals(l.Purpose, "re", StringComparison.OrdinalIgnoreCase);

    private static bool Mesmo(string? a, string? b) =>
        a != null && b != null && string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
}
