using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using TopoGente.Core.Entities;
using TopoGente.Core.Services;
using TopoGente.Core.Strategies;
using TopoGente.Infrastructure.Adapters;
using TopoGENTE.Infrastructure.Adapters;
using TopoGente.Infrastructure.Adapters.Exportadores;
using TopoGente.Infrastructure.Adapters.Leitores;
using TopoGente.Infrastructure.Adapters.Storage;
using TopoGente.UI.Services;
using TopoGente.UI.ViewModels;
using TopoGENTE.Domain.Ports;
using Xunit;

namespace TopoGente.UI.E2ETests.Builders;

/// <summary>
/// Test Data Builder para construção isolada e determinística de DashboardViewModel
/// em testes de UI/E2E, substituindo arquivos externos em disco por caderneta sintética
/// em memória e dublês espiões para captura explícita de erros.
/// </summary>
internal sealed class DashboardViewModelTestBuilder
{
    private Func<ITerrainTriangulator>? _fabricaTriangulador;

    public static readonly string[] CadernetaQuadradoSinteticoFbk =
    {
        "UNIT METER DECDEG",
        "NEZ \"E4\" 7700000.0000 719900.0000 100.000",
        "NEZ \"E1\" 7700000.0000 720000.0000 100.000",
        "STN \"E1\" 1.5000 E",
        "BS \"E4\" 0.0000",
        "PRISM 1.5000",
        "AD VA \"E4\" 0.0000 100.0000 90.0000 \"R\"",
        "AD VA \"P1\" 180.0000 100.0000 90.0000 \"V\"",
        "AD VA 1 135.0000 20.0000 60.0000 \"POSTE\"",
        "STN \"P1\" 1.5000 E",
        "BS \"E1\" 0.0000",
        "PRISM 1.5000",
        "AD VA \"E1\" 0.0000 100.0000 90.0000 \"R\"",
        "AD VA \"P2\" 90.0000 100.0000 90.0000 \"V\"",
        "STN \"P2\" 1.5000 E",
        "BS \"P1\" 0.0000",
        "PRISM 1.5000",
        "AD VA \"P1\" 0.0000 100.0000 90.0000 \"R\"",
        "AD VA \"P3\" 90.0000 100.0000 90.0000 \"V\"",
        "STN \"P3\" 1.5000 E",
        "BS \"P2\" 0.0000",
        "PRISM 1.5000",
        "AD VA \"P2\" 0.0000 100.0000 90.0000 \"R\"",
        "AD VA \"E1\" 90.0000 100.0000 90.0000 \"V\"",
        "STN \"E1\" 1.5000 E",
        "BS \"P3\" 0.0000",
        "PRISM 1.5000",
        "AD VA \"P3\" 0.0000 100.0000 90.0000 \"R\"",
        "AD VA \"E4\" 270.0000 100.0000 90.0000 \"V\""
    };

