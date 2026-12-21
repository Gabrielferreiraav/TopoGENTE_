using System;
using TopoGente.Core.Entities;

namespace TopoGente.Core.Services;

/// <summary>
/// Desvios-padrão a priori de cada observação pelo modelo simplificado do Anexo E da NBR 13133:2021 (E.1),
/// a partir do <see cref="PerfilInstrumento"/> (D10/D12/T14). Funções puras, sem estado.
/// </summary>
/// <remarks>
/// <para><b>n</b> é o número de leituras de cada observação, como no exemplo E.2: uma série conjugada (PD e PI)
/// conta n = 2; uma leitura só em PD conta n = 1.</para>
/// <para>Conferido com o exemplo E.2 da norma (σDI 4,3 mm; σZ 5″; σDH 4,3 mm; σc 17,5″; σI 18,9″) e com os
/// desvios-padrão que o Civil 3D gravou no <c>.lsi</c> da caderneta cadernetadecampo.FBK.</para>
/// <para>Leitura do texto da norma: no σ do ângulo, o efeito de nivelamento entra como σn²/n e o termo de
/// centragem do instrumento em σc é dividido por 2. O exemplo E.2 tem σn = 0 e não desempata o primeiro ponto;
/// o segundo é confirmado pelos 17,5″ do exemplo.</para>
/// </remarks>
public static class ModeloErroAPriori
{
    /// <summary>Segundos de arco por radiano (648 000/π).</summary>
    public const double Rho = 648000.0 / Math.PI;

    /// <summary>σDI = √(εi² + εr² + PNlin²/n), em mm, com PNlin = a + b·DI.</summary>
    public static double SigmaDistanciaInclinadaMm(PerfilInstrumento perfil, double distanciaInclinadaM, int n)
    {
        ArgumentNullException.ThrowIfNull(perfil);
        ExigirN(n);
        double pnLin = perfil.PrecisaoNominalLinearMm(distanciaInclinadaM);
        return Math.Sqrt(Quad(perfil.CentragemInstrumentoMm) + Quad(perfil.CentragemRefletorMm) + Quad(pnLin) / n);
    }

    /// <summary>σZ = √((2·PNang² + σcomp²)/n), em ″.</summary>
    public static double SigmaZenitalSegundos(PerfilInstrumento perfil, int n)
    {
        ArgumentNullException.ThrowIfNull(perfil);
        ExigirN(n);
        return Math.Sqrt((2 * Quad(perfil.DesvioDirecaoSegundos) + Quad(perfil.CompensadorSegundos)) / n);
    }

    /// <summary>σDH = √((sen Z · σDI)² + (DI · cos Z · σZ/ρ)²), em mm.</summary>
    public static double SigmaDistanciaHorizontalMm(double distanciaInclinadaM, double zenitalGraus, double sigmaDiMm, double sigmaZSegundos)
    {
        double z = zenitalGraus * Math.PI / 180.0;
        double termoZ = distanciaInclinadaM * 1000.0 * Math.Cos(z) * sigmaZSegundos / Rho;
        return Math.Sqrt(Quad(Math.Sin(z) * sigmaDiMm) + Quad(termoZ));
    }

    /// <summary>
    /// σ do desnível trigonométrico de uma visada, em mm: DN = DI·cos Z + hi − hs, então
    /// σDN = √((cos Z · σDI)² + (DI · sen Z · σZ/ρ)² + σhi² + σhs²) (propagação de F.3, com as alturas do perfil).
    /// </summary>
    public static double SigmaDesnivelMm(PerfilInstrumento perfil, double distanciaInclinadaM, double zenitalGraus, int n)
    {
        ArgumentNullException.ThrowIfNull(perfil);
        double z = zenitalGraus * Math.PI / 180.0;
        double sDi = SigmaDistanciaInclinadaMm(perfil, distanciaInclinadaM, n);
        double sZ = SigmaZenitalSegundos(perfil, n);
        double termoZ = distanciaInclinadaM * 1000.0 * Math.Sin(z) * sZ / Rho;
        return Math.Sqrt(Quad(Math.Cos(z) * sDi) + Quad(termoZ) + Quad(perfil.AlturaInstrumentoMm) + Quad(perfil.AlturaSinalMm));
    }

