using System;
using System.Collections.Generic;
using System.Linq;
using TopoGente.Core.Entities;
using TopoGente.Core.Utilities;

namespace TopoGente.Core.Services;

/// <summary>Observações de um lance da poligonal apoiada: ângulo na estação De (ré → vante), DH e DN.</summary>
/// <param name="AnguloHorizontalGraus">Ângulo horário medido em De, da ré (estação anterior) para Para.</param>
/// <param name="Origem">De onde veio o valor (ex.: "média de 2 séries", "média de 2 medições", "vante única").</param>
/// <param name="Precisao">Desvios-padrão a priori dos valores adotados (Anexo E); null quando não calculados.</param>
public sealed record ObservacaoLance(string De, string Para, double AnguloHorizontalGraus, double DistanciaHorizontalM, double DesnivelM, string Origem,
    PrecisaoObservacao? Precisao = null);

/// <summary>
/// Desvios-padrão a priori (NBR 13133:2021, Anexo E) dos valores adotados de um lance: ângulo na estação De, DH e DN.
/// Média de m medições independentes (ocupações diferentes): σ = √(Σσᵢ²)/m.
/// </summary>
public sealed record PrecisaoObservacao(double SigmaAnguloSegundos, double SigmaDistanciaHorizontalMm, double SigmaDesnivelMm);

/// <summary>Ângulo medido na chegada, da última estação para um ponto conhecido: dá o fechamento angular.</summary>
public sealed record OrientacaoNaChegada(double AnguloHorizontalGraus, PontoCoordenada PontoOrientacao);

/// <summary>Entrada do cálculo de uma poligonal apoiada em pontos fixos (PS, D2/D3/D4).</summary>
public sealed record EntradaPoligonalApoiada
{
    public required string Nome { get; init; }
    public required TipoPoligonalDetectadaEnum Tipo { get; init; }

    /// <summary>Partida fixa (vértice compensado da PP).</summary>
    public required PontoCoordenada Partida { get; init; }
    public required string NomeRe { get; init; }

    /// <summary>Azimute partida → ré (D3: pelas coordenadas compensadas da PP).</summary>
    public required double AzimutePartidaReGraus { get; init; }
    public string OrigemAzimute { get; init; } = "coordenadas compensadas da poligonal principal";

    public required IReadOnlyList<ObservacaoLance> Lances { get; init; }

    /// <summary>Chegada fixa (a própria partida no laço).</summary>
    public required PontoCoordenada Chegada { get; init; }

    /// <summary>Null: sem visada de orientação na chegada → sem fechamento angular (D2).</summary>
    public OrientacaoNaChegada? OrientacaoChegada { get; init; }

    public required ParametrosTolerancia Tolerancias { get; init; }
    public string? VersaoPrincipalUsada { get; init; }
}

/// <summary>Resultado de uma poligonal (T7): fechamentos, tolerâncias, vértices brutos e compensados.</summary>
public sealed record ResultadoPoligonal
{
    public required string Nome { get; init; }
    public required TipoPoligonalDetectadaEnum Tipo { get; init; }
    public required IReadOnlyList<ObservacaoLance> Lances { get; init; }

    /// <summary>Partida, vértices e chegada calculados sem compensação (a chegada é a calculada).</summary>
    public required IReadOnlyList<PontoCoordenada> PontosBrutos { get; init; }

    /// <summary>Partida, vértices compensados e chegada fixa.</summary>
    public required IReadOnlyList<PontoCoordenada> PontosCompensados { get; init; }

    public double AzimutePartidaReGraus { get; init; }
    public string OrigemAzimute { get; init; } = string.Empty;

    public bool FechamentoAngularVerificavel { get; init; }
    /// <summary>Erro angular (″), calculado − conhecido; null sem orientação na chegada.</summary>
    public double? ErroAngularSegundos { get; init; }
    public double? ToleranciaAngularSegundos { get; init; }
    public bool AngularDentro { get; init; }

    /// <summary>Erro de fechamento (m), chegada calculada − chegada fixa.</summary>
    public double ErroE { get; init; }
    public double ErroN { get; init; }
    public double ErroLinear => Math.Sqrt(ErroE * ErroE + ErroN * ErroN);
    public double Perimetro { get; init; }
    public double PrecisaoDenominador => ErroLinear > 0 ? Perimetro / ErroLinear : double.PositiveInfinity;
    public double ToleranciaLinear { get; init; }
    public bool LinearDentro { get; init; }

