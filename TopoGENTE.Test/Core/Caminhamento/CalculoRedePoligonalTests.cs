using System;
using System.Collections.Generic;
using System.Linq;
using TopoGente.Core.Entities;
using TopoGente.Core.Services;
using TopoGente.Core.Strategies;
using TopoGente.Infrastructure.Adapters.Leitores;
using TopoGente.Test.Builders;
using Xunit;

namespace TopoGente.Test
{
    /// <summary>T6: PS só com PP aprovada; a PS guarda a versão da PP; PP alterada invalida as PS calculadas.</summary>
    public class CalculoRedePoligonalTests
    {
        private static List<PontoCoordenada> Pp(double dx = 0) => new()
        {
            new PontoCoordenada { Nome = "M01", X = 725366.942, Y = 7704292.067, Z = 683.440 },
            new PontoCoordenada { Nome = "M02", X = 725521.752 + dx, Y = 7704149.744, Z = 703.044 },
            new PontoCoordenada { Nome = "M00", X = 725341.987, Y = 7704382.485, Z = 671.791 }
        };

        [Fact]
        public void Secundaria_AntesDeCalcularAPrincipal_LancaExcecaoDeDominio()
        {
            var rede = new CalculoRedePoligonal();

            var ex = Assert.Throws<PoligonalPrincipalNaoAprovadaException>(() => rede.RegistrarCalculoSecundaria("PS-1", aprovada: true));
            Assert.Equal(EstadoPoligonalEnum.NaoCalculada, ex.EstadoPrincipal);
            Assert.Contains("PS-1", ex.Message);
            Assert.Contains("não calculada", ex.Message);
            Assert.False(rede.SecundariaLiberada);
        }

        [Fact]
        public void Secundaria_ComPrincipalNaoAprovada_LancaExcecao()
        {
            var rede = new CalculoRedePoligonal();
            rede.RegistrarCalculoPrincipal(Pp(), aprovada: false);

            var ex = Assert.Throws<PoligonalPrincipalNaoAprovadaException>(() => rede.ExigirPrincipalAprovada("PS-2"));
            Assert.Equal(EstadoPoligonalEnum.NaoAprovada, ex.EstadoPrincipal);
        }

        [Fact]
        public void Secundaria_GuardaAVersaoDaPrincipalUsada()
        {
            var rede = new CalculoRedePoligonal();
            rede.RegistrarCalculoPrincipal(Pp(), aprovada: true);
            rede.RegistrarCalculoSecundaria("PS-1", aprovada: true);

            var ps1 = Assert.Single(rede.Secundarias);
            Assert.Equal(EstadoPoligonalEnum.Aprovada, ps1.Estado);
            Assert.Equal(rede.VersaoPrincipal, ps1.VersaoPrincipalUsada);
            Assert.Equal(12, rede.VersaoPrincipal!.Length);
        }

        [Fact]
        public void RecalcularPrincipalComOutrasCoordenadas_InvalidaAsSecundarias()
        {
            var rede = new CalculoRedePoligonal();
            rede.RegistrarCalculoPrincipal(Pp(), aprovada: true);
            rede.RegistrarCalculoSecundaria("PS-1", aprovada: true);
            rede.RegistrarCalculoSecundaria("PS-2", aprovada: false);

            var invalidadas = rede.RegistrarCalculoPrincipal(Pp(dx: 0.004), aprovada: true); // M02 4 mm a leste

            Assert.Equal(new[] { "PS-1", "PS-2" }, invalidadas.OrderBy(n => n));
            Assert.Equal(EstadoPoligonalEnum.Invalidada, rede.EstadoSecundaria("PS-1"));
            Assert.Equal(EstadoPoligonalEnum.Invalidada, rede.EstadoSecundaria("PS-2"));
            Assert.True(rede.SecundariaLiberada, "a nova PP aprovada libera o recálculo");
        }

        [Fact]
        public void RecalcularPrincipalSemMudarCoordenadas_NaoInvalida()
        {
            var rede = new CalculoRedePoligonal();
            rede.RegistrarCalculoPrincipal(Pp(), aprovada: true);
            rede.RegistrarCalculoSecundaria("PS-1", aprovada: true);

            // 0,02 mm: abaixo da resolução da assinatura (0,1 mm), é ruído numérico.
            var invalidadas = rede.RegistrarCalculoPrincipal(Pp(dx: 0.00002), aprovada: true);

            Assert.Empty(invalidadas);
            Assert.Equal(EstadoPoligonalEnum.Aprovada, rede.EstadoSecundaria("PS-1"));
        }