    /// <summary>σn = σcomp · √(cot² Zré + cot² Z), em ″: efeito do nivelamento do instrumento no ângulo horizontal.</summary>
    public static double SigmaNivelamentoSegundos(PerfilInstrumento perfil, double zenitalReGraus, double zenitalVanteGraus)
    {
        ArgumentNullException.ThrowIfNull(perfil);
        return perfil.CompensadorSegundos * Math.Sqrt(Quad(Cot(zenitalReGraus)) + Quad(Cot(zenitalVanteGraus)));
    }

    /// <summary>
    /// σc, em ″: efeito das centragens no ângulo horizontal,
    /// ρ·√( εr²·(DHré² + DH²)/(DHré·DH)² + εi²·DHpv_ré²/(2·(DHré·DH)²) ), com DHpv_ré pela lei dos cossenos.
    /// </summary>
    /// <param name="distanciaReM">DHré: estação → ré (m).</param>
    /// <param name="distanciaVanteM">DH: estação → vante (m).</param>
    /// <param name="anguloHorizontalGraus">I: ângulo horizontal da ré para a vante (graus).</param>
    public static double SigmaCentragemSegundos(PerfilInstrumento perfil, double distanciaReM, double distanciaVanteM, double anguloHorizontalGraus)
    {
        ArgumentNullException.ThrowIfNull(perfil);
        if (!(distanciaReM > 0) || !(distanciaVanteM > 0))
            throw new ArgumentOutOfRangeException(nameof(distanciaReM), "As distâncias à ré e à vante devem ser maiores que zero.");

        double i = anguloHorizontalGraus * Math.PI / 180.0;
        double dhPvRe2 = Quad(distanciaReM) + Quad(distanciaVanteM) - 2 * distanciaReM * distanciaVanteM * Math.Cos(i);
        double produto2 = Quad(distanciaReM * distanciaVanteM);

        double er = perfil.CentragemRefletorMm / 1000.0;
        double ei = perfil.CentragemInstrumentoMm / 1000.0;
        double termoRefletor = Quad(er) * (Quad(distanciaReM) + Quad(distanciaVanteM)) / produto2;
        double termoInstrumento = Quad(ei) * Math.Max(dhPvRe2, 0) / (2 * produto2);
        return Rho * Math.Sqrt(termoRefletor + termoInstrumento);
    }

    /// <summary>σI = √(4/n · PNang² + σn²/n + σc²), em ″: desvio-padrão do ângulo horizontal médio.</summary>
    public static double SigmaAnguloHorizontalSegundos(PerfilInstrumento perfil, int n, double sigmaNivelamentoSegundos, double sigmaCentragemSegundos)
    {
        ArgumentNullException.ThrowIfNull(perfil);
        ExigirN(n);
        return Math.Sqrt(4.0 / n * Quad(perfil.DesvioDirecaoSegundos) + Quad(sigmaNivelamentoSegundos) / n + Quad(sigmaCentragemSegundos));
    }

    /// <summary>σI de um ângulo de poligonal a partir da geometria (centragem incluída; nivelamento só com os zenitais).</summary>
    public static double SigmaAnguloHorizontalSegundos(PerfilInstrumento perfil, int n,
        double distanciaReM, double distanciaVanteM, double anguloHorizontalGraus,
        double? zenitalReGraus = null, double? zenitalVanteGraus = null)
    {
        double sigmaN = zenitalReGraus is double zr && zenitalVanteGraus is double zv
            ? SigmaNivelamentoSegundos(perfil, zr, zv)
            : 0.0;
        double sigmaC = SigmaCentragemSegundos(perfil, distanciaReM, distanciaVanteM, anguloHorizontalGraus);
        return SigmaAnguloHorizontalSegundos(perfil, n, sigmaN, sigmaC);
    }

    private static double Cot(double graus)
    {
        double t = Math.Tan(graus * Math.PI / 180.0);
        return Math.Abs(t) < 1e-12 ? 0.0 : 1.0 / t;
    }

    private static double Quad(double x) => x * x;

    private static void ExigirN(int n)
    {
        if (n < 1) throw new ArgumentOutOfRangeException(nameof(n), n, "O número de leituras deve ser pelo menos 1.");
    }
}