    /// <summary>
    /// Poligonal fechada sintética 4x100 m (perímetro = 400,000 m) com erro angular real de fechamento
    /// igual a +18" (0,0050°), lido na reocupação de E1 (ângulo P3→E4) contra o azimute de partida E1→E4.
    ///
    /// n = 5 estações na tolerância angular (NBR 13133:2021, 5.6.6: "n é o número de estações"):
    /// E1, P1, P2, P3 e a reocupação de E1. O fechamento soma os 5 ângulos medidos, logo σ = p·√5.
    /// Situa o erro angular entre Classe I P (6"·√5 = 13,42") e Classe II P / IV P (33,54" / 134,16").
    ///
    /// Erro linear: 30,00 mm sem compensação; 33,67 mm após distribuir −18"/5 por estação
    /// (5.6.5 b: o erro linear é avaliado após a compensação angular).
    /// </summary>
    public static readonly string[] CadernetaQuadradoComErrosFechamentoFbk =
    {
        "UNIT METER DECDEG",
        "NEZ \"E4\" 7700000.0000 719900.0000 100.000",
        "NEZ \"E1\" 7700000.0000 720000.0000 100.000",
        "STN \"E1\" 1.5000 E",
        "BS \"E4\" 0.0000",
        "PRISM 1.5000",
        "AD VA \"E4\" 0.0000 100.0000 90.0000 \"R\"",
        "AD VA \"P1\" 180.0000 100.0150 90.0000 \"V\"",
        "STN \"P1\" 1.5000 E",
        "BS \"E1\" 0.0000",
        "PRISM 1.5000",
        "AD VA \"E1\" 0.0000 100.0150 90.0000 \"R\"",
        "AD VA \"P2\" 90.0000 100.0000 90.0000 \"V\"",
        "STN \"P2\" 1.5000 E",
        "BS \"P1\" 0.0000",
        "PRISM 1.5000",
        "AD VA \"P1\" 0.0000 100.0000 90.0000 \"R\"",
        "AD VA \"P3\" 90.0000 99.9850 90.0000 \"V\"",
        "STN \"P3\" 1.5000 E",
        "BS \"P2\" 0.0000",
        "PRISM 1.5000",
        "AD VA \"P2\" 0.0000 99.9850 90.0000 \"R\"",
        "AD VA \"E1\" 90.0000 100.0000 90.0000 \"V\"",
        "STN \"E1\" 1.5000 E",
        "BS \"P3\" 0.0000",
        "PRISM 1.5000",
        "AD VA \"P3\" 0.0000 100.0000 90.0000 \"R\"",
        "AD VA \"E4\" 270.0050 100.0000 90.0000 \"V\""
    };

    private string _nomeVirtualArquivo = "poligonal_sintetica.fbk";
    private string[] _linhasEmMemoria = CadernetaQuadradoSinteticoFbk;
    private string? _caminhoSalvamento;
    private double _viewportLargura = 800;
    private double _viewportAltura = 600;
    private double? _stepIntervalInicial;

    public SpyMessageService MessageSpy { get; } = new();

    /// <summary>Diálogos da última construção (ex.: aceite do RT a devolver).</summary>
    internal StubDialogService DialogStub { get; private set; } = null!;

    public DashboardViewModelTestBuilder ComCadernetaComErrosFechamento()
    {
        _nomeVirtualArquivo = "poligonal_erros_sintetica.fbk";
        _linhasEmMemoria = CadernetaQuadradoComErrosFechamentoFbk;
        return this;
    }

    public DashboardViewModelTestBuilder ComCadernetaEmMemoria(string nomeVirtual, params string[] linhas)
    {
        _nomeVirtualArquivo = nomeVirtual;
        _linhasEmMemoria = linhas;
        return this;
    }

    /// <summary>Troca o triangulador real (porta <see cref="ITerrainTriangulator"/>) por outro, ex.: um que falha de propósito.</summary>
    public DashboardViewModelTestBuilder ComTriangulador(Func<ITerrainTriangulator> fabrica)
    {
        _fabricaTriangulador = fabrica;
        return this;
    }

    public DashboardViewModelTestBuilder ComArquivoSalvamento(string caminhoSalvamento)
    {
        _caminhoSalvamento = caminhoSalvamento;
        return this;
    }

    public DashboardViewModelTestBuilder ComDimensoesViewport(double largura, double altura)
    {
        _viewportLargura = largura;
        _viewportAltura = altura;
        return this;
    }

    public DashboardViewModelTestBuilder ComEquidistanciaInicial(double stepInterval)
    {
        _stepIntervalInicial = stepInterval;
        return this;
    }

    public DashboardViewModel Build()
    {
        var classificador = new ClassificadorGrafo();
        var processador = new LevantamentoProcessor(classificador, new CompensacaoStrategyFactory());

        var vm = new DashboardViewModel(
            _fabricaTriangulador ?? (() => new RichFeatureTinfourAdapter()),
            () => new RichFeatureTinfourAdapter(),
            new LeituraArquivoFactory(),
            new OrganizarCaminhamento(),
            processador,
            new QaCheckService(),
            classificador,
            new ArquivoProjetoService(),
            new ExportarTxtService(),
            new ExportadorDxfService(),
            DialogStub = new StubDialogService(_nomeVirtualArquivo, _caminhoSalvamento),
            new InMemoryFileService(_nomeVirtualArquivo, _linhasEmMemoria),
            MessageSpy);

        vm.AtualizarDimensoesViewport(_viewportLargura, _viewportAltura);

        if (_stepIntervalInicial.HasValue)
        {
            vm.StepInterval = _stepIntervalInicial.Value;
        }

        return vm;
    }