        [Fact]
        public void PrincipalDeixaDeSerAprovada_InvalidaMesmoComAsMesmasCoordenadas()
        {
            var rede = new CalculoRedePoligonal();
            rede.RegistrarCalculoPrincipal(Pp(), aprovada: true);
            rede.RegistrarCalculoSecundaria("PS-1", aprovada: true);

            var invalidadas = rede.RegistrarCalculoPrincipal(Pp(), aprovada: false);

            Assert.Equal("PS-1", Assert.Single(invalidadas));
            Assert.Throws<PoligonalPrincipalNaoAprovadaException>(() => rede.RegistrarCalculoSecundaria("PS-1", aprovada: true));
        }

        [Fact]
        public void SecundariaInvalidada_NaoEInvalidadaDeNovo_ERecalculadaVoltaAValer()
        {
            var rede = new CalculoRedePoligonal();
            rede.RegistrarCalculoPrincipal(Pp(), aprovada: true);
            rede.RegistrarCalculoSecundaria("PS-1", aprovada: true);
            rede.RegistrarCalculoPrincipal(Pp(dx: 0.01), aprovada: true);

            Assert.Empty(rede.RegistrarCalculoPrincipal(Pp(dx: 0.02), aprovada: true));

            rede.RegistrarCalculoSecundaria("PS-1", aprovada: true);
            Assert.Equal(EstadoPoligonalEnum.Aprovada, rede.EstadoSecundaria("PS-1"));
            Assert.Equal(rede.VersaoPrincipal, rede.Secundarias.Single().VersaoPrincipalUsada);
        }

        [Fact]
        public void Reiniciar_EsqueceTudo()
        {
            var rede = new CalculoRedePoligonal();
            rede.RegistrarCalculoPrincipal(Pp(), aprovada: true);
            rede.RegistrarCalculoSecundaria("PS-1", aprovada: true);

            rede.Reiniciar();

            Assert.Equal(EstadoPoligonalEnum.NaoCalculada, rede.EstadoPrincipal);
            Assert.Null(rede.VersaoPrincipal);
            Assert.Empty(rede.Secundarias);
        }

        [Fact]
        public void Motor_SecundariaComPpPendenteDeConfirmacao_LancaExcecaoDeDominio()
        {
            // Caderneta real: a PP fica sem aprovação enquanto as exclusões D9 não são confirmadas.
            var leitor = new LeitorFbk();
            var est = new OrganizarCaminhamento().UnificarEstacoes(leitor.Ler(CadernetasReais.Linhas("cadernetadecampo.FBK")));
            var pc = new Dictionary<string, PontoCoordenada>(leitor.UltimosPontosConhecidos, StringComparer.OrdinalIgnoreCase);
            var m01 = pc["M01"];
            var seq = new List<string> { "M01", "M02", "M03", "M00", "M01" };
            var pp = new SequenciaPoligonal
            {
                Nome = "PP", EhPrincipal = true, Estacoes = seq,
                Metadados = new MetadadosCenario
                {
                    TipoCenario = TipoCenarioPoligonal.Fechada, Tolerancias = ParametrosTolerancia.PoligonalPrincipalPP,
                    PartidaX = m01.X, PartidaY = m01.Y, PartidaZ = m01.Z, AzimutePartida = 344.5701889, AzimutePartidaDaCaderneta = true,
                    NomeRe = "M00", SequenciaEstacoesSelecionadas = seq
                }
            };
            var ps2 = new SequenciaPoligonal
            {
                Nome = "PS-2", EstacaoAncoragemNome = "M01", Estacoes = new List<string> { "M01", "B00", "B01", "M02" },
                Metadados = new MetadadosCenario { SequenciaEstacoesSelecionadas = new List<string> { "M01", "B00", "B01", "M02" } }
            };

            var ex = Assert.Throws<PoligonalPrincipalNaoAprovadaException>(() =>
                new LevantamentoProcessor(new ClassificadorGrafo(), new CompensacaoStrategyFactory())
                    .Processar(new List<SequenciaPoligonal> { pp, ps2 }, est, pc));
            Assert.Equal("PS-2", ex.NomeSecundaria);
            Assert.Equal(EstadoPoligonalEnum.NaoAprovada, ex.EstadoPrincipal);
        }
    }
}
