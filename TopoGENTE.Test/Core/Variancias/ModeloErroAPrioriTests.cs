using System;
using TopoGente.Core.Entities;
using TopoGente.Core.Services;
using Xunit;

namespace TopoGente.Test
{
    /// <summary>
    /// T14: perfil de instrumento (D12) e σ a priori de cada observação pelo Anexo E da NBR 13133:2021.
    /// Oráculos: o exemplo E.2 da própria norma e os desvios-padrão que o Civil 3D gravou no PRINCIPAL.lsi.
    /// </summary>
    public class ModeloErroAPrioriTests
    {
        private static double Gms(int g, int m, double s) => g + m / 60.0 + s / 3600.0;

        // ---------------------------------------------------------------- exemplo E.2 da NBR 13133:2021

        /// <summary>E.2: ET 2 mm + 2 ppm, PNang 5″, compensador 1″; base nivelante (1,5 mm); prisma em bastão (3,7 mm).</summary>
        private static readonly PerfilInstrumento PerfilExemploE2 = new PerfilInstrumento
        {
            Origem = OrigemPerfilInstrumentoEnum.Personalizado,
            DesvioDirecaoSegundos = 5.0,
            LinearConstanteMm = 2.0,
            LinearPpm = 2.0,
            CompensadorSegundos = 1.0,
            CentragemInstrumentoMm = PerfilInstrumento.CentragemBaseNivelanteMm,
            CentragemRefletorMm = PerfilInstrumento.CentragemBastaoMm
        }.Validar();

        /// <summary>
        /// A norma usa duas contas diferentes para a precisão nominal linear: o E.2 soma direto (2 mm + 2 ppm × 0,05 km =
        /// 2,1 mm) e o C.2 soma em quadratura (√(3² + (3 × 0,750)²) = 3,75 mm a 750 m). O programa adota a soma direta,
        /// como no E.2: dá σ igual ou maior (lado seguro) e a diferença só pesa em visadas longas (5,25 × 3,75 mm a 750 m).
        /// Se a escolha mudar, este teste é o que deve mudar junto.
        /// </summary>
        [Fact]
        public void PrecisaoLinear_SomaDiretaComoNoE2_NaoQuadraturaComoNoC2()
        {
            var c2 = new PerfilInstrumento
            {
                Origem = OrigemPerfilInstrumentoEnum.Personalizado,
                DesvioDirecaoSegundos = 5.0, LinearConstanteMm = 3.0, LinearPpm = 3.0, CompensadorSegundos = 1.0,
                CentragemInstrumentoMm = PerfilInstrumento.CentragemBaseNivelanteMm, CentragemRefletorMm = PerfilInstrumento.CentragemBastaoMm
            }.Validar();

            Assert.Equal(2.1, PerfilExemploE2.PrecisaoNominalLinearMm(50.324), 1);   // E.2: confere
            Assert.Equal(5.25, c2.PrecisaoNominalLinearMm(750.0), 2);                 // C.2 daria 3,75 mm
            double quadraturaC2 = Math.Sqrt(3.0 * 3.0 + Math.Pow(3.0 * 0.750, 2));
            Assert.Equal(3.75, quadraturaC2, 2);
            Assert.True(c2.PrecisaoNominalLinearMm(750.0) >= quadraturaC2);           // a soma direta nunca dá menos
        }

        [Fact]
        public void ExemploE2_DistanciaInclinadaZenitalEHorizontal()
        {
            const double di = 50.324;
            double zenital = Gms(89, 1, 23);

            Assert.Equal(2.1, PerfilExemploE2.PrecisaoNominalLinearMm(di), 1);

            double sDi = ModeloErroAPriori.SigmaDistanciaInclinadaMm(PerfilExemploE2, di, n: 2);
            double sZ = ModeloErroAPriori.SigmaZenitalSegundos(PerfilExemploE2, n: 2);
            double sDh = ModeloErroAPriori.SigmaDistanciaHorizontalMm(di, zenital, sDi, sZ);

            Assert.Equal(4.3, sDi, 1);   // norma: 4,3 mm
            Assert.Equal(5.0, sZ, 1);    // norma: 5″ (5,05)
            Assert.Equal(4.3, sDh, 1);   // norma: 4,3 mm
        }