    public async Task<DashboardViewModel> BuildCompensadoAsync(
        PresetToleranciaEnum preset = PresetToleranciaEnum.ClasseIVP)
    {
        var vm = Build();
        await ((AsyncRelayCommand)vm.ImportarCadernetaCommand).ExecuteAsync(null);
        MessageSpy.AssertSemErros();

        vm.PresetToleranciaSelecionado = preset;
        await ((AsyncRelayCommand)vm.ProcessarCommand).ExecuteAsync(null);
        MessageSpy.AssertSemErros();

        return vm;
    }

    internal sealed class InMemoryFileService : IFileService
    {
        private readonly string _caminhoEsperado;
        private readonly string[] _linhas;

        public InMemoryFileService(string caminhoEsperado, string[] linhas)
        {
            _caminhoEsperado = caminhoEsperado;
            _linhas = linhas;
        }

        public string[] LerLinhas(string caminho)
        {
            if (!string.Equals(caminho, _caminhoEsperado, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"Caminho inesperado no stub em memória: '{caminho}'.");
            }

            return _linhas;
        }
    }

    internal sealed class StubDialogService : IDialogService
    {
        private readonly string? _arquivoParaAbrir;
        private readonly string? _arquivoParaSalvar;

        public StubDialogService(string? arquivoParaAbrir, string? arquivoParaSalvar = null)
        {
            _arquivoParaAbrir = arquivoParaAbrir;
            _arquivoParaSalvar = arquivoParaSalvar;
        }

        public string? SelecionarArquivoAbertura(string filtro, string titulo) => _arquivoParaAbrir;

        /// <summary>Aceite que o "usuário" registra no diálogo; null = cancela.</summary>
        public AceiteResponsavelTecnico? Aceite { get; set; }
        public List<string> PedidosDeAceite { get; } = new();

        public AceiteResponsavelTecnico? SolicitarAceiteRt(string secundaria, string resumo)
        {
            PedidosDeAceite.Add(secundaria);
            return Aceite;
        }

        public string? SelecionarArquivoSalvamento(string filtro, string titulo, string nomePadrao, string extensaoPadrao) =>
            _arquivoParaSalvar;

        // O padrão da interface devolve null (= usuário cancelou), o que abortava a importação nos testes.
        public ConfiguracaoImportacao? ConfigurarImportacao(string caminhoArquivo, string[] linhas, FormatoArquivoEntrada formato) =>
            formato == FormatoArquivoEntrada.Fbk ? ConfiguracaoImportacao.PadraoFbk : new ConfiguracaoImportacao();
    }

    internal sealed class SpyMessageService : IMessageService
    {
        public List<(string Titulo, string Mensagem)> Erros { get; } = new();
        public List<(string Titulo, string Mensagem)> Avisos { get; } = new();
        public List<(string Titulo, string Mensagem)> Sucessos { get; } = new();

        public void MostrarErro(string mensagem, string titulo) => Erros.Add((titulo, mensagem));
        public void MostrarAviso(string mensagem, string titulo) => Avisos.Add((titulo, mensagem));
        public void MostrarSucesso(string mensagem, string titulo) => Sucessos.Add((titulo, mensagem));

        /// <summary>Perguntas feitas (D9) e a resposta dada a cada uma: true = Sim, false = Não, null = Cancelar.</summary>
        public List<(string Titulo, string Mensagem)> Perguntas { get; } = new();
        public bool? RespostaPadrao { get; set; }
        public bool? Perguntar(string mensagem, string titulo)
        {
            Perguntas.Add((titulo, mensagem));
            return RespostaPadrao;
        }

        public void AssertSemErros()
        {
            Assert.True(
                Erros.Count == 0,
                Erros.Count == 0 ? string.Empty : $"Erros inesperados emitidos via IMessageService: {Erros[0].Titulo} - {Erros[0].Mensagem}");
        }
    }
}