    public double ErroCota { get; init; }
    public double ToleranciaCota { get; init; }
    public bool CotaDentro { get; init; }

    /// <summary>Compensada (linear e cota; angular só se verificável e dentro).</summary>
    public bool Compensada { get; init; }

    /// <summary>
    /// Aprovada sem ressalva: fechamentos verificáveis e dentro. Sem fechamento angular a PS nunca é aprovada
    /// sozinha (D2): fica pendente de aceite do responsável técnico (T19).
    /// </summary>
    public bool Aprovada => FechamentoAngularVerificavel && AngularDentro && LinearDentro && CotaDentro;

    public bool PendenteAceiteRt => !FechamentoAngularVerificavel && LinearDentro && CotaDentro;

    public string? VersaoPrincipalUsada { get; init; }
    public IReadOnlyList<string> Avisos { get; init; } = Array.Empty<string>();
}

/// <summary>
/// T7: cálculo de uma poligonal apoiada em pontos fixos (D2, D3, D4). Azimute da partida dado (D3: pelas
/// coordenadas compensadas da PP); ângulos horários na sequência; com orientação na chegada, fechamento angular
/// distribuído igualmente pelos ângulos (se dentro da tolerância); fechamento linear por Bowditch (proporcional à
/// distância acumulada) e cota pela mesma proporção — o mesmo que o Civil 3D faz (Compass Rule e "length weighted").
/// Sem orientação na chegada não há correção angular (D2).
/// </summary>
public static class CalculadoraPoligonalApoiada
{
    public static ResultadoPoligonal Calcular(EntradaPoligonalApoiada e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e.Lances.Count == 0) throw new DadosInsuficientesException($"A poligonal '{e.Nome}' não tem lances.");

        var avisos = new List<string>();
        int nAngulos = e.Lances.Count + (e.OrientacaoChegada != null ? 1 : 0);
        var angulos = e.Lances.Select(l => l.AnguloHorizontalGraus).ToArray();

        // ---------------- fechamento angular (só com orientação na chegada)
        double? erroAngSeg = null, tolAngSeg = null;
        bool angularDentro = false;
        double correcaoPorAngulo = 0.0;
        if (e.OrientacaoChegada is { } orientacao)
        {
            double azUltimo = Azimutes(e.AzimutePartidaReGraus, angulos).Last();
            double azCalc = GeometriaTopograficaHelper.Normalizar360(azUltimo + 180.0 + orientacao.AnguloHorizontalGraus);
            double azConhecido = GeometriaTopograficaHelper.CalcularAzimutePorCoordenadas(
                e.Chegada.X, e.Chegada.Y, orientacao.PontoOrientacao.X, orientacao.PontoOrientacao.Y);
            double erroGraus = Diferenca(azCalc, azConhecido);
            erroAngSeg = erroGraus * 3600.0;
            tolAngSeg = e.Tolerancias.CalcularToleranciaAngularSegundos(nAngulos);
            angularDentro = Math.Abs(erroAngSeg.Value) <= tolAngSeg.Value + 1e-9;
            if (angularDentro)
                correcaoPorAngulo = -erroGraus / nAngulos;
            else
                avisos.Add($"Fechamento angular {erroAngSeg:0.0}\" fora da tolerância {tolAngSeg:0.0}\": poligonal não compensada.");
        }
        else
        {
            avisos.Add("Sem visada de orientação na chegada: o fechamento angular não pôde ser calculado (NBR 13133:2021, 5.6.5 a) não atendido); só o linear e a cota foram compensados.");
        }

        var angulosCorrigidos = angulos.Select(a => a + correcaoPorAngulo).ToArray();

        // ---------------- coordenadas brutas (com os ângulos já corrigidos, se houver)
        var azimutes = Azimutes(e.AzimutePartidaReGraus, angulosCorrigidos);
        var brutos = new List<PontoCoordenada> { Copia(e.Partida, e.Partida.Nome) };
        double x = e.Partida.X, y = e.Partida.Y, z = e.Partida.Z;
        var acumulada = new List<double>();
        double perimetro = 0.0;
        for (int k = 0; k < e.Lances.Count; k++)
        {
            var (dx, dy) = GeometriaTopograficaHelper.CalcularProjecao(e.Lances[k].DistanciaHorizontalM, azimutes[k]);
            x += dx; y += dy; z += e.Lances[k].DesnivelM;
            perimetro += e.Lances[k].DistanciaHorizontalM;
            acumulada.Add(perimetro);
            brutos.Add(new PontoCoordenada { Nome = e.Lances[k].Para, X = x, Y = y, Z = z, EhPontoPoligonal = true });
        }