        [Fact]
        public void ExemploE2_AnguloHorizontalComCentragemENivelamento()
        {
            double sN = ModeloErroAPriori.SigmaNivelamentoSegundos(PerfilExemploE2, Gms(88, 12, 9), Gms(89, 1, 23));
            double sC = ModeloErroAPriori.SigmaCentragemSegundos(PerfilExemploE2, 104.675, 50.317, Gms(98, 57, 32));
            double sI = ModeloErroAPriori.SigmaAnguloHorizontalSegundos(PerfilExemploE2, 2, sN, sC);

            Assert.True(sN < 0.05, $"σn = {sN}\" (norma: 0″)");
            Assert.InRange(sC, 17.45, 17.65);   // norma: 17,5″
            Assert.InRange(sI, 18.85, 19.05);   // norma: 18,9″
        }

        // ---------------------------------------------------------------- Civil 3D (PRINCIPAL.lsi)

        /// <summary>
        /// Parâmetros do Civil escritos no formato do Anexo E. O Civil não divide por 2 o termo de centragem do
        /// instrumento (o Anexo E divide), por isso 1,5 mm no Civil = 2,12 mm aqui; a distância do Civil (5 mm + 5 ppm
        /// somados em quadratura, sem centragem) equivale a 4,12 mm + 1,22 ppm com as centragens da norma.
        /// </summary>
        private static readonly PerfilInstrumento PerfilEquivalenteCivil = new PerfilInstrumento
        {
            Origem = OrigemPerfilInstrumentoEnum.Personalizado,
            DesvioDirecaoSegundos = 1.08,
            LinearConstanteMm = 4.12,
            LinearPpm = 1.22,
            CompensadorSegundos = 0.0,
            CentragemInstrumentoMm = 2.12,
            CentragemRefletorMm = 1.70
        }.Validar();

        [Theory]
        // ré-estação-vante: DHré, DHvante, ângulo, σ do .lsi (″)
        [InlineData(180.186, 93.797, 115.8317, 6.16)]   // M03-M00-M01
        [InlineData(210.276, 354.342, 40.2234, 2.81)]   // M01-M02-M03
        [InlineData(93.797, 210.276, 148.0230, 6.16)]   // M00-M01-M02
        [InlineData(354.342, 180.186, 55.9219, 3.06)]   // M02-M03-M00
        [InlineData(87.897, 120.502, 5.8729, 5.44)]     // A01-A02-M00
        [InlineData(180.186, 78.238, 41.7416, 5.54)]    // M03-M00-A00
        [InlineData(93.792, 87.897, 147.8828, 8.86)]    // A00-A01-A02
        [InlineData(78.238, 93.792, 20.5331, 6.44)]     // M00-A00-A01
        [InlineData(106.302, 158.584, 96.5660, 5.72)]   // B00-B01-M02
        [InlineData(58.542, 106.302, 142.8781, 10.33)]  // M01-B00-B01
        [InlineData(93.797, 58.542, 139.3200, 10.80)]   // M00-M01-B00
        public void Civil_SigmaAngular_ReproduzOLsiEmMeioSegundo(double dRe, double dVante, double angulo, double sigmaCivil)
        {
            double s = ModeloErroAPriori.SigmaAnguloHorizontalSegundos(PerfilEquivalenteCivil, n: 2, dRe, dVante, angulo);

            Assert.InRange(s, sigmaCivil - 0.5, sigmaCivil + 0.5);
        }

