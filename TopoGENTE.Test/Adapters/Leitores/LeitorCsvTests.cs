using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FluentAssertions;
using TopoGente.Core.Entities;
using TopoGente.Core.Services;
using TopoGente.Core.Utilities;
using TopoGente.Infrastructure.Adapters.Leitores;
using Xunit;

namespace TopoGente.Test
{
    /// <summary>
    /// Leitura de cadernetas CSV: LeitorCsvPadrao (formato, linhas inválidas, separador),
    /// LeitorCsvEngine (números, tokens, detecção de configuração) e pré-visualização.
    /// </summary>
    public class LeitorCsvTests
    {
        // ===================== origem: ImportacaoCadernetaTests.cs =====================

        private readonly LeitorCsvPadrao _leitor = new();

        [Fact]
        public void Deve_Processar_Arquivo_CSV_Com_Formato_Valido()
        {
            var linhas = new[]
            {
                "E1,108.0000,Vante,90.0000,100.000,1.500,E2,1.500",
                "E2,0.0000,Re,90.0000,100.000,1.500,E1,1.500"
            };
            var resultado = _leitor.Ler(linhas);
            Assert.Equal(2, resultado.Count);
            Assert.All(resultado, l => Assert.NotNull(l.Nome));
        }

        [Fact]
        public void Deve_Ignorar_Linha_Com_Colunas_Insuficientes()
        {
            var linhas = new[] { "E1,108.0000,Vante" };
            var resultado = _leitor.Ler(linhas);
            Assert.Empty(resultado);
        }

        [Fact]
        public void Deve_Ignorar_Linhas_Vazias_E_Comentarios()
        {
            var linhas = new[]
            {
                "# comentario",
                "",
                "E1,108.0000,Vante,90.0000,100.000,1.500,E2,1.500"
            };
            var resultado = _leitor.Ler(linhas);
            Assert.Single(resultado);
        }

        [Fact]
        public void Deve_Aceitar_Separador_PontoVirgula()
        {
            var linhas = new[] { "E1;108.0000;Vante;90.0000;100.000;1.500;E2;1.500" };
            var resultado = _leitor.Ler(linhas);
            Assert.Single(resultado);
            Assert.Equal("E1", resultado[0].Nome);
        }

        // ===================== origem: CadernetaIngestaoParserTests.cs =====================


        // ──────────────────────────────────────────────────────────────────────────────
        // 2. LeitorCsvEngine (Resiliência Numérica, Separadores e Preview)
        // ──────────────────────────────────────────────────────────────────────────────

        [Fact]
        public void LeitorCsvEngine_ParseNumeroResiliente_SuportaPontoEVirgula()
        {
            var configPonto = new ConfiguracaoImportacao
            {
                SeparadorDecimal = SeparadorDecimalEnum.Ponto,
                SeparadorMilhar = SeparadorMilharEnum.Virgula
            };

            var configVirgula = new ConfiguracaoImportacao
            {
                SeparadorDecimal = SeparadorDecimalEnum.Virgula,
                SeparadorMilhar = SeparadorMilharEnum.Ponto
            };

            // Ponto decimal com milhar vírgula: "1,234,567.89"
            bool okPonto = LeitorCsvEngine.ParseNumeroResiliente("1,234,567.89", configPonto, out double valPonto);
            Assert.True(okPonto);
            Assert.Equal(1234567.89, valPonto, 2);

            // Vírgula decimal com milhar ponto: "1.234.567,89"
            bool okVirgula = LeitorCsvEngine.ParseNumeroResiliente("1.234.567,89", configVirgula, out double valVirgula);
            Assert.True(okVirgula);
            Assert.Equal(1234567.89, valVirgula, 2);
        }

        [Fact]
        public void LeitorCsvEngine_TokenizarLinha_ManipulaDelimitadoresEAspas()
        {
            Span<Range> ranges = stackalloc Range[16];
            string linha = "E1;\"108.0000\";Vante;\"90.0000\";100.000;1.500;E2;1.500";

            int count = LeitorCsvEngine.TokenizarLinha(linha.AsSpan(), ';', ranges);
            Assert.Equal(8, count);

            string t0 = linha.AsSpan()[ranges[0]].Trim().Trim('"').ToString();
            string t1 = linha.AsSpan()[ranges[1]].Trim().Trim('"').ToString();
            string t2 = linha.AsSpan()[ranges[2]].Trim().Trim('"').ToString();

            Assert.Equal("E1", t0);
            Assert.Equal("108.0000", t1);
            Assert.Equal("Vante", t2);
        }