        double erroE = x - e.Chegada.X, erroN = y - e.Chegada.Y, erroZ = z - e.Chegada.Z;
        double tolLinear = e.Tolerancias.CalcularToleranciaLinearMetros(perimetro);
        double tolCota = e.Tolerancias.CalcularToleranciaAltimetricaMetros(perimetro);
        bool linearDentro = Math.Sqrt(erroE * erroE + erroN * erroN) <= tolLinear + 1e-12;
        bool cotaDentro = Math.Abs(erroZ) <= tolCota + 1e-12;
        bool angularOk = e.OrientacaoChegada == null || angularDentro;
        bool compensar = angularOk && linearDentro && cotaDentro;
        if (!linearDentro) avisos.Add($"Fechamento linear {Math.Sqrt(erroE * erroE + erroN * erroN) * 1000:0.0} mm acima da tolerância {tolLinear * 1000:0.0} mm.");
        if (!cotaDentro) avisos.Add($"Fechamento de cota {erroZ * 1000:0.0} mm acima da tolerância {tolCota * 1000:0.0} mm.");

        // ---------------- Bowditch (linear) e cota proporcional à distância acumulada
        var compensados = new List<PontoCoordenada> { Copia(e.Partida, e.Partida.Nome) };
        for (int k = 0; k < e.Lances.Count; k++)
        {
            var b = brutos[k + 1];
            bool ultimo = k == e.Lances.Count - 1;
            if (ultimo)
            {
                compensados.Add(Copia(e.Chegada, e.Lances[k].Para)); // chegada fixa
                continue;
            }
            double f = compensar ? acumulada[k] / perimetro : 0.0;
            compensados.Add(new PontoCoordenada
            {
                Nome = b.Nome,
                X = b.X - erroE * f,
                Y = b.Y - erroN * f,
                Z = b.Z - erroZ * f,
                EhPontoPoligonal = true
            });
        }

        return new ResultadoPoligonal
        {
            Nome = e.Nome,
            Tipo = e.Tipo,
            Lances = e.Lances,
            PontosBrutos = brutos,
            PontosCompensados = compensados,
            AzimutePartidaReGraus = e.AzimutePartidaReGraus,
            OrigemAzimute = e.OrigemAzimute,
            FechamentoAngularVerificavel = e.OrientacaoChegada != null,
            ErroAngularSegundos = erroAngSeg,
            ToleranciaAngularSegundos = tolAngSeg,
            AngularDentro = angularDentro,
            ErroE = erroE,
            ErroN = erroN,
            Perimetro = perimetro,
            ToleranciaLinear = tolLinear,
            LinearDentro = linearDentro,
            ErroCota = erroZ,
            ToleranciaCota = tolCota,
            CotaDentro = cotaDentro,
            Compensada = compensar,
            VersaoPrincipalUsada = e.VersaoPrincipalUsada,
            Avisos = avisos
        };
    }

    /// <summary>Azimute de cada lance: az(k) = az(k−1) + 180° + ângulo(k), com az(−1) = partida → ré − 180°.</summary>
    private static List<double> Azimutes(double azimutePartidaRe, IReadOnlyList<double> angulos)
    {
        var lista = new List<double>(angulos.Count);
        double az = GeometriaTopograficaHelper.Normalizar360(azimutePartidaRe + angulos[0]);
        lista.Add(az);
        for (int k = 1; k < angulos.Count; k++)
        {
            az = GeometriaTopograficaHelper.Normalizar360(az + 180.0 + angulos[k]);
            lista.Add(az);
        }
        return lista;
    }

    private static PontoCoordenada Copia(PontoCoordenada p, string nome) =>
        new() { Nome = nome, X = p.X, Y = p.Y, Z = p.Z, EhPontoPoligonal = true };

    private static double Diferenca(double a, double b)
    {
        double d = (a - b) % 360.0;
        if (d > 180.0) d -= 360.0;
        if (d <= -180.0) d += 360.0;
        return d;
    }
}
