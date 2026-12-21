using System;
using System.Collections.Generic;
using System.Linq;
using TopoGente.Core.Entities;
using TopoGente.Core.Utilities;

namespace TopoGente.Core.Services;

/// <summary>Distância medida da partida da PS até um vértice da PP × a calculada pelas coordenadas compensadas.</summary>
public sealed record ControleDistanciaPs(string Estacao, string Ponto, int Linha, double MedidaM, double PelasCoordenadasM, double SigmaMm)
{
    public double DiferencaMm => (MedidaM - PelasCoordenadasM) * 1000.0;
    public double RazaoSigma => SigmaMm > 0 ? Math.Abs(DiferencaMm) / SigmaMm : 0.0;
}

/// <summary>Ângulo medido na partida entre a ré e outro vértice da PP × o calculado pelas coordenadas compensadas.</summary>
public sealed record ControleAnguloPs(string Re, string Estacao, string Ponto, double MedidoGraus, double PelasCoordenadasGraus, double SigmaSegundos)
{
    public double DiferencaSegundos
    {
        get
        {
            double d = (MedidoGraus - PelasCoordenadasGraus) % 360.0;
            if (d > 180.0) d -= 360.0;
            if (d < -180.0) d += 360.0;
            return d * 3600.0;
        }
    }

    public double RazaoSigma => SigmaSegundos > 0 ? Math.Abs(DiferencaSegundos) / SigmaSegundos : 0.0;
}

public sealed record ControlesSubstitutos(IReadOnlyList<ControleDistanciaPs> Distancias, IReadOnlyList<ControleAnguloPs> Angulos)
{
    public bool Vazio => Distancias.Count == 0 && Angulos.Count == 0;
}

/// <summary>
/// T9 (D2 d): controles que substituem, em parte, o fechamento angular ausente da PS. Na ocupação de partida da PS:
/// a distância medida até cada vértice da PP visado × a distância pelas coordenadas compensadas; e, se a estação
/// visou dois vértices da PP (a ré e outro), o ângulo entre eles × o ângulo pelas coordenadas. Confere a ocupação e a
/// orientação da partida — não a vante seguinte nem o resto da PS.
/// </summary>
public static class ControlesSubstitutosPsService
{
    public static ControlesSubstitutos Avaliar(
        PoligonalDetectada ps, IReadOnlyList<Estacao> todasEstacoes, IReadOnlyList<PontoCoordenada> principalCompensada, PerfilInstrumento perfil)
    {
        ArgumentNullException.ThrowIfNull(ps);
        ArgumentNullException.ThrowIfNull(todasEstacoes);
        ArgumentNullException.ThrowIfNull(principalCompensada);
        ArgumentNullException.ThrowIfNull(perfil);

        var fixos = new Dictionary<string, PontoCoordenada>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in principalCompensada) fixos.TryAdd(p.Nome.Trim(), p);

        var distancias = new List<ControleDistanciaPs>();
        var angulos = new List<ControleAnguloPs>();
        if (ps.Lances.Count == 0 || string.IsNullOrWhiteSpace(ps.Re) || !fixos.TryGetValue(ps.Partida, out var partida))
            return new ControlesSubstitutos(distancias, angulos);

        // Ocupação de partida: a que contém a 1ª vante da PS.
        var estacao = todasEstacoes.FirstOrDefault(e => e.Leituras.Any(l => l.OrdemArquivo == ps.Lances[0].LinhaVisada));
        if (estacao == null) return new ControlesSubstitutos(distancias, angulos);

        // 1ª visada com distância a cada vértice da PP (a ré medida e outros vértices), na ordem da caderneta.
        var medidas = estacao.Leituras
            .Where(l => l.DistanciaInclinada > 0 && fixos.ContainsKey(l.PontoVisado.Trim()) && !Mesmo(l.PontoVisado, ps.Partida))
            .GroupBy(l => l.PontoVisado.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderBy(l => l.OrdemArquivo).First())
            .OrderBy(l => l.OrdemArquivo)
            .ToList();

        foreach (var l in medidas)
        {
            var alvo = fixos[l.PontoVisado.Trim()];
            double dh = GeometriaTopograficaHelper.CalcularDistanciaHorizontal(l.DistanciaInclinada, l.AnguloVertical);
            double dhCoord = Math.Sqrt(Math.Pow(alvo.X - partida.X, 2) + Math.Pow(alvo.Y - partida.Y, 2));
            double sDi = ModeloErroAPriori.SigmaDistanciaInclinadaMm(perfil, l.DistanciaInclinada, 1);
            double sZ = ModeloErroAPriori.SigmaZenitalSegundos(perfil, 1);
            double sDh = ModeloErroAPriori.SigmaDistanciaHorizontalMm(l.DistanciaInclinada, l.AnguloVertical, sDi, sZ);
            distancias.Add(new ControleDistanciaPs(estacao.Nome, alvo.Nome, l.OrdemArquivo, dh, dhCoord, sDh));
        }

        // Ângulo ré → outro vértice da PP: direção da ré (BS ou visada à ré) e direção do outro vértice.
        var re = estacao.Leituras.Where(l => Mesmo(l.PontoVisado, ps.Re)).OrderBy(l => l.OrdemArquivo).FirstOrDefault();
        if (re != null && fixos.TryGetValue(ps.Re!, out var pontoRe))
        {
            double azRe = GeometriaTopograficaHelper.CalcularAzimutePorCoordenadas(partida.X, partida.Y, pontoRe.X, pontoRe.Y);
            double dRe = Math.Sqrt(Math.Pow(pontoRe.X - partida.X, 2) + Math.Pow(pontoRe.Y - partida.Y, 2));
            foreach (var l in medidas.Where(l => !Mesmo(l.PontoVisado, ps.Re)))
            {
                var alvo = fixos[l.PontoVisado.Trim()];
                double medido = GeometriaTopograficaHelper.Normalizar360(l.AnguloHorizontal - re.AnguloHorizontal);
                double azAlvo = GeometriaTopograficaHelper.CalcularAzimutePorCoordenadas(partida.X, partida.Y, alvo.X, alvo.Y);
                double calculado = GeometriaTopograficaHelper.Normalizar360(azAlvo - azRe);
                double dAlvo = Math.Sqrt(Math.Pow(alvo.X - partida.X, 2) + Math.Pow(alvo.Y - partida.Y, 2));
                double sigma = ModeloErroAPriori.SigmaAnguloHorizontalSegundos(perfil, 1, dRe, dAlvo, medido);
                angulos.Add(new ControleAnguloPs(ps.Re!, estacao.Nome, alvo.Nome, medido, calculado, sigma));
            }
        }

        return new ControlesSubstitutos(distancias, angulos);
    }

    private static bool Mesmo(string? a, string? b) =>
        a != null && b != null && string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
}