        [Fact]
        public void LeitorCsvEngine_DetectarConfiguracaoSugerida_IdentificaPadraoBrasileiro()
        {
            var linhas = new[]
            {
                "E1;108,0000;Vante;90,0000;100,000;1,500;E2;1,500",
                "E2;0,0000;Re;90,0000;100,000;1,500;E1;1,500"
            };

            var config = LeitorCsvEngine.DetectarConfiguracaoSugerida(linhas, FormatoArquivoEntrada.CsvPadrao);

            Assert.Equal(SeparadorDecimalEnum.Virgula, config.SeparadorDecimal);
            Assert.Equal(';', config.Delimitador);
        }

        [Fact]
        public void LeitorCsvEngine_GerarPreviewReativo_ValidaLinhasCorretasEIncorretas()
        {
            var linhas = new[]
            {
                "E1;108.0000;Vante;90.0000;100.000;1.500;E2;1.500",
                "LINHA_INVALIDA_SEM_CAMPOS"
            };

            var config = ConfiguracaoImportacao.PadraoCsv;
            var preview = LeitorCsvEngine.GerarPreviewReativo(linhas, config, FormatoArquivoEntrada.CsvPadrao);

            Assert.Equal(2, preview.Count);
            Assert.True(preview[0].Valida);
            Assert.False(preview[1].Valida);
        }

        // ──────────────────────────────────────────────────────────────────────────────
        // 4. LeitorCsvPadrao (Coordenadas Cartesianas Retangulares)
        // ──────────────────────────────────────────────────────────────────────────────

        [Fact]
        public void LeitorCsvPadrao_IngestaoCoordenadasRetangulares_PopulaUltimosPontosImportados()
        {
            var linhas = new[]
            {
                "Ponto;Norte;Este;Cota;Codigo",
                "M1;7702635.787;722020.712;651.934;MARCO",
                "M2;7702688.612;722000.482;652.186;MARCO"
            };

            var leitor = new LeitorCsvPadrao();
            var config = new ConfiguracaoImportacao
            {
                SeparadorDecimal = SeparadorDecimalEnum.Ponto,
                Delimitador = ';'
            };

            var estacoes = leitor.Ler(linhas, config);
            Assert.Empty(estacoes);

            // Como são coordenadas retangulares diretas, não há estações polares
            Assert.Equal(2, leitor.UltimosPontosImportados.Count);

            var m1 = leitor.UltimosPontosImportados[0];
            Assert.Equal("M1", m1.Nome);
            Assert.Equal(7702635.787, m1.Y, 3);
            Assert.Equal(722020.712, m1.X, 3);
            Assert.Equal(651.934, m1.Z, 3);
            Assert.Equal("MARCO", m1.Descricao);
        }

        // ===================== origem: LeitorCsvPreviewTests.cs =====================

        [Fact]
        public void GerarPreviewReativo_LinhaCoordPontoApoio_DeveReconhecerComoValidaEPreencherTokens()
        {
            var config = new ConfiguracaoImportacao
            {
                Delimitador = ';',
                SeparadorDecimal = SeparadorDecimalEnum.Ponto,
                SeparadorMilhar = SeparadorMilharEnum.Nenhum,
                Magnitude = MagnitudeCoordenadaEnum.UtmCompleta,
                FormatoAngular = FormatoAngularEnum.SexagesimalDddMmSs
            };

            var linhas = new[]
            {
                "COORD;A;721803.217;7702490.066;650.354",
                "COORD;REF;721810.622;7702474.274;0.000",
                "A;34.2821;VANTE;90.5033;50.662;1.58;B;1.58"
            };

            var previews = LeitorCsvEngine.GerarPreviewReativo(linhas, config, FormatoArquivoEntrada.CsvPadrao);

            previews.Should().HaveCount(3);

            // Linha 1: COORD Estação A
            previews[0].Valida.Should().BeTrue("linha COORD de ponto de apoio A não deve ser marcada como Erro Formato");
            previews[0].Status.Should().Be("OK (Coordenada Fixa)");
            previews[0].EstacaoOcupada.Should().Be("A");
            previews[0].Observacao.Should().Contain("COORD");

            // Linha 2: COORD Ré REF
            previews[1].Valida.Should().BeTrue("linha COORD do ponto de ré REF deve ser reconhecida com sucesso");
            previews[1].Status.Should().Be("OK (Coordenada Fixa)");
            previews[1].EstacaoOcupada.Should().Be("REF");

            // Linha 3: Leitura Polar normal
            previews[2].Valida.Should().BeTrue();
            previews[2].Status.Should().Be("OK (Polar)");
            previews[2].EstacaoOcupada.Should().Be("A");
            previews[2].PontoVisado.Should().Be("B");
        }
    }
}