        [Theory]
        [InlineData(58.54, 5.0)]
        [InlineData(93.80, 5.0)]
        [InlineData(180.18, 5.1)]
        [InlineData(210.28, 5.1)]
        [InlineData(354.34, 5.3)]
        public void Civil_SigmaDistancia_ReproduzOLsiEmUmDecimoDeMilimetro(double distancia, double sigmaCivilMm)
        {
            double s = ModeloErroAPriori.SigmaDistanciaInclinadaMm(PerfilEquivalenteCivil, distancia, n: 1);

            Assert.InRange(s, sigmaCivilMm - 0.1, sigmaCivilMm + 0.1);
        }

        // ---------------------------------------------------------------- perfil (D12)

        [Theory]
        [InlineData(1, 2.0, 1.0)]
        [InlineData(2, 5.0, 2.0)]
        [InlineData(3, 10.0, 3.0)]
        public void ClasseNbr_PresetsDaTabela2(int classe, double direcao, double linear)
        {
            var p = PerfilInstrumento.ClasseNbr(classe);

            Assert.Equal(direcao, p.DesvioDirecaoSegundos);
            Assert.Equal(linear, p.LinearConstanteMm);
            Assert.Equal(linear, p.LinearPpm);
            Assert.Equal(classe, p.ClasseNbr2021);
        }

        [Fact]
        public void ClasseNbr_ClasseInexistente_Recusa()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => PerfilInstrumento.ClasseNbr(4));
        }

        [Fact]
        public void NominalPara_SemInstrumentoInformado_UsaClasseCompativelEDizIsso()
        {
            var pp = PerfilInstrumento.NominalPara(ParametrosTolerancia.PoligonalPrincipalPP);
            var ps = PerfilInstrumento.NominalPara(ParametrosTolerancia.PoligonalSecundariaPS);

            Assert.Equal(2, pp.ClasseNbr2021);
            Assert.Equal(3, ps.ClasseNbr2021);
            Assert.Equal(OrigemPerfilInstrumentoEnum.NominalNaoInformado, pp.Origem);
            Assert.StartsWith("perfil nominal da classe 2 (instrumento não informado)", pp.Descricao);
        }

        [Fact]
        public void AvisoCompatibilidade_Classe3EmPP_Avisa_Classe2EmPP_NaoAvisa()
        {
            var aviso = PerfilInstrumento.ClasseNbr(3).AvisoCompatibilidade(ParametrosTolerancia.PoligonalPrincipalPP);

            Assert.NotNull(aviso);
            Assert.Contains("10\"", aviso);
            Assert.Contains("p = 5\"", aviso);
            Assert.Null(PerfilInstrumento.ClasseNbr(2).AvisoCompatibilidade(ParametrosTolerancia.PoligonalPrincipalPP));
            Assert.Null(PerfilInstrumento.ClasseNbr(3).AvisoCompatibilidade(ParametrosTolerancia.PoligonalSecundariaPS));
        }

        [Fact]
        public void ClasseNbr2021_ForaDaTabela_ENula()
        {
            var p = new PerfilInstrumento { DesvioDirecaoSegundos = 20.0 };

            Assert.Null(p.ClasseNbr2021);
        }

        [Theory]
        [InlineData(0.0, 2.0, "direção")]
        [InlineData(5.0, -1.0, "constante")]
        [InlineData(double.NaN, 2.0, "direção")]
        public void Validar_ValoresInvalidos_RecusaComONomeDoCampo(double direcao, double constante, string trechoCampo)
        {
            var p = new PerfilInstrumento { DesvioDirecaoSegundos = direcao, LinearConstanteMm = constante };

            var ex = Assert.Throws<ArgumentException>(() => p.Validar());
            Assert.Contains(trechoCampo, ex.Message);
        }

        [Fact]
        public void PerfilPadrao_EClasse2ComCentragemDaBaseNivelante()
        {
            var p = new PerfilInstrumento();

            Assert.Equal(2, p.ClasseNbr2021);
            Assert.Equal(1.5, p.CentragemInstrumentoMm);
            Assert.Equal(1.5, p.CentragemRefletorMm);
            Assert.Equal(2.0, p.AlturaInstrumentoMm);
        }
    }
}
