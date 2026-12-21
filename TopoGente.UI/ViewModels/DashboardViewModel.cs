using TopoGente.Core.Entities.Pericia;
using System;
using TopoGente.Core.Services;
using TopoGente.PresentationCore.Relatorio;
using TopoGente.PresentationCore.Units;
using TopoGente.PresentationCore.Tolerances;



using System.Collections.Generic;



using System.Collections.ObjectModel;

using System.ComponentModel;

using System.Windows.Data;



using System.Linq;



using System.Threading.Tasks;



using System.Windows.Input;



using System.Windows.Media;



using CommunityToolkit.Mvvm.ComponentModel;



using CommunityToolkit.Mvvm.Input;



using CommunityToolkit.Mvvm.Messaging;



using TopoGente.Core.Entities;



using TopoGente.Core.Domain;



using TopoGente.Core.Interfaces;



using TopoGENTE.Domain.ValueObjects;



using TopoGENTE.Domain.Ports;



using TopoGENTE.Domain.Exceptions;



using TopoGente.UI.Messages;



using TopoGente.UI.CadInteraction;



using TopoGente.UI.Services;



using TopoGente.UI.Spatial;



using TopoGente.UI.Collections;







namespace TopoGente.UI.ViewModels

{

    public enum WorkspaceModulo

    {

        Planimetria,

        ModelagemMdt,

        Altimetria,

        PlantaGeral

    }



    public enum ModoCalculoPoligonal

    {

        CompensacaoBowditch,

        VerificacaoLinhaBase

    }





    public partial class DashboardViewModel : ObservableObject,



        IRecipient<ResultadoMdtMensagem>,



        IRecipient<TopologyChangedMessage>,



        ICadCanvasContext,



        IDisposable



    {



        // === Dependências (Portas Hexagonais) ===



        private readonly Func<ITerrainTriangulator> _triangulatorFactory;

#pragma warning disable IDE0044 // O campo não pode ser readonly devido à invalidação de estado do Módulo 3

        private ITerrainTriangulator _triangulator;

#pragma warning restore IDE0044



        private readonly Func<ITopographicAnalytics> _analyticsFactory;

        private readonly ITopographicAnalytics _analytics;

        private ITopographicAnalytics Analytics => (_triangulator as ITopographicAnalytics) ?? _analytics;



        private readonly ILeituraArquivoFactory _leitorFactory;



        private readonly IOrganizarCaminhamento _organizador;



        private readonly ILevantamentoProcessor _processador;



        private readonly IQaCheckService _qaCheckService;



        private readonly IClassificadorGrafo _classificadorGrafo;



        private readonly IArquivoProjetoService _projetoService;



        private readonly IExportarTxtService _exportarTxtService;



        private readonly IExportadorDxfService _exportadorDxfService;



        private readonly IDialogService _dialogService;



        private readonly IFileService _fileService;



        private readonly IMessageService _messageService;
        private readonly IFormatadorMemorialPericialService _formatadorMemorialPericial;



        private readonly System.Windows.Threading.Dispatcher? _dispatcher;
        private readonly object _visadasLock = new();



        private bool _disposed;







        // === Estado de Domínio ===



        private List<Estacao> _estacoesEmMemoria = [];
        private IReadOnlyList<RegistroSentinelaDescartadaDto> _ultimasSentinelasDescartadas = Array.Empty<RegistroSentinelaDescartadaDto>();



        private ResultadoLevantamento? _resultadoAtual;







        // =========================================================================



// 1. ESTADO REATIVO DO MOTOR (Alinhado com as Triggers do XAML)



// =========================================================================



private EstadoMotor _estadoAtualMotor = EstadoMotor.Bruto;



public EstadoMotor EstadoAtualMotor



{



    get => _estadoAtualMotor;



    private set



    {



        // SetProperty dispara o PropertyChanged para atualização síncrona



        if (SetProperty(ref _estadoAtualMotor, value))



        {



            OnPropertyChanged(nameof(TextoStatusBar));
            OnPropertyChanged(nameof(TextoSituacaoCalculo));
            NotifyCommandStates(); // Invalida o CanExecute de exportações e cálculos



        }



    }



}







/// <summary>Situação do cálculo em palavras (canto direito da barra de status), sem o nome interno do estado.</summary>
public string TextoSituacaoCalculo => EstadoAtualMotor switch
{
    EstadoMotor.Bruto => "Situação: não calculado",
    EstadoMotor.Calculando => "Situação: calculando",
    EstadoMotor.Compensado => "Situação: compensado",
    EstadoMotor.ReprovadoNorma => "Situação: fora da tolerância",
    EstadoMotor.PendenteConfirmacao => "Situação: aguardando confirmação",
    _ => string.Empty
};

// Texto reativo consumido pelo TextBlock da StatusBar no WPF



public string TextoStatusBar => EstadoAtualMotor switch



{



    EstadoMotor.Bruto      => "Bruto – Aguardando Processamento",



    EstadoMotor.Calculando => "Calculando...",



    EstadoMotor.Compensado => "Compensado: fechamentos dentro das tolerâncias",



    EstadoMotor.ReprovadoNorma => "Erro de Tolerância (NBR Reprovada)",
    EstadoMotor.PendenteConfirmacao => "Pendente de confirmação (exclusão de medição discordante)",



    _                      => string.Empty



};







// =========================================================================



// GEOMETRIAS DO DRAFT (Camada de Esboço e Vetor de Erro)



// =========================================================================



private Geometry _staticDraftGeometry = Geometry.Empty;



public Geometry StaticDraftGeometry 



{ 



    get => _staticDraftGeometry; 



    set => SetProperty(ref _staticDraftGeometry, value); 



}







private Geometry _staticPoligonalCompensadaGeometry = Geometry.Empty;

private Geometry _staticPoligonaisSecundariasGeometry = Geometry.Empty;
/// <summary>Traço das secundárias aprovadas ou aceitas pelo responsável técnico (as mesmas cujos pontos entram no levantamento).</summary>
public Geometry StaticPoligonaisSecundariasGeometry
{
    get => _staticPoligonaisSecundariasGeometry;
    private set => SetProperty(ref _staticPoligonaisSecundariasGeometry, value);
}

/// <summary>Vértices compensados, na ordem do caminhamento, de cada secundária que serve de apoio.</summary>
public IReadOnlyList<IReadOnlyList<PontoCoordenada>> SecundariasDeApoioParaDesenho() =>
    _secundariasCalculadas.Values
        .Where(c => _calculoRede.SecundariaServeDeApoio(c.Detectada.Nome) && c.Resultado.PontosCompensados.Count >= 2)
        .OrderBy(c => c.Detectada.Nome, StringComparer.OrdinalIgnoreCase)
        .Select(c => c.Resultado.PontosCompensados)
        .ToList();



public Geometry StaticPoligonalCompensadaGeometry



{



    get => _staticPoligonalCompensadaGeometry;



    set => SetProperty(ref _staticPoligonalCompensadaGeometry, value);



}







private Geometry _staticErrorVectorGeometry = Geometry.Empty;



public Geometry StaticErrorVectorGeometry 



{ 



    get => _staticErrorVectorGeometry; 



    set => SetProperty(ref _staticErrorVectorGeometry, value); 



}







// =========================================================================



// 3. OPCOES DE VISIBILIDADE DAS CAMADAS CAD 



// =========================================================================

// 3. WORKSPACES CONTEXTUAIS E OPCOES DE VISIBILIDADE DAS CAMADAS CAD 

// =========================================================================



private WorkspaceModulo _moduloAtivo = WorkspaceModulo.Planimetria;

public WorkspaceModulo ModuloAtivo

{

    get => _moduloAtivo;

    set

    {

        if (SetProperty(ref _moduloAtivo, value))

        {

            AplicarPresetModulo(value);

            OnPropertyChanged(nameof(EhModuloPlanimetria));

            OnPropertyChanged(nameof(EhModuloMdt));

            OnPropertyChanged(nameof(EhModuloAltimetria));

            OnPropertyChanged(nameof(EhModuloPlantaGeral));

        }

    }

}



public bool EhModuloPlanimetria => ModuloAtivo == WorkspaceModulo.Planimetria;

public bool EhModuloMdt => ModuloAtivo == WorkspaceModulo.ModelagemMdt;

public bool EhModuloAltimetria => ModuloAtivo == WorkspaceModulo.Altimetria;

public bool EhModuloPlantaGeral => ModuloAtivo == WorkspaceModulo.PlantaGeral;



public IRelayCommand<WorkspaceModulo> MudarModuloCommand { get; }



public void MudarModulo(WorkspaceModulo modulo)

{

    ModuloAtivo = modulo;

}



public void AplicarPresetModulo(WorkspaceModulo modulo)

{

    switch (modulo)

    {

        case WorkspaceModulo.Planimetria:

            MostrarPoligonalCompensada = true;

            MostrarEsbocoBruto = true;

            MostrarPontos = true;

            MostrarTin = false;

            MostrarBreaklines = false;

            MostrarCurvasMestras = false;

            MostrarCurvasSecundarias = false;

            break;



        case WorkspaceModulo.ModelagemMdt:

            MostrarTin = true;

            MostrarBreaklines = true;

            MostrarPontos = true;

            MostrarPoligonalCompensada = false;

            MostrarEsbocoBruto = false;

            MostrarCurvasMestras = false;

            MostrarCurvasSecundarias = false;

            break;



        case WorkspaceModulo.Altimetria:

            MostrarCurvasMestras = true;

            MostrarCurvasSecundarias = true;

            MostrarPoligonalCompensada = true;

            MostrarPontos = false;

            MostrarTin = false;

            MostrarEsbocoBruto = false;

            MostrarBreaklines = false;

            break;



        case WorkspaceModulo.PlantaGeral:

            MostrarPoligonalCompensada = true;

            MostrarPontos = true;

            MostrarCurvasMestras = true;

            MostrarCurvasSecundarias = true;

            MostrarBreaklines = true;

            MostrarEsbocoBruto = false;

            MostrarTin = false;

            break;

    }

}



// === Propriedades Informativas de Superfície (MDT / Altimetria / Planta Geral) ===



private int _totalTriangulosMdt;

public int TotalTriangulosMdt

{

    get => _totalTriangulosMdt;

    set => SetProperty(ref _totalTriangulosMdt, value);

}



private int _totalVerticesMdt;

public int TotalVerticesMdt

{

    get => _totalVerticesMdt;

    set => SetProperty(ref _totalVerticesMdt, value);

}



private double _cotaMinimaTerreno;

public double CotaMinimaTerreno

{

    get => _cotaMinimaTerreno;

    set => SetProperty(ref _cotaMinimaTerreno, value);

}



private double _cotaMaximaTerreno;

public double CotaMaximaTerreno

{

    get => _cotaMaximaTerreno;

    set => SetProperty(ref _cotaMaximaTerreno, value);

}



private double _desnivelTerreno;

public double DesnivelTerreno

{

    get => _desnivelTerreno;

    set => SetProperty(ref _desnivelTerreno, value);

}



public int TotalPontos => _resultadoAtual?.TodosOsPontos.Count ?? 0;



// === Camadas de Visibilidade CAD ===



private bool _mostrarEsbocoBruto = true;

public bool MostrarEsbocoBruto { get => _mostrarEsbocoBruto; set => SetProperty(ref _mostrarEsbocoBruto, value); }



private bool _mostrarPoligonalCompensada = true;

public bool MostrarPoligonalCompensada { get => _mostrarPoligonalCompensada; set => SetProperty(ref _mostrarPoligonalCompensada, value); }



private bool _mostrarPontos = true;

public bool MostrarPontos { get => _mostrarPontos; set => SetProperty(ref _mostrarPontos, value); }



private bool _mostrarTin;

public bool MostrarTin { get => _mostrarTin; set => SetProperty(ref _mostrarTin, value); }



private bool _mostrarBreaklines;

public bool MostrarBreaklines { get => _mostrarBreaklines; set => SetProperty(ref _mostrarBreaklines, value); }



private bool _mostrarCurvasMestras;

public bool MostrarCurvasMestras { get => _mostrarCurvasMestras; set => SetProperty(ref _mostrarCurvasMestras, value); }



private bool _mostrarCurvasSecundarias;

public bool MostrarCurvasSecundarias { get => _mostrarCurvasSecundarias; set => SetProperty(ref _mostrarCurvasSecundarias, value); }







// =========================================================================



//  COLECAO TABULAR DE DIAGNoSTICO (QA Checks NBR 13.133)



// =========================================================================



public ObservableCollection<string> AvisosDiagnostico { get; } = [];







        private string _nomeArquivoAtual = "Sem Título";



        public string NomeArquivoAtual { get => _nomeArquivoAtual; private set => SetProperty(ref _nomeArquivoAtual, value); }







        private bool _projetoModificado;



        public bool ProjetoModificado



        {



            get => _projetoModificado;



            private set { if (SetProperty(ref _projetoModificado, value)) OnPropertyChanged(nameof(TituloJanela)); }



        }



        public string TituloJanela =>

            $"TopoGENTE - Plataforma de Processamento Gráfico{(NomeArquivoAtual == "Sem Título" || string.IsNullOrWhiteSpace(NomeArquivoAtual) ? "" : $" - {NomeArquivoAtual}")}{(ProjetoModificado ? "*" : "")}";





        private RelatorioQA? _relatorioQaAtual;



        public RelatorioQA? RelatorioQaAtual
        {
            get => _relatorioQaAtual;
            private set
            {
                if (SetProperty(ref _relatorioQaAtual, value))
                {
                    OnPropertyChanged(nameof(MemorialPericial));
                    NotificarPropriedadesFormatadas();
                }
            }
        }

        public MemorialRastreabilidadePericial? MemorialPericial => RelatorioQaAtual?.MemorialRastreabilidade;



        // === Preferências de Unidades de Medida (SI puro no Core, visualização adaptável) ===

        private UnidadeLinearEnum _unidadeLinearSelecionada = UnidadeLinearEnum.Milimetros;

        public UnidadeLinearEnum UnidadeLinearSelecionada

        {

            get => _unidadeLinearSelecionada;

            set

            {

                if (SetProperty(ref _unidadeLinearSelecionada, value))

                {

                    NotificarPropriedadesFormatadas();

                }

            }

        }

        public IReadOnlyList<UnidadeLinearEnum> UnidadesLinearesDisponiveis { get; } = Enum.GetValues<UnidadeLinearEnum>();



        private UnidadeAngularEnum _unidadeAngularSelecionada = UnidadeAngularEnum.Segundos;

        public UnidadeAngularEnum UnidadeAngularSelecionada

        {

            get => _unidadeAngularSelecionada;

            set

            {

                if (SetProperty(ref _unidadeAngularSelecionada, value))

                {

                    NotificarPropriedadesFormatadas();

                }

            }

        }

        public IReadOnlyList<UnidadeAngularEnum> UnidadesAngularesDisponiveis { get; } = Enum.GetValues<UnidadeAngularEnum>();



        // === Tolerâncias Normativas (NBR 13.133:2021 / NBR 13.133:1994 / Personalizado) ===

        private EdicaoNorma13133Enum _edicaoNormaSelecionada = EdicaoNorma13133Enum.Nbr13133_2021;
        public EdicaoNorma13133Enum EdicaoNormaSelecionada
        {
            get => _edicaoNormaSelecionada;
            set
            {
                if (SetProperty(ref _edicaoNormaSelecionada, value))
                {
                    SelecionarEdicaoNorma(value);
                }
            }
        }

        public bool IsNorma2021Ativa
        {
            get => _edicaoNormaSelecionada == EdicaoNorma13133Enum.Nbr13133_2021;
            set
            {
                if (value && _edicaoNormaSelecionada != EdicaoNorma13133Enum.Nbr13133_2021)
                {
                    EdicaoNormaSelecionada = EdicaoNorma13133Enum.Nbr13133_2021;
                }
            }
        }

        public bool IsNorma1994Ativa
        {
            get => _edicaoNormaSelecionada == EdicaoNorma13133Enum.Nbr13133_1994;
            set
            {
                if (value && _edicaoNormaSelecionada != EdicaoNorma13133Enum.Nbr13133_1994)
                {
                    EdicaoNormaSelecionada = EdicaoNorma13133Enum.Nbr13133_1994;
                }
            }
        }

        public bool IsNormaPersonalizadaAtiva
        {
            get => _edicaoNormaSelecionada == EdicaoNorma13133Enum.Personalizado;
            set
            {
                if (value && _edicaoNormaSelecionada != EdicaoNorma13133Enum.Personalizado)
                {
                    EdicaoNormaSelecionada = EdicaoNorma13133Enum.Personalizado;
                }
            }
        }

        public bool ExibirCamposLegados1994 => _edicaoNormaSelecionada == EdicaoNorma13133Enum.Nbr13133_1994;
        public bool ExibirCamposNorma2021 => _edicaoNormaSelecionada == EdicaoNorma13133Enum.Nbr13133_2021;
        public bool ExibirCamposNorma2021OuPersonalizada => _edicaoNormaSelecionada != EdicaoNorma13133Enum.Nbr13133_1994;
        public bool IsNormaCustomizavel => _edicaoNormaSelecionada == EdicaoNorma13133Enum.Personalizado;

        private PresetToleranciaEnum _presetToleranciaSelecionado = PresetToleranciaEnum.PoligonalPrincipalPP;
        public PresetToleranciaEnum PresetToleranciaSelecionado
        {
            get => _presetToleranciaSelecionado;
            set
            {
                if (SetProperty(ref _presetToleranciaSelecionado, value))
                {
                    AplicarPresetTolerancia(value);
                    RecalcularLaudoQa();
                }
            }
        }

        public IReadOnlyList<PresetToleranciaEnum> PresetsToleranciaDisponiveis =>
            ToleranciaInfoHelper.ObterPresetsPorNorma(_edicaoNormaSelecionada);

        private double _toleranciaPrecisaoP = 5.0;
        public double ToleranciaPrecisaoP
        {
            get => _toleranciaPrecisaoP;
            set
            {
                if (SetProperty(ref _toleranciaPrecisaoP, value) && !EstaAtualizandoInternamente)
                {
                    _toleranciaB = 3.0 * _toleranciaPrecisaoP;
                    _toleranciaSigmaA = _toleranciaPrecisaoP;
                    OnPropertyChanged(nameof(ToleranciaB));
                    OnPropertyChanged(nameof(ToleranciaSigmaA));
                    AjustarParaPresetPersonalizado();
                    RecalcularLaudoQa();
                }
            }
        }

        private double _toleranciaB = 15.0;
        public double ToleranciaB
        {
            get => _toleranciaB;
            set
            {
                if (SetProperty(ref _toleranciaB, value))
                {
                    if (!EstaAtualizandoInternamente)
                    {
                        if (_edicaoNormaSelecionada == EdicaoNorma13133Enum.Nbr13133_2021 || _edicaoNormaSelecionada == EdicaoNorma13133Enum.Personalizado)
                        {
                            _toleranciaPrecisaoP = _toleranciaB / 3.0;
                            OnPropertyChanged(nameof(ToleranciaPrecisaoP));
                        }
                        else
                        {
                            _toleranciaSigmaA = _toleranciaB / Math.Max(0.1, _toleranciaK);
                            OnPropertyChanged(nameof(ToleranciaSigmaA));
                        }

                        AjustarParaPresetPersonalizado();
                        RecalcularLaudoQa();
                    }
                }
            }
        }

        private double _toleranciaK = 3.0;
        public double ToleranciaK
        {
            get => _toleranciaK;
            set
            {
                if (SetProperty(ref _toleranciaK, value))
                {
                    if (!EstaAtualizandoInternamente)
                    {
                        _toleranciaSigmaA = _toleranciaB / Math.Max(0.1, _toleranciaK);
                        OnPropertyChanged(nameof(ToleranciaSigmaA));
                        AjustarParaPresetPersonalizado();
                        RecalcularLaudoQa();
                    }
                }
            }
        }

        private double _toleranciaSigmaA = 5.0;
        public double ToleranciaSigmaA
        {
            get => _toleranciaSigmaA;
            set
            {
                if (SetProperty(ref _toleranciaSigmaA, value))
                {
                    if (!EstaAtualizandoInternamente)
                    {
                        _toleranciaB = _toleranciaK * _toleranciaSigmaA;
                        OnPropertyChanged(nameof(ToleranciaB));
                        AjustarParaPresetPersonalizado();
                        RecalcularLaudoQa();
                    }
                }
            }
        }

        private double _toleranciaTermoCentragemCa = 10.0;
        public double ToleranciaTermoCentragemCa
        {
            get => _toleranciaTermoCentragemCa;
            set
            {
                if (SetProperty(ref _toleranciaTermoCentragemCa, value) && !EstaAtualizandoInternamente)
                {
                    AjustarParaPresetPersonalizado();
                    RecalcularLaudoQa();
                }
            }
        }

        private int _toleranciaDenominadorLinear = 12000;
        public int ToleranciaDenominadorLinear
        {
            get => _toleranciaDenominadorLinear;
            set
            {
                if (SetProperty(ref _toleranciaDenominadorLinear, value) && !EstaAtualizandoInternamente)
                {
                    AjustarParaPresetPersonalizado();
                    RecalcularLaudoQa();
                }
            }
        }

        private double _toleranciaC = 120.0;
        public double ToleranciaC
        {
            get => _toleranciaC;
            set
            {
                if (SetProperty(ref _toleranciaC, value) && !EstaAtualizandoInternamente)
                {
                    AjustarParaPresetPersonalizado();
                    RecalcularLaudoQa();
                }
            }
        }

        private double _toleranciaCheckDeltaXY = 0.01;
        public double ToleranciaCheckDeltaXY
        {
            get => _toleranciaCheckDeltaXY;
            set
            {
                if (SetProperty(ref _toleranciaCheckDeltaXY, value) && !EstaAtualizandoInternamente)
                {
                    // Critério do projeto, não parâmetro da NBR: não troca a norma para "Personalizado".
                    RecalcularLaudoQa();
                }
            }
        }

        private double _toleranciaCheckDeltaZ = 0.015;
        public double ToleranciaCheckDeltaZ
        {
            get => _toleranciaCheckDeltaZ;
            set
            {
                if (SetProperty(ref _toleranciaCheckDeltaZ, value) && !EstaAtualizandoInternamente)
                {
                    // Critério do projeto, não parâmetro da NBR: não troca a norma para "Personalizado".
                    RecalcularLaudoQa();
                }
            }
        }

        private double _limiteNomeRepetidoMetros = ParametrosTolerancia.LimiteNomeRepetidoPadraoMetros;

        /// <summary>
        /// Critério do projeto (não da NBR): nome repetido a até esta distância é o mesmo ponto medido de novo
        /// (só o 1º entra no MDT); acima, são pontos diferentes. Fora de 0,01–1,00 m o valor é recusado e o
        /// último válido é mantido.
        /// </summary>
        public double LimiteNomeRepetidoMetros
        {
            get => _limiteNomeRepetidoMetros;
            set
            {
                if (!ParametrosTolerancia.LimiteNomeRepetidoValido(value))
                {
                    ErroLimiteNomeRepetido = $"Use um valor entre {ParametrosTolerancia.LimiteNomeRepetidoMinimoMetros:0.00} e {ParametrosTolerancia.LimiteNomeRepetidoMaximoMetros:0.00} m. Mantido {_limiteNomeRepetidoMetros:0.00} m.";
                    return;
                }

                ErroLimiteNomeRepetido = null;
                if (SetProperty(ref _limiteNomeRepetidoMetros, value) && !EstaAtualizandoInternamente)
                {
                    RecalcularLaudoQa();
                    if (_resultadoAtual != null && TotalVerticesMdt > 0 && !IsTopologyRebuilding)
                    {
                        _ = RenderizarTinDeResultadoAsync(_resultadoAtual);
                    }
                }
            }
        }

        private string? _erroLimiteNomeRepetido;
        public string? ErroLimiteNomeRepetido
        {
            get => _erroLimiteNomeRepetido;
            private set => SetProperty(ref _erroLimiteNomeRepetido, value);
        }

        private string _resumoNomesRepetidos = string.Empty;

        /// <summary>Efeito do limite no levantamento aberto, mostrado abaixo do campo.</summary>
        public string ResumoNomesRepetidos
        {
            get => _resumoNomesRepetidos;
            private set => SetProperty(ref _resumoNomesRepetidos, value);
        }

        /// <summary>
        /// Aplica a regra única de nomes repetidos ao resultado com o limite atual: numera os pontos diferentes
        /// ("74 (2)") e atualiza o resumo do painel. Devolve a classificação para a seleção de vértices do MDT.
        /// </summary>
        private ClassificacaoNomesRepetidos AtualizarClassificacaoNomesRepetidos(ResultadoLevantamento? resultado)
        {
            var classificacao = ClassificadorNomesRepetidos.ClassificarEAplicar(resultado?.Irradiacoes, _limiteNomeRepetidoMetros);
            DefinirResumoNomesRepetidos(resultado, classificacao);
            return classificacao;
        }

        private void DefinirResumoNomesRepetidos(ResultadoLevantamento? resultado, ClassificacaoNomesRepetidos classificacao)
        {
            ResumoNomesRepetidos = resultado == null
                ? string.Empty
                : (classificacao.QuantidadeMedidosDeNovo == 0 && classificacao.QuantidadePontosDiferentes == 0)
                    ? "Neste levantamento: nenhum nome repetido."
                    : $"Neste levantamento: {classificacao.QuantidadeMedidosDeNovo} medido(s) de novo, {classificacao.QuantidadePontosDiferentes} ponto(s) diferente(s) com o mesmo nome.";
        }

        private double _toleranciaCLinear = 0.0;
        public double ToleranciaCLinear
        {
            get => _toleranciaCLinear;
            set
            {
                if (SetProperty(ref _toleranciaCLinear, value) && !EstaAtualizandoInternamente)
                {
                    AjustarParaPresetPersonalizado();
                    RecalcularLaudoQa();
                }
            }
        }

        private double _toleranciaDLinear = 0.0;
        public double ToleranciaDLinear
        {
            get => _toleranciaDLinear;
            set
            {
                if (SetProperty(ref _toleranciaDLinear, value) && !EstaAtualizandoInternamente)
                {
                    AjustarParaPresetPersonalizado();
                    RecalcularLaudoQa();
                }
            }
        }

        private ModoAvaliacaoLinearEnum _modoAvaliacaoLinearSelecionado = ModoAvaliacaoLinearEnum.ApenasRelativo;
        public ModoAvaliacaoLinearEnum ModoAvaliacaoLinearSelecionado
        {
            get => _modoAvaliacaoLinearSelecionado;
            set
            {
                if (SetProperty(ref _modoAvaliacaoLinearSelecionado, value) && !EstaAtualizandoInternamente)
                {
                    RecalcularLaudoQa();
                }
            }
        }

        public IReadOnlyList<ModoAvaliacaoLinearEnum> ModosAvaliacaoLinearDisponiveis { get; } =
            Enum.GetValues<ModoAvaliacaoLinearEnum>();

        /// <summary>Decisões do usuário sobre as exclusões de medições redundantes (D9), válidas para a caderneta atual.</summary>
        private readonly List<DecisaoExclusaoMedicao> _decisoesExclusao = new();

        /// <summary>
        /// D9: pergunta ao usuário, uma a uma, as exclusões pendentes. Sim = confirma (a medição fica fora da média);
        /// Não = mantém a medição (média de todas); Cancelar = decide depois (a poligonal fica sem aprovação).
        /// Retorna true se alguma decisão foi tomada (é preciso recalcular).
        /// </summary>
        private bool PerguntarExclusoesPendentes(ResultadoLevantamento resultado)
        {
            bool decidiu = false;
            foreach (var lance in resultado.LancesRedundantes)
            {
                foreach (var g in lance.Grandezas.Where(g => g.ExclusaoEmVigor && g.Decisao == DecisaoExclusaoEnum.Pendente))
                {
                    var excluida = g.ExclusaoProposta!;
                    string valores = string.Join("\n", g.Medicoes.Select(m =>
                        $"   {(ReferenceEquals(m, excluida) ? "→ " : "   ")}{m.Rotulo}: {m.Valor:F4} m ({m.DesvioDaMedianaMm:+0.0;-0.0} mm da mediana)"));
                    string mensagem =
                        $"Lance {lance.De} → {lance.Para}, {g.NomeGrandeza}:\n{valores}\n\n" +
                        $"A medição marcada (→) se afasta {Math.Abs(g.DesvioPropostaMm):0.0} mm da média das demais. O limite é " +
                        $"{g.LimiteMm:0.0} mm: 3 vezes o desvio-padrão que o instrumento informado explica. As demais concordam entre si.\n" +
                        "A exclusão é só estatística: o programa não sabe a causa. A mais comum é altura do instrumento " +
                        "ou do prisma anotada errada; confira a caderneta antes de decidir.\n\n" +
                        "Excluir esta medição?\n  Sim (Yes) = excluir (vale a média das demais)\n  Não (No) = manter (vale a média de todas)\n  Cancelar (Cancel) = decidir depois";
                    bool? resposta = _messageService.Perguntar(mensagem, "Medição discordante");
                    if (resposta == null) continue;

                    _decisoesExclusao.RemoveAll(d => string.Equals(d.Chave, g.ChaveExclusao, StringComparison.OrdinalIgnoreCase));
                    _decisoesExclusao.Add(new DecisaoExclusaoMedicao(
                        g.ChaveExclusao!,
                        resposta.Value ? DecisaoExclusaoEnum.Confirmada : DecisaoExclusaoEnum.Revertida,
                        Environment.UserName,
                        DateTime.Now));
                    decidiu = true;
                }
            }
            if (decidiu) ProjetoModificado = true;
            return decidiu;
        }

        /// <summary>Instrumento usado em campo (D12): presets da Tabela 2 ou ficha técnica.</summary>
        public PerfilInstrumentoViewModel PerfilInstrumento { get; }

        public ParametrosTolerancia ToleranciasAtuais => new()
        {
            EdicaoNorma = _edicaoNormaSelecionada,
            PrecisaoInstrumentoP = _toleranciaPrecisaoP,
            FactorK = _toleranciaK,
            CoeficienteAngularB = _toleranciaB,
            SigmaA = _toleranciaSigmaA,
            TermoCentragemCa = _toleranciaTermoCentragemCa,
            DenominadorPrecisaoLinear = Math.Max(1, _toleranciaDenominadorLinear),
            ErroLinearConstanteC = _toleranciaCLinear,
            CoeficienteLinearD = _toleranciaDLinear,
            C = _toleranciaC,
            ModoAvaliacaoLinear = _modoAvaliacaoLinearSelecionado,
            ToleranciaCheckDeltaXY = _toleranciaCheckDeltaXY,
            ToleranciaCheckDeltaZ = _toleranciaCheckDeltaZ,
            LimiteNomeRepetidoMetros = _limiteNomeRepetidoMetros,
            Preset = _presetToleranciaSelecionado
        };

        private int _profundidadeAtualizacaoInterna;
        private bool EstaAtualizandoInternamente => _profundidadeAtualizacaoInterna > 0;

        private void SelecionarEdicaoNorma(EdicaoNorma13133Enum norma)
        {
            var normaAnterior = _edicaoNormaSelecionada;
            _edicaoNormaSelecionada = norma;
            OnPropertyChanged(nameof(EdicaoNormaSelecionada));
            OnPropertyChanged(nameof(IsNorma2021Ativa));
            OnPropertyChanged(nameof(IsNorma1994Ativa));
            OnPropertyChanged(nameof(IsNormaPersonalizadaAtiva));
            OnPropertyChanged(nameof(ExibirCamposLegados1994));
            OnPropertyChanged(nameof(ExibirCamposNorma2021));
            OnPropertyChanged(nameof(ExibirCamposNorma2021OuPersonalizada));
            OnPropertyChanged(nameof(IsNormaCustomizavel));
            OnPropertyChanged(nameof(PresetsToleranciaDisponiveis));

            var defaultPreset = norma switch
            {
                EdicaoNorma13133Enum.Nbr13133_2021 => PresetToleranciaEnum.PoligonalPrincipalPP,
                EdicaoNorma13133Enum.Nbr13133_1994 => PresetToleranciaEnum.ClasseIIP,
                EdicaoNorma13133Enum.Personalizado => PresetToleranciaEnum.Personalizado,
                _ => PresetToleranciaEnum.PoligonalPrincipalPP
            };

            if (defaultPreset == PresetToleranciaEnum.Personalizado)
            {
                if (normaAnterior == EdicaoNorma13133Enum.Nbr13133_1994)
                {
                    AplicarPresetTolerancia(PresetToleranciaEnum.PoligonalPrincipalPP);
                    _edicaoNormaSelecionada = EdicaoNorma13133Enum.Personalizado;
                    OnPropertyChanged(nameof(EdicaoNormaSelecionada));
                }
                _presetToleranciaSelecionado = PresetToleranciaEnum.Personalizado;
                OnPropertyChanged(nameof(PresetToleranciaSelecionado));
            }
            else
            {
                PresetToleranciaSelecionado = defaultPreset;
            }

            RecalcularLaudoQa();
        }

        private void AplicarPresetTolerancia(PresetToleranciaEnum preset)
        {
            if (preset == PresetToleranciaEnum.Personalizado) return;

            _profundidadeAtualizacaoInterna++;
            try
            {
                var basePreset = preset switch
                {
                    PresetToleranciaEnum.PoligonalPrincipalPP => ParametrosTolerancia.PoligonalPrincipalPP,
                    PresetToleranciaEnum.PoligonalSecundariaPS => ParametrosTolerancia.PoligonalSecundariaPS,
                    PresetToleranciaEnum.ClasseIP => ParametrosTolerancia.ClasseIP,
                    PresetToleranciaEnum.ClasseIIP => ParametrosTolerancia.ClasseIIP,
                    PresetToleranciaEnum.ClasseIIIP => ParametrosTolerancia.ClasseIIIP,
                    PresetToleranciaEnum.ClasseIVP => ParametrosTolerancia.ClasseIVP,
                    PresetToleranciaEnum.ClasseVP => ParametrosTolerancia.ClasseVP,
                    PresetToleranciaEnum.PoligonalTrigonometrica => ParametrosTolerancia.PoligonalTrigonometrica,
                    _ => ParametrosTolerancia.PoligonalPrincipalPP
                };

                _edicaoNormaSelecionada = basePreset.EdicaoNorma;
                OnPropertyChanged(nameof(EdicaoNormaSelecionada));
                OnPropertyChanged(nameof(IsNorma2021Ativa));
                OnPropertyChanged(nameof(IsNorma1994Ativa));
                OnPropertyChanged(nameof(IsNormaPersonalizadaAtiva));
                OnPropertyChanged(nameof(ExibirCamposLegados1994));
                OnPropertyChanged(nameof(ExibirCamposNorma2021));
                OnPropertyChanged(nameof(ExibirCamposNorma2021OuPersonalizada));
                OnPropertyChanged(nameof(IsNormaCustomizavel));
                OnPropertyChanged(nameof(PresetsToleranciaDisponiveis));

                ToleranciaPrecisaoP = basePreset.PrecisaoInstrumentoP;
                ToleranciaK = basePreset.FactorK;
                ToleranciaB = basePreset.CoeficienteAngularB;
                ToleranciaSigmaA = basePreset.SigmaA;
                ToleranciaTermoCentragemCa = basePreset.TermoCentragemCa;
                ToleranciaDenominadorLinear = basePreset.DenominadorPrecisaoLinear;
                ToleranciaCLinear = basePreset.ErroLinearConstanteC;
                ToleranciaDLinear = basePreset.CoeficienteLinearD;
                ToleranciaC = basePreset.C;
                // Conferências e nome repetido são critérios do projeto: não mudam com a norma ou a classe.
                ModoAvaliacaoLinearSelecionado = basePreset.ModoAvaliacaoLinear;
            }
            finally
            {
                _profundidadeAtualizacaoInterna = Math.Max(0, _profundidadeAtualizacaoInterna - 1);
            }
        }

        private void AjustarParaPresetPersonalizado()
        {
            if (!EstaAtualizandoInternamente && _presetToleranciaSelecionado != PresetToleranciaEnum.Personalizado)
            {
                _edicaoNormaSelecionada = EdicaoNorma13133Enum.Personalizado;
                _presetToleranciaSelecionado = PresetToleranciaEnum.Personalizado;
                OnPropertyChanged(nameof(EdicaoNormaSelecionada));
                OnPropertyChanged(nameof(IsNorma2021Ativa));
                OnPropertyChanged(nameof(IsNorma1994Ativa));
                OnPropertyChanged(nameof(IsNormaPersonalizadaAtiva));
                OnPropertyChanged(nameof(ExibirCamposLegados1994));
                OnPropertyChanged(nameof(ExibirCamposNorma2021));
                OnPropertyChanged(nameof(ExibirCamposNorma2021OuPersonalizada));
                OnPropertyChanged(nameof(IsNormaCustomizavel));
                OnPropertyChanged(nameof(PresetsToleranciaDisponiveis));
                OnPropertyChanged(nameof(PresetToleranciaSelecionado));
            }
        }



        public void RecalcularLaudoQa()

        {

            if (_resultadoAtual == null) return;

            AtualizarClassificacaoNomesRepetidos(_resultadoAtual);



            var ptosConhecidos = _pontosConhecidosGlobais != null

                ? new Dictionary<string, PontoCoordenada>(_pontosConhecidosGlobais, StringComparer.OrdinalIgnoreCase)

                : new Dictionary<string, PontoCoordenada>(StringComparer.OrdinalIgnoreCase);



            var relatorio = _qaCheckService.GerarRelatorioQaChecks(

                _estacoesEmMemoria,

                _resultadoAtual,

                ptosConhecidos,

                ToleranciasAtuais);



            RelatorioQaAtual = relatorio; // o setter já notifica as propriedades formatadas
            OnPropertyChanged(nameof(TextoStatusBar));

        }



        private void NotificarPropriedadesFormatadas()

        {

            OnPropertyChanged(nameof(ErroLinearFormatado));

            OnPropertyChanged(nameof(ToleranciaLinearFormatada));

            OnPropertyChanged(nameof(ErroLinearAbsolutoFormatado));

            OnPropertyChanged(nameof(ToleranciaLinearAbsolutaFormatada));

            OnPropertyChanged(nameof(ErroAngularFormatado));

            OnPropertyChanged(nameof(ToleranciaAngularFormatada));

            OnPropertyChanged(nameof(TooltipErroLinear));

            OnPropertyChanged(nameof(TooltipToleranciaLinear));

            OnPropertyChanged(nameof(TooltipErroAngular));

            OnPropertyChanged(nameof(TooltipToleranciaAngular));

            OnPropertyChanged(nameof(ApresentacaoLinear));

        }



        /// <summary>
        /// Apresentação do fechamento linear (critério, limite, razão aplicada e estado) compartilhada pela aba
        /// "Fechamento e Tolerâncias" e pelo laudo TXT. A decisão vem do RelatorioQA gerado pelo motor.
        /// </summary>
        public ApresentacaoFechamentoLinear ApresentacaoLinear =>
            ApresentacaoFechamentoLinear.Criar(RelatorioQaAtual, UnidadeLinearSelecionada);



        // === Propriedades Formatadas Dinamicamente com Unidade e Tooltip ===

        public string ErroLinearFormatado =>

            FormatadorUnidades.FormatarLinear(RelatorioQaAtual?.ErroLinear ?? 0.0, UnidadeLinearSelecionada);



        public string ToleranciaLinearFormatada =>

            FormatadorUnidades.FormatarLinear(RelatorioQaAtual?.ToleranciaLinearAdmissivel ?? 0.0, UnidadeLinearSelecionada);



        public string ErroLinearAbsolutoFormatado =>

            FormatadorUnidades.FormatarLinear(RelatorioQaAtual?.ErroLinear ?? 0.0, UnidadeLinearSelecionada);



        public string ToleranciaLinearAbsolutaFormatada =>

            FormatadorUnidades.FormatarLinear(RelatorioQaAtual?.ToleranciaLinearAbsolutaMetros ?? 0.0, UnidadeLinearSelecionada);



        public string ErroAngularFormatado =>

            FormatadorUnidades.FormatarAngular(RelatorioQaAtual?.ErroAngular ?? 0.0, UnidadeAngularSelecionada);



        public string ToleranciaAngularFormatada =>

            FormatadorUnidades.FormatarAngular(RelatorioQaAtual?.ToleranciaAngularAdmissivel ?? 0.0, UnidadeAngularSelecionada);



        public string TooltipErroLinear =>

            FormatadorUnidades.GerarTooltipLinearCompleto(RelatorioQaAtual?.ErroLinear ?? 0.0);



        public string TooltipToleranciaLinear =>

            FormatadorUnidades.GerarTooltipLinearCompleto(RelatorioQaAtual?.ToleranciaLinearAbsolutaMetros ?? 0.0);



        public string TooltipErroAngular =>

            FormatadorUnidades.GerarTooltipAngularCompleto(RelatorioQaAtual?.ErroAngular ?? 0.0);



        public string TooltipToleranciaAngular =>

            FormatadorUnidades.GerarTooltipAngularCompleto(RelatorioQaAtual?.ToleranciaAngularAdmissivel ?? 0.0);







        // === Geometrias de Renderização ===



        private Geometry _staticTinGeometry = Geometry.Empty;



        public Geometry StaticTinGeometry { get => _staticTinGeometry; set => SetProperty(ref _staticTinGeometry, value); }



        private Geometry _staticMajorContoursGeometry = Geometry.Empty;



        public Geometry StaticMajorContoursGeometry { get => _staticMajorContoursGeometry; set => SetProperty(ref _staticMajorContoursGeometry, value); }



        private Geometry _staticMinorContoursGeometry = Geometry.Empty;



        public Geometry StaticMinorContoursGeometry { get => _staticMinorContoursGeometry; set => SetProperty(ref _staticMinorContoursGeometry, value); }



        private Geometry _staticBreaklinesGeometry = Geometry.Empty;



        public Geometry StaticBreaklinesGeometry { get => _staticBreaklinesGeometry; set => SetProperty(ref _staticBreaklinesGeometry, value); }



        private Geometry _staticPointsGeometry = Geometry.Empty;



        public Geometry StaticPointsGeometry { get => _staticPointsGeometry; set => SetProperty(ref _staticPointsGeometry, value); }







        // === Camadas (Etapa 5) ===



        private bool _exibirTin = true;



        public bool ExibirTin { get => _exibirTin; set => SetProperty(ref _exibirTin, value); }



        private bool _exibirCurvasMenores = true;



        public bool ExibirCurvasMenores { get => _exibirCurvasMenores; set => SetProperty(ref _exibirCurvasMenores, value); }



        private bool _exibirCurvasMestras = true;



        public bool ExibirCurvasMestras { get => _exibirCurvasMestras; set => SetProperty(ref _exibirCurvasMestras, value); }



        private bool _exibirBreaklines = true;



        public bool ExibirBreaklines { get => _exibirBreaklines; set => SetProperty(ref _exibirBreaklines, value); }



        private bool _exibirPontos = true;



        public bool ExibirPontos { get => _exibirPontos; set => SetProperty(ref _exibirPontos, value); }







        // === Câmera e Viewport CAD ===



        private Matrix _cameraMatrix = Matrix.Identity;



        public Matrix CameraMatrix
        {
            get => _cameraMatrix;
            set
            {
                if (!SetProperty(ref _cameraMatrix, value)) return;
                OnPropertyChanged(nameof(EspessuraPoligonalPrincipal));
                OnPropertyChanged(nameof(EspessuraPoligonalSecundaria));
                OnPropertyChanged(nameof(EspessuraPoligonalBruta));
            }
        }

        /// <summary>
        /// O desenho inteiro passa pela <see cref="CameraMatrix"/>, então a espessura de um traço está em metros do terreno:
        /// um valor fixo some com o levantamento inteiro na tela e engorda demais com zoom. Estas espessuras valem sempre
        /// os mesmos pixels na tela (o tracejado acompanha, porque é medido em espessuras).
        /// </summary>
        public static double EspessuraNaTela(Matrix camera, double pixels)
        {
            double escala = Math.Sqrt(Math.Abs(camera.M11 * camera.M22 - camera.M12 * camera.M21));
            return escala > 1e-12 && double.IsFinite(escala) ? pixels / escala : pixels;
        }

        public double EspessuraPoligonalPrincipal => EspessuraNaTela(_cameraMatrix, 2.5);
        public double EspessuraPoligonalSecundaria => EspessuraNaTela(_cameraMatrix, 2.0);
        public double EspessuraPoligonalBruta => EspessuraNaTela(_cameraMatrix, 1.5);



        private double _viewportWidth = 800;

        private double _viewportHeight = 600;



        // Origem Flutuante (Floating Origin Pattern para coordenadas geodésicas/UTM de grande magnitude)

        private double _originX = 0;

        private double _originY = 0;

        public double OriginX => _originX;

        public double OriginY => _originY;



        public void AtualizarDimensoesViewport(double width, double height)

        {

            if (width > 10 && height > 10)

            {

                _viewportWidth = width;

                _viewportHeight = height;

            }

        }



        public void ZoomExtents(IEnumerable<PontoCoordenada>? pontos = null)

        {

            var pts = (pontos as IReadOnlyList<PontoCoordenada>)
                ?? _pontosAtivosCanvas
                ?? _resultadoAtual?.TodosOsPontos
                ?? _resultadoAtual?.Poligonal
                ?? _resultadoAtual?.PoligonalBruta
                ?? pontos?.ToList();



            if (pts == null || pts.Count == 0) return;



            // Se a origem do levantamento ainda não foi calibrada, define-a a partir do ponto mínimo

            if (_originX == 0 && _originY == 0 && (Math.Abs(pts[0].X) > 1000 || Math.Abs(pts[0].Y) > 1000))

            {

                _originX = pts.Min(p => p.X);

                _originY = pts.Min(p => p.Y);

            }



            double minX = pts.Min(p => p.X) - _originX;

            double maxX = pts.Max(p => p.X) - _originX;

            double minY = pts.Min(p => p.Y) - _originY;

            double maxY = pts.Max(p => p.Y) - _originY;



            double deltaX = maxX - minX;

            double deltaY = maxY - minY;



            if (deltaX < 1.0) deltaX = 1.0;

            if (deltaY < 1.0) deltaY = 1.0;



            double w = _viewportWidth > 50 ? _viewportWidth : 800;

            double h = _viewportHeight > 50 ? _viewportHeight : 600;



            double scaleX = w / deltaX;

            double scaleY = h / deltaY;

            double scale = Math.Min(scaleX, scaleY) * 0.90; // 10% margem de segurança



            double centerX = (minX + maxX) / 2.0;

            double centerY = (minY + maxY) / 2.0;



            double offsetX = (w / 2.0) - (centerX * scale);

            double offsetY = (h / 2.0) + (centerY * scale);



            CameraMatrix = new Matrix(scale, 0, 0, -scale, offsetX, offsetY);

        }



        public void AplicarPan(double dx, double dy)

        {

            var m = CameraMatrix;

            CameraMatrix = new Matrix(m.M11, m.M12, m.M21, m.M22, m.OffsetX + dx, m.OffsetY + dy);

            SetSnapMarker(SnapMarkerX, SnapMarkerY);

        }



        public void AplicarZoom(double factor, double mousePixelX, double mousePixelY)

        {

            var m = CameraMatrix;

            double det = m.M11 * m.M22 - m.M12 * m.M21;

            double currentScale = Math.Sqrt(Math.Abs(det));

            double newScale = currentScale * factor;



            if (newScale < 1e-5 || newScale > 1e6) return;



            double newOffsetX = mousePixelX * (1.0 - factor) + m.OffsetX * factor;

            double newOffsetY = mousePixelY * (1.0 - factor) + m.OffsetY * factor;



            CameraMatrix = new Matrix(m.M11 * factor, m.M12 * factor, m.M21 * factor, m.M22 * factor, newOffsetX, newOffsetY);

            SetSnapMarker(SnapMarkerX, SnapMarkerY);

        }



        public ICommand ZoomExtentsCommand { get; }



        public System.Windows.Point GetModelCoordinates(System.Windows.Point screenPoint)

        {

            Matrix inv = CameraMatrix;

            if (!inv.HasInverse) return screenPoint;

            inv.Invert();

            var local = inv.Transform(screenPoint);

            return new System.Windows.Point(local.X + _originX, local.Y + _originY);

        }



        public void SetRubberBand(double? startX, double? startY, double? endX, double? endY)

        {

            RubberBandStartX = startX; RubberBandStartY = startY;

            RubberBandEndX = endX; RubberBandEndY = endY;



            if (startX.HasValue && startY.HasValue && endX.HasValue && endY.HasValue)

            {

                var geom = new StreamGeometry();

                using (var ctx = geom.Open())

                {

                    ctx.BeginFigure(new System.Windows.Point(startX.Value - _originX, startY.Value - _originY), false, false);

                    ctx.LineTo(new System.Windows.Point(endX.Value - _originX, endY.Value - _originY), true, false);

                }

                geom.Freeze();

                DynamicRubberBandGeometry = geom;

            }

            else DynamicRubberBandGeometry = Geometry.Empty;



        }



        public double? RubberBandStartX { get; private set; }



        public double? RubberBandStartY { get; private set; }



        public double? RubberBandEndX { get; private set; }



        public double? RubberBandEndY { get; private set; }



        private Geometry _dynamicRubberBandGeometry = Geometry.Empty;



        public Geometry DynamicRubberBandGeometry { get => _dynamicRubberBandGeometry; set => SetProperty(ref _dynamicRubberBandGeometry, value); }



        public double? SnapMarkerX { get; private set; }



        public double? SnapMarkerY { get; private set; }



        private Geometry _snapMarkerGeometry = Geometry.Empty;



        public Geometry SnapMarkerGeometry { get => _snapMarkerGeometry; set => SetProperty(ref _snapMarkerGeometry, value); }



        public void SetSnapMarker(double? x, double? y)

        {

            SnapMarkerX = x;

            SnapMarkerY = y;



            if (x.HasValue && y.HasValue)

            {

                double det = CameraMatrix.M11 * CameraMatrix.M22 - CameraMatrix.M12 * CameraMatrix.M21;

                double escala = Math.Sqrt(Math.Abs(det));

                if (escala < 1e-9) escala = 1.0;

                

                double halfSize = (10.0 / escala) / 2.0;

                double centerX = x.Value - _originX;

                double centerY = y.Value - _originY;



                var geom = new RectangleGeometry(new System.Windows.Rect(centerX - halfSize, centerY - halfSize, halfSize * 2, halfSize * 2));

                geom.Freeze();

                SnapMarkerGeometry = geom;

            }

            else

            {

                SnapMarkerGeometry = Geometry.Empty;

            }

        }



        private IReadOnlyList<PontoCoordenada>? _pontosAtivosCanvas;

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public double? GetElevation(int vertexId)
        {
            if (_pontosAtivosCanvas != null && (uint)vertexId < (uint)_pontosAtivosCanvas.Count)
            {
                return _pontosAtivosCanvas[vertexId].Z;
            }

            if (_resultadoAtual != null && (uint)vertexId < (uint)_resultadoAtual.TodosOsPontos.Count)
            {
                return _resultadoAtual.TodosOsPontos[vertexId].Z;
            }

            return null;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public PontoCoordenada? ObterPontoPorIndice(int vertexId)
        {
            if (_pontosAtivosCanvas != null && (uint)vertexId < (uint)_pontosAtivosCanvas.Count)
            {
                return _pontosAtivosCanvas[vertexId];
            }

            if (_resultadoAtual != null && (uint)vertexId < (uint)_resultadoAtual.TodosOsPontos.Count)
            {
                return _resultadoAtual.TodosOsPontos[vertexId];
            }

            return null;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public string? ObterIdentificadorVertice(int vertexId)
        {
            var p = ObterPontoPorIndice(vertexId);
            if (p == null) return null;
            return !string.IsNullOrWhiteSpace(p.Nome) ? p.NomeExibicao : vertexId.ToString();
        }



        private Geometry _dynamicMeasurementGeometry = Geometry.Empty;

        public Geometry DynamicMeasurementGeometry { get => _dynamicMeasurementGeometry; set => SetProperty(ref _dynamicMeasurementGeometry, value); }



        public void SetMeasurementBand(double? startX, double? startY, double? endX, double? endY)

        {

            if (startX.HasValue && startY.HasValue && endX.HasValue && endY.HasValue)

            {

                var geom = new StreamGeometry();

                using (var ctx = geom.Open())

                {

                    ctx.BeginFigure(new System.Windows.Point(startX.Value - _originX, startY.Value - _originY), false, false);

                    ctx.LineTo(new System.Windows.Point(endX.Value - _originX, endY.Value - _originY), true, false);

                }

                geom.Freeze();

                DynamicMeasurementGeometry = geom;

            }

            else

            {

                DynamicMeasurementGeometry = Geometry.Empty;

            }

        }



        private string _textoMedicaoAtual = "";

        public string TextoMedicaoAtual { get => _textoMedicaoAtual; set => SetProperty(ref _textoMedicaoAtual, value); }

        

        private string _textoInspecaoAtual = "";

        public string TextoInspecaoAtual { get => _textoInspecaoAtual; set => SetProperty(ref _textoInspecaoAtual, value); }

        

        private bool _temMedicaoAtiva;

        public bool TemMedicaoAtiva { get => _temMedicaoAtiva; set => SetProperty(ref _temMedicaoAtiva, value); }

        

        private bool _temInspecaoAtiva;

        public bool TemInspecaoAtiva { get => _temInspecaoAtiva; set => SetProperty(ref _temInspecaoAtiva, value); }



        public void NotificarMedicao(double dh, double di, double dz, double inclinacao, double azimute)

        {

            TextoMedicaoAtual = $"DH: {dh:F3}m | DI: {di:F3}m | ΔZ: {dz:F3}m | Inc: {inclinacao:F3}% | Az: {azimute:F4}°";

            TemMedicaoAtiva = true;

            TemInspecaoAtiva = false;

        }

        

        public void LimparMedicao()

        {

            TemMedicaoAtiva = false;

            TextoMedicaoAtual = "";

        }

        

        public void NotificarElementoInspecionado(int? verticeId, double? x, double? y, double? z, string? descricao)
        {
            if (verticeId.HasValue)
            {
                var ponto = ObterPontoPorIndice(verticeId.Value);
                if (ponto != null)
                {
                    string nomePonto = !string.IsNullOrWhiteSpace(ponto.Nome) ? ponto.NomeExibicao : verticeId.Value.ToString();
                    double coordX = x ?? ponto.X;
                    double coordY = y ?? ponto.Y;
                    double coordZ = z ?? ponto.Z;

                    var sb = new System.Text.StringBuilder();
                    sb.Append($"Ponto: {nomePonto} | X: {coordX:F3} | Y: {coordY:F3} | Z: {coordZ:F3} m");

                    if (!string.IsNullOrWhiteSpace(ponto.Descricao))
                    {
                        sb.Append($" | Desc: {ponto.Descricao}");
                        if (ponto.EhPontoPoligonal)
                        {
                            sb.Append(" (Poligonal)");
                        }
                    }
                    else if (ponto.EhPontoPoligonal)
                    {
                        sb.Append(" | Poligonal");
                    }

                    TextoInspecaoAtual = sb.ToString();
                }
                else
                {
                    string rotulo = !string.IsNullOrWhiteSpace(descricao) ? descricao : $"Vértice {verticeId.Value}";
                    string strZ = z.HasValue ? $"{z.Value:F3} m" : "N/A";
                    double coordX = x ?? 0.0;
                    double coordY = y ?? 0.0;
                    TextoInspecaoAtual = $"{rotulo} | X: {coordX:F3} | Y: {coordY:F3} | Z: {strZ}";
                }
            }
            else
            {
                TextoInspecaoAtual = descricao ?? "";
            }

            TemInspecaoAtiva = true;
            TemMedicaoAtiva = false;
        }

        

        public void LimparInspecao()

        {

            TemInspecaoAtiva = false;

            TextoInspecaoAtual = "";

        }



        public bool PodeTraçarBreaklines => EstadoAtualMotor == EstadoMotor.Compensado && !IsTopologyRebuilding;

        public string TooltipBreaklines => PodeTraçarBreaklines 

            ? "Traçar linhas obrigatórias de quebra (MDT)" 

            : "Compense a poligonal primeiro para gerar o MDT base";



        public void NotificarAviso(string mensagem) => _messageService.MostrarAviso(mensagem, "Atenção");



        private CadToolMode _modoFerramentaAtiva = CadToolMode.Inspecao;

        public CadToolMode ModoFerramentaAtiva

        {

            get => _modoFerramentaAtiva;

            set

            {

                if (value == CadToolMode.Breakline && !PodeTraçarBreaklines)

                {

                    _messageService.MostrarAviso("A malha triangular do terreno (MDT) ainda não foi gerada. É necessário compensar a poligonal antes de definir linhas obrigatórias.", "Atenção");

                    return;

                }



                if (SetProperty(ref _modoFerramentaAtiva, value))

                {

                    OnPropertyChanged(nameof(EhModoInspecao));

                    OnPropertyChanged(nameof(EhModoBreakline));

                    OnPropertyChanged(nameof(EhModoMedicao));

                    if (value == CadToolMode.Breakline) MostrarBreaklines = true;

                }

            }

        }



        public bool EhModoInspecao => ModoFerramentaAtiva == CadToolMode.Inspecao;

        public bool EhModoBreakline => ModoFerramentaAtiva == CadToolMode.Breakline;

        public bool EhModoMedicao => ModoFerramentaAtiva == CadToolMode.Medicao;



        public ICommand MudarFerramentaCadCommand { get; }







        // === fÍndice Espacial ===



        public KdTree2D? SpatialIndex { get; private set; }



        public BvhTree2D? EdgeSpatialIndex { get; private set; }



        private bool _isTopologyRebuilding;

        public bool IsTopologyRebuilding 

        { 

            get => _isTopologyRebuilding; 

            private set 

            { 

                if (SetProperty(ref _isTopologyRebuilding, value))

                {

                    OnPropertyChanged(nameof(PodeTraçarBreaklines));

                    OnPropertyChanged(nameof(TooltipBreaklines));

                    ((AsyncRelayCommand<Breakline>)ConsolidarBreaklineCommand)?.NotifyCanExecuteChanged();

                }

            } 

        }







        // === Coleffues ===



        public BulkObservableCollection<LeituraViewModel> Visadas { get; } = [];

        public ICollectionView VisadasView { get; }



        public ObservableCollection<EstacaoCaminhamentoItemViewModel> EstacoesCaminhamento { get; } = [];

        private Dictionary<string, PontoCoordenada> _pontosConhecidosGlobais = new(StringComparer.OrdinalIgnoreCase);



                public BulkObservableCollection<PontoCoordenada> ResultadosCaderneta { get; } = [];



        public ObservableCollection<SequenciaPoligonalViewModel> Poligonais { get; } = [];

        /// <summary>T5: rede achada pelo detector topológico (T4) na caderneta carregada; null antes de importar.</summary>
        public RedePoligonal? RedeDetectada { get; private set; }

        /// <summary>T5: poligonais detectadas, como aparecem na aba Poligonal.</summary>
        public ObservableCollection<PoligonalDetectadaItemViewModel> PoligonaisDetectadas { get; } = [];

        /// <summary>T5: avisos do detector (vantes com descritor fora do padrão, vértice visado fora dos lances, órfãs).</summary>
        public ObservableCollection<string> AvisosRedeDetectada { get; } = [];

        public bool PossuiPoligonaisDetectadas => PoligonaisDetectadas.Count > 0;

        /// <summary>D13: opções de finalidade do levantamento, como aparecem na tela.</summary>
        public IReadOnlyList<KeyValuePair<FinalidadeLevantamentoEnum, string>> FinalidadesDisponiveis { get; } =
        [
            new(FinalidadeLevantamentoEnum.LevantamentoNbr13133, "Levantamento topográfico (NBR 13133)"),
            new(FinalidadeLevantamentoEnum.GeorreferenciamentoIncra, "Georreferenciamento de imóvel rural (INCRA)")
        ];

        private FinalidadeLevantamentoEnum _finalidade = FinalidadeLevantamentoEnum.LevantamentoNbr13133;

        /// <summary>
        /// D13/T19: finalidade do levantamento, gravada no projeto. Com INCRA, a PS sem fechamento angular fica
        /// "Não conforme (MTGIR)" mesmo com aceite do RT e não sai como conforme.
        /// </summary>
        public FinalidadeLevantamentoEnum FinalidadeSelecionada
        {
            get => _finalidade;
            set
            {
                if (SetProperty(ref _finalidade, value))
                {
                    ProjetoModificado = true;
                    OnPropertyChanged(nameof(FinalidadeAviso));
                }
            }
        }

        public string FinalidadeAviso => _finalidade == FinalidadeLevantamentoEnum.GeorreferenciamentoIncra
            ? "INCRA: secundária sem visada de orientação na chegada não sai como conforme (MTGIR 2ª ed., p. 41), nem com aceite do responsável técnico."
            : "NBR 13133: secundária sem visada de orientação na chegada só vale com aceite do responsável técnico (5.6.5 a)).";

        /// <summary>T6: estado da rede (PP aprovada → PS liberadas; PP alterada → PS invalidadas).</summary>
        private readonly CalculoRedePoligonal _calculoRede = new();
        public CalculoRedePoligonal CalculoRede => _calculoRede;

        private void AtualizarSituacaoPoligonaisDetectadas()
        {
            foreach (var item in PoligonaisDetectadas)
                item.AtualizarSituacao(_calculoRede, _secundariasCalculadas.TryGetValue(item.Nome, out var calc) ? calc : null);
        }

        /// <summary>T10: secundárias que o usuário mandou calcular; recalculadas a cada processamento, depois da PP.</summary>
        private readonly HashSet<string> _secundariasSolicitadas = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>T10: aceites do RT gravados (presos à versão da PP e ao resultado da PS).</summary>
        private readonly List<AceiteRegistrado> _aceitesSecundarias = new();

        private readonly Dictionary<string, SecundariaCalculada> _secundariasCalculadas = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>T10: PS calculadas no último processamento.</summary>
        public IReadOnlyDictionary<string, SecundariaCalculada> SecundariasCalculadas => _secundariasCalculadas;

        public IAsyncRelayCommand<PoligonalDetectadaItemViewModel?> CalcularSecundariaCommand { get; private set; } = null!;
        public IAsyncRelayCommand<PoligonalDetectadaItemViewModel?> RegistrarAceiteSecundariaCommand { get; private set; } = null!;
        public IRelayCommand<PoligonalDetectadaItemViewModel?> ExportarRelatorioSecundariaCommand { get; private set; } = null!;

        /// <summary>
        /// T10: calcula as PS pedidas sobre a PP recém-registrada e junta vértices e irradiações das que servem de
        /// apoio ao resultado (antes do QA, desenho, MDT e exportações). Devolve null se nenhuma foi pedida.
        /// </summary>
        private ResultadoSecundarias? ProcessarSecundarias(ResultadoLevantamento resultado)
        {
            _secundariasCalculadas.Clear();
            if (_secundariasSolicitadas.Count == 0 || RedeDetectada == null || string.IsNullOrWhiteSpace(resultado.VersaoPrincipal))
                return null;

            var sec = ProcessadorSecundarias.Processar(_calculoRede, RedeDetectada, _secundariasSolicitadas.ToList(), _estacoesEmMemoria,
                resultado.Poligonal, PerfilInstrumento.PerfilEfetivo, FinalidadeSelecionada, _aceitesSecundarias.ToList(), _decisoesExclusao.ToList());
            foreach (var c in sec.Calculadas) _secundariasCalculadas[c.Detectada.Nome] = c;
            if (sec.Vertices.Count + sec.Irradiacoes.Count > 0) resultado.AplicarSecundarias(sec.Vertices, sec.Irradiacoes);
            foreach (var nome in sec.AceitesDescartados)
                _aceitesSecundarias.RemoveAll(a => string.Equals(a.Secundaria, nome, StringComparison.OrdinalIgnoreCase));
            if (sec.AceitesDescartados.Count > 0) ProjetoModificado = true;
            return sec;
        }

        private async Task CalcularSecundariaAsync(PoligonalDetectadaItemViewModel? item)
        {
            if (item == null || item.EhPrincipal) return;
            if (!_calculoRede.SecundariaLiberada)
            {
                _messageService.MostrarErro(new PoligonalPrincipalNaoAprovadaException(item.Nome, _calculoRede.EstadoPrincipal).Message, "Secundária bloqueada");
                return;
            }
            if (_secundariasSolicitadas.Add(item.Nome)) ProjetoModificado = true;
            await ProcessarAsync(perguntarExclusoes: false);
        }

        private async Task RegistrarAceiteSecundariaAsync(PoligonalDetectadaItemViewModel? item)
        {
            if (item == null || !_secundariasCalculadas.TryGetValue(item.Nome, out var calc)) return;
            if (_calculoRede.Secundaria(item.Nome) is not { PendenteAceiteRt: true, Aceite: null })
            {
                _messageService.MostrarAviso($"A {item.Nome} não está pendente de aceite: o aceite do responsável técnico só cobre a falta do fechamento angular, com linear e cota dentro da tolerância.", "Aceite do responsável técnico");
                return;
            }

            string resumo = $"{item.Nome}: {calc.Conformidade.RequisitoNaoAtendido} {calc.Conformidade.Observacao} {item.Resumo}";
            if (FinalidadeSelecionada == FinalidadeLevantamentoEnum.GeorreferenciamentoIncra)
                resumo += " Finalidade INCRA: o aceite fica registrado, mas a PS continua não conforme ao MTGIR.";
            var aceite = _dialogService.SolicitarAceiteRt(item.Nome, resumo.Trim());
            if (aceite == null) return;

            _aceitesSecundarias.RemoveAll(a => string.Equals(a.Secundaria, item.Nome, StringComparison.OrdinalIgnoreCase));
            _aceitesSecundarias.Add(new AceiteRegistrado(item.Nome, aceite, _calculoRede.VersaoPrincipal!, calc.AssinaturaSecundaria));
            ProjetoModificado = true;
            await ProcessarAsync(perguntarExclusoes: false);
        }

        private void ExportarRelatorioSecundaria(PoligonalDetectadaItemViewModel? item)
        {
            if (item == null || !_secundariasCalculadas.TryGetValue(item.Nome, out var calc)) return;
            var caminho = _dialogService.SelecionarArquivoSalvamento("Relatório da secundária (*.txt)|*.txt|Todos (*.*)|*.*",
                $"Exportar relatório da {item.Nome}", $"Relatorio_{item.Nome}.txt", ".txt");
            if (string.IsNullOrEmpty(caminho)) return;
            try
            {
                System.IO.File.WriteAllText(caminho, MontarTextoRelatorioSecundaria(calc), System.Text.Encoding.UTF8);
                _messageService.MostrarSucesso($"Relatório da {item.Nome} exportado:\n{caminho}", "Relatório exportado");
            }
            catch (Exception ex)
            {
                _messageService.MostrarErro($"Erro ao exportar o relatório da {item.Nome}: {ex.Message}", "Falha na exportação");
            }
        }

        /// <summary>T10: uma linha por PS detectada para o relatório da PP.</summary>
        private IReadOnlyList<ResumoSecundariaRelatorio> ResumirSecundariasParaRelatorio()
        {
            var lista = new List<ResumoSecundariaRelatorio>();
            foreach (var item in PoligonaisDetectadas.Where(p => !p.EhPrincipal))
            {
                var pontos = _resultadoAtual?.Irradiacoes.Where(p => string.Equals(p.PoligonalOrigem, item.Nome, StringComparison.OrdinalIgnoreCase)).ToList()
                             ?? new List<PontoCoordenada>();
                lista.Add(new ResumoSecundariaRelatorio(item.Nome, item.Sequencia,
                    item.Calculo?.Conformidade.Rotulo ?? $"não calculada — {item.Situacao}",
                    item.Calculada ? item.Resumo : null,
                    pontos.Count(p => p.EhPontoPoligonal), pontos.Count(p => !p.EhPontoPoligonal)));
            }
            return lista;
        }

        /// <summary>
        /// NBR 13133:2021, 5.6.7: desvios-padrão dos vértices da principal e das secundárias calculadas (Anexos E, F e L).
        /// Falha inesperada vira aviso no relatório: não pode derrubar o cálculo.
        /// </summary>
        /// <summary>Desvios-padrão dos vértices do último cálculo (null antes de calcular).</summary>
        public ResultadoPrecisaoRede? PrecisaoRede => _resultadoAtual?.PrecisaoRede;

        /// <summary>Desvios-padrão das irradiações do último cálculo (null antes de calcular).</summary>
        public ResultadoPrecisaoIrradiacoes? PrecisaoIrradiacoes => _resultadoAtual?.PrecisaoIrradiacoes;

        /// <summary>NBR 13133:2021, 5.6.7: σ de cada irradiação (E.1 e F.3) a partir do σ da estação e da ré.</summary>
        private ResultadoPrecisaoIrradiacoes? CalcularPrecisaoIrradiacoes(ResultadoLevantamento resultado)
        {
            if (resultado.PrecisaoRede is not { Principal.Count: > 0 } rede) return null;
            try
            {
                return TopoGente.Core.Services.PrecisaoIrradiacoes.Calcular(resultado, rede, PerfilInstrumento.PerfilEfetivo);
            }
            catch (Exception ex)
            {
                resultado.PrecisaoRede = rede with { Avisos = rede.Avisos.Append($"Precisão das irradiações não calculada: {ex.Message}").ToList() };
                return null;
            }
        }

        private ResultadoPrecisaoRede? CalcularPrecisaoRede(ResultadoLevantamento resultado)
        {
            if (RedeDetectada == null || resultado.Poligonal.Count < 2 || Poligonais.Count == 0) return null;
            try
            {
                return PrecisaoRedePoligonal.Calcular(RedeDetectada, Poligonais[0].Estacoes.ToList(), _estacoesEmMemoria, resultado.Poligonal,
                    _secundariasCalculadas.Values.Select(c => (c.Detectada, c.Resultado)), PerfilInstrumento.PerfilEfetivo, _decisoesExclusao.ToList());
            }
            catch (Exception ex)
            {
                return new ResultadoPrecisaoRede { Avisos = new[] { $"Precisão dos vértices não calculada: {ex.Message}" } };
            }
        }

        /// <summary>Texto do relatório da PS (T9), montado por <see cref="FormatadorRelatorioSecundaria"/>.</summary>
        public string MontarTextoRelatorioSecundaria(SecundariaCalculada calc) =>
            FormatadorRelatorioSecundaria.Formatar(new DadosRelatorioSecundaria
            {
                Detectada = calc.Detectada,
                Resultado = calc.Resultado,
                Conformidade = calc.Conformidade,
                Controles = calc.Controles,
                Tolerancias = ParametrosTolerancia.PoligonalSecundariaPS,
                Finalidade = FinalidadeSelecionada,
                Irradiacoes = calc.Irradiacoes,
                Precisao = _resultadoAtual?.PrecisaoRede?.Secundarias.TryGetValue(calc.Detectada.Nome, out var sigmas) == true
                    ? sigmas : Array.Empty<SigmaVertice>(),
                PrecisaoIrradiacoes = _resultadoAtual?.PrecisaoIrradiacoes?.PorEstacao
                    .Where(e => string.Equals(e.Poligonal, calc.Detectada.Nome, StringComparison.OrdinalIgnoreCase)).ToList()
                    ?? new List<PrecisaoIrradiacoesEstacao>(),
                NomeArquivo = NomeArquivoAtual ?? string.Empty,
                EmitidoEm = DateTime.Now
            });

        /// <summary>Roda o detector (T4) sobre as ocupações e atualiza a lista da tela.</summary>
        private void AtualizarRedeDetectada(IReadOnlyList<Estacao> ocupacoes)
        {
            PoligonaisDetectadas.Clear();
            AvisosRedeDetectada.Clear();
            _calculoRede.Reiniciar(); // nova caderneta: nenhuma poligonal calculada
            _secundariasSolicitadas.Clear();
            _aceitesSecundarias.Clear();
            _secundariasCalculadas.Clear();
            RedeDetectada = ocupacoes.Count == 0 ? null : DetectorRedePoligonal.Detectar(ocupacoes);
            if (RedeDetectada != null)
            {
                foreach (var p in RedeDetectada.Todas)
                    PoligonaisDetectadas.Add(new PoligonalDetectadaItemViewModel(p));
                foreach (var a in RedeDetectada.Avisos)
                    AvisosRedeDetectada.Add(a);
                if (RedeDetectada.EstacoesOrfas.Count > 0)
                    AvisosRedeDetectada.Add("Ocupações fora de qualquer poligonal: " +
                        string.Join("; ", RedeDetectada.EstacoesOrfas.Select(o => o.Rotulo)) + ".");
            }
            OnPropertyChanged(nameof(RedeDetectada));
            OnPropertyChanged(nameof(PossuiPoligonaisDetectadas));
        }

        /// <summary>T5: lances das poligonais detectadas que não estão em nenhuma sequência deste cálculo.</summary>
        private List<string> LancesDetectadosForaDoCalculo(IEnumerable<IReadOnlyList<string>> sequenciasEmCalculo)
        {
            if (RedeDetectada == null) return new List<string>();
            var emCalculo = new HashSet<string>(sequenciasEmCalculo
                .SelectMany(seq => seq.Zip(seq.Skip(1), (de, para) => ClassificadorGrafo.ChaveLance(de, para))),
                StringComparer.OrdinalIgnoreCase);
            return RedeDetectada.Todas.SelectMany(p => p.Lances)
                .Select(l => ClassificadorGrafo.ChaveLance(l.De, l.Para))
                .Where(k => !emCalculo.Contains(k))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }



        private SequenciaPoligonalViewModel? _poligonalSelecionada;



        public SequenciaPoligonalViewModel? PoligonalSelecionada



        {



            get => _poligonalSelecionada;



            set { if (SetProperty(ref _poligonalSelecionada, value)) NotifyCommandStates(); }



        }



        public ObservableCollection<string> EstacoesDisponiveis { get; } = [];



        private string? _estacaoDisponivelSelecionada;



        public string? EstacaoDisponivelSelecionada { get => _estacaoDisponivelSelecionada; set => SetProperty(ref _estacaoDisponivelSelecionada, value); }



        private string? _estacaoSequenciaSelecionada;



        public string? EstacaoSequenciaSelecionada { get => _estacaoSequenciaSelecionada; set => SetProperty(ref _estacaoSequenciaSelecionada, value); }



        private int _formatoArquivoIndex = 0;



        public int FormatoArquivoIndex { get => _formatoArquivoIndex; set => SetProperty(ref _formatoArquivoIndex, value); }







        // === Parâmetros TIN ===



        private double _stepInterval = 1.0;

        public double StepInterval

        {

            get => _stepInterval;

            set

            {

                if (value > 0.05 && SetProperty(ref _stepInterval, value))

                {

                    if (_resultadoAtual != null && _resultadoAtual.TodosOsPontos.Any() && !IsTopologyRebuilding)

                    {

                        IsTopologyRebuilding = true;

                        Task.Run(() =>

                        {

                            try

                            {

                                ProcessarGeometriasAtuais();

                            }

                            finally

                            {

                                RunOnUiThread(() => IsTopologyRebuilding = false);

                            }

                        });

                    }

                }

            }

        }



        public ObservableCollection<double> EquidistanciasDisponiveis { get; } = [0.25, 0.5, 1.0, 2.0, 5.0];



        private readonly double _anchorElevation = 100.0;

        public double AnchorElevation => _anchorElevation;



        private readonly int _majorContourFrequency = 5;

        public int MajorContourFrequency => _majorContourFrequency;







        // === Undo/Redo ===



        private readonly Stack<Commands.IUndoableCommand> _undoStack = new();



        private readonly Stack<Commands.IUndoableCommand> _redoStack = new();



        public ICommand UndoCommand { get; }



        public ICommand RedoCommand { get; }



        public void ExecuteCommand(Commands.IUndoableCommand command)



        {



            command.Execute();



            _undoStack.Push(command);



            _redoStack.Clear();



            NotifyUndoRedo();



        }



        public void Undo()



        {



            if (_undoStack.Count > 0) { var c = _undoStack.Pop(); c.Undo(); _redoStack.Push(c); NotifyUndoRedo(); }



        }



        public void Redo()



        {



            if (_redoStack.Count > 0) { var c = _redoStack.Pop(); c.Execute(); _undoStack.Push(c); NotifyUndoRedo(); }



        }



        private void NotifyUndoRedo()



        {



            (UndoCommand as RelayCommand)?.RaiseCanExecuteChanged();



            (RedoCommand as RelayCommand)?.RaiseCanExecuteChanged();



        }







        // === Commands ===



        public ICommand ImportarCadernetaCommand { get; }



        public ICommand AbrirProjetoCommand { get; }



        public ICommand SalvarProjetoCommand { get; }



        public ICommand AdicionarPoligonalCommand { get; }



        public ICommand RemoverPoligonalCommand { get; }



        public ICommand AdicionarSequenciaCommand { get; }



        public ICommand RemoverSequenciaCommand { get; }



        public ICommand SubirSequenciaCommand { get; }



        public ICommand DescerSequenciaCommand { get; }



        public ICommand ProcessarCommand { get; }



        public ICommand ExportarTxtCommand { get; }



        public ICommand ExportarDxfCommand { get; }

        public ICommand RecalcularMalhaCommand { get; }

        public ICommand ExportarRelatorioQaCommand { get; }



        public ICommand ConsolidarBreaklineCommand { get; }



        public ICommand DeletarElementoSelecionadoCommand { get; }



        public ICommand RowEditEndingCommand { get; }







        // === Modulo 3: Verificacao de Linha de Base ===



        private ModoCalculoPoligonal _modoCalculo = ModoCalculoPoligonal.CompensacaoBowditch;

        public ModoCalculoPoligonal ModoCalculo

        {

            get => _modoCalculo;

            set

            {

                if (SetProperty(ref _modoCalculo, value))

                {

                    OnPropertyChanged(nameof(IsVerificacaoLinhaBaseAtiva));

                    OnPropertyChanged(nameof(IsModoBowditchAtivo));

                    OnPropertyChanged(nameof(IsModoLinhaBaseAtivo));

                    OnPropertyChanged(nameof(LaudoLinhaBaseVisivel));



                    if (value == ModoCalculoPoligonal.VerificacaoLinhaBase)

                    {

                        SugerirLinhaBasePreliminar();

                    }



                    // Apenas recalcula automaticamente se o levantamento já tiver sido compensado previamente pelo usuário

                    if (_estacoesEmMemoria.Count > 0 && PodeProcessar() && 

                        (EstadoAtualMotor is EstadoMotor.Compensado or EstadoMotor.ReprovadoNorma or EstadoMotor.PendenteConfirmacao))

                    {

                        _ = ProcessarAsync(perguntarExclusoes: false); // recálculo automático não repete as perguntas D9

                    }

                }

            }

        }



        public bool IsVerificacaoLinhaBaseAtiva => ModoCalculo == ModoCalculoPoligonal.VerificacaoLinhaBase;



        public bool IsModoBowditchAtivo

        {

            get => ModoCalculo == ModoCalculoPoligonal.CompensacaoBowditch;

            set

            {

                if (value) ModoCalculo = ModoCalculoPoligonal.CompensacaoBowditch;

            }

        }



        public bool IsModoLinhaBaseAtivo

        {

            get => ModoCalculo == ModoCalculoPoligonal.VerificacaoLinhaBase;

            set

            {

                if (value) ModoCalculo = ModoCalculoPoligonal.VerificacaoLinhaBase;

            }

        }



        private string _pontoPartidaLinhaBase = string.Empty;

        public string PontoPartidaLinhaBase

        {

            get => _pontoPartidaLinhaBase;

            set => SetProperty(ref _pontoPartidaLinhaBase, value);

        }



        private string _pontoChegadaLinhaBase = string.Empty;

        public string PontoChegadaLinhaBase

        {

            get => _pontoChegadaLinhaBase;

            set => SetProperty(ref _pontoChegadaLinhaBase, value);

        }



        private LaudoDiscrepanciaLinhaBase? _laudoLinhaBase;

        public LaudoDiscrepanciaLinhaBase? LaudoLinhaBase

        {

            get => _laudoLinhaBase;

            set

            {

                if (SetProperty(ref _laudoLinhaBase, value))

                {

                    OnPropertyChanged(nameof(LaudoLinhaBaseVisivel));

                }

            }

        }



        public bool LaudoLinhaBaseVisivel => LaudoLinhaBase is not null && IsVerificacaoLinhaBaseAtiva;



        public ICommand ExecutarVerificacaoLinhaBaseCommand { get; }



        // === Construtor ===



        public DashboardViewModel(



            Func<ITerrainTriangulator> triangulatorFactory,



            Func<ITopographicAnalytics> analyticsFactory,



            ILeituraArquivoFactory leitorFactory,



            IOrganizarCaminhamento organizador,



            ILevantamentoProcessor processador,



            IQaCheckService qaCheckService,



            IClassificadorGrafo classificadorGrafo,



            IArquivoProjetoService projetoService,



            IExportarTxtService exportarTxtService,



            IExportadorDxfService exportadorDxfService,



            IDialogService dialogService,



            IFileService fileService,



            IMessageService messageService,
            IFormatadorMemorialPericialService? formatadorMemorialPericial = null)



        {



            // T14/D12: perfil do instrumento (σ a priori do Anexo E). Não altera tolerâncias.
            PerfilInstrumento = new PerfilInstrumentoViewModel(() => ToleranciasAtuais);
            PerfilInstrumento.PerfilAlterado += (_, _) => ProjetoModificado = true;
            PropertyChanged += (_, e) =>
            {
                // A classe da poligonal muda o perfil nominal e o aviso de compatibilidade.
                if (e.PropertyName != null &&
                    (e.PropertyName.StartsWith("Tolerancia", StringComparison.Ordinal) ||
                     e.PropertyName is nameof(PresetToleranciaSelecionado) or nameof(EdicaoNormaSelecionada)))
                {
                    PerfilInstrumento.NotificarToleranciasAlteradas();
                }
            };

            _triangulatorFactory = triangulatorFactory; _analyticsFactory = analyticsFactory; _triangulator = _triangulatorFactory(); _analytics = (_triangulator as ITopographicAnalytics) ?? _analyticsFactory();



            _leitorFactory = leitorFactory; _organizador = organizador;



            _processador = processador; _qaCheckService = qaCheckService;



            _classificadorGrafo = classificadorGrafo; _projetoService = projetoService;



            _exportarTxtService = exportarTxtService; _exportadorDxfService = exportadorDxfService;



            _dialogService = dialogService; _fileService = fileService; _messageService = messageService;
            _formatadorMemorialPericial = formatadorMemorialPericial ?? new FormatadorMemorialPericialService();



            _dispatcher = System.Threading.Thread.CurrentThread.GetApartmentState() == System.Threading.ApartmentState.STA
                ? System.Windows.Threading.Dispatcher.FromThread(System.Threading.Thread.CurrentThread)
                : null;



            WeakReferenceMessenger.Default.Register<ResultadoMdtMensagem>(this);



            WeakReferenceMessenger.Default.Register<TopologyChangedMessage>(this);



            RowEditEndingCommand              = new AsyncRelayCommand<object>(OnRowEditEndingAsync);



            ConsolidarBreaklineCommand        = new AsyncRelayCommand<Breakline>(ConsolidarBreaklineAsync, _ => PodeTraçarBreaklines);



            DeletarElementoSelecionadoCommand = new AsyncRelayCommand(DeletarElementoSelecionadoAsync);



            UndoCommand = new RelayCommand(_ => Undo(), _ => _undoStack.Count > 0);



            RedoCommand = new RelayCommand(_ => Redo(), _ => _redoStack.Count > 0);



            ImportarCadernetaCommand = new AsyncRelayCommand(ImportarCadernetaAsync);



            AbrirProjetoCommand      = new AsyncRelayCommand(AbrirProjetoAsync);



            SalvarProjetoCommand     = new AsyncRelayCommand(SalvarProjetoAsync);



            AdicionarPoligonalCommand = new RelayCommand(_ => OnAdicionarPoligonal());



            RemoverPoligonalCommand   = new RelayCommand(_ => OnRemoverPoligonal(),   _ => PoligonalSelecionada?.EhPrincipal == false);



            AdicionarSequenciaCommand = new RelayCommand(_ => OnAdicionarSequencia(), _ => PoligonalSelecionada != null && !string.IsNullOrWhiteSpace(EstacaoDisponivelSelecionada));



            RemoverSequenciaCommand   = new RelayCommand(_ => OnRemoverSequencia(),   _ => PoligonalSelecionada != null && !string.IsNullOrWhiteSpace(EstacaoSequenciaSelecionada));



            SubirSequenciaCommand     = new RelayCommand(_ => OnSubirSequencia(),     _ => PoligonalSelecionada != null && !string.IsNullOrWhiteSpace(EstacaoSequenciaSelecionada));



            DescerSequenciaCommand    = new RelayCommand(_ => OnDescerSequencia(),    _ => PoligonalSelecionada != null && !string.IsNullOrWhiteSpace(EstacaoSequenciaSelecionada));

            

            MudarFerramentaCadCommand = new RelayCommand<string>(modoStr =>

            {

                if (Enum.TryParse<CadToolMode>(modoStr, out var modo))

                {

                    ModoFerramentaAtiva = modo;

                }

            });



            ProcessarCommand   = new AsyncRelayCommand(() => ProcessarAsync(), PodeProcessar);



            ExportarTxtCommand = new RelayCommand(_ => OnExportarTxt(), _ => (_resultadoAtual?.TodosOsPontos.Count ?? 0) > 0 && EstadoAtualMotor == EstadoMotor.Compensado);

            ExportarDxfCommand = new RelayCommand(_ => OnExportarDxf(), _ => (_resultadoAtual?.TodosOsPontos.Count ?? 0) > 0 && EstadoAtualMotor == EstadoMotor.Compensado);

            MudarModuloCommand = new RelayCommand<WorkspaceModulo>(MudarModulo);

            // Mesma regra do processamento: só há MDT de poligonal compensada.
            RecalcularMalhaCommand = new AsyncRelayCommand(async () =>
            {
                if (_resultadoAtual != null && _resultadoAtual.TodosOsPontos.Count > 0 && EstadoAtualMotor == EstadoMotor.Compensado)
                {
                    await RenderizarTinDeResultadoAsync(_resultadoAtual);
                }
            }, () => (_resultadoAtual?.TodosOsPontos.Count ?? 0) > 0 && !IsTopologyRebuilding && EstadoAtualMotor == EstadoMotor.Compensado);



            ExportarRelatorioQaCommand = new RelayCommand(_ => OnExportarRelatorioQa(), _ => RelatorioQaAtual != null);
            CalcularSecundariaCommand = new AsyncRelayCommand<PoligonalDetectadaItemViewModel?>(CalcularSecundariaAsync);
            RegistrarAceiteSecundariaCommand = new AsyncRelayCommand<PoligonalDetectadaItemViewModel?>(RegistrarAceiteSecundariaAsync);
            ExportarRelatorioSecundariaCommand = new CommunityToolkit.Mvvm.Input.RelayCommand<PoligonalDetectadaItemViewModel?>(ExportarRelatorioSecundaria);



            ZoomExtentsCommand = new RelayCommand(_ => ZoomExtents());

            ExecutarVerificacaoLinhaBaseCommand = new AsyncRelayCommand(ExecutarVerificacaoLinhaBaseAsync);



            AplicarPresetModulo(WorkspaceModulo.Planimetria);



            var principal = new SequenciaPoligonalViewModel { Nome = "Poligonal Principal", EhPrincipal = true };



            principal.PropertyChanged += (_, _) => ((AsyncRelayCommand)ProcessarCommand).NotifyCanExecuteChanged();



            Poligonais.Add(principal);



            PoligonalSelecionada = principal;



            VisadasView = CollectionViewSource.GetDefaultView(Visadas);
            BindingOperations.EnableCollectionSynchronization(Visadas, _visadasLock);

            if (VisadasView.GroupDescriptions != null)

            {

                VisadasView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(LeituraViewModel.IdentificadorSessao)));

            }

        }



        private void RunOnUiThread(Action action, System.Windows.Threading.DispatcherPriority priority = System.Windows.Threading.DispatcherPriority.Normal)

        {

            if (_dispatcher == null || _dispatcher.HasShutdownStarted || _dispatcher.HasShutdownFinished || !_dispatcher.Thread.IsAlive)

            {

                action();

                return;

            }



            if (_dispatcher.CheckAccess())

            {

                action();

            }

            else

            {

                _dispatcher.BeginInvoke(action, priority);

            }

        }



        private async Task RunOnUiThreadAsync(Action action, System.Windows.Threading.DispatcherPriority priority = System.Windows.Threading.DispatcherPriority.Normal)

        {

            if (_dispatcher == null || _dispatcher.HasShutdownStarted || _dispatcher.HasShutdownFinished || !_dispatcher.Thread.IsAlive)

            {

                action();

                return;

            }



            if (_dispatcher.CheckAccess())

            {

                action();

            }

            else

            {

                await _dispatcher.InvokeAsync(action, priority);

            }

        }







        // === ETAPA 1 - Importação ===



        private async Task ImportarCadernetaAsync()



        {



            var fileName = _dialogService.SelecionarArquivoAbertura(



                "Arquivos Topográficos (*.txt;*.csv;*.fbk;*.xml)|*.txt;*.csv;*.fbk;*.xml|Todos (*.*)|*.*",



                "Selecione a Caderneta de Campo");



            if (string.IsNullOrEmpty(fileName)) return;



            try



            {



                var extension = System.IO.Path.GetExtension(fileName).ToLowerInvariant();

                if (extension == ".fbk") FormatoArquivoIndex = 1;

                else if (extension == ".xml" || extension == ".landxml") FormatoArquivoIndex = 2;

                else FormatoArquivoIndex = 0;



                var formato = FormatoArquivoIndex switch { 1 => FormatoArquivoEntrada.Fbk, 2 => FormatoArquivoEntrada.LandXml, _ => FormatoArquivoEntrada.CsvPadrao };



                var linhas  = await Task.Run(() => _fileService.LerLinhas(fileName));



                var config = _dialogService.ConfigurarImportacao(fileName, linhas, formato);
                if (config == null)
                {
                    // O usuário cancelou ou fechou a janela de importação inteligente
                    return;
                }

                var result  = await Task.Run(() => _leitorFactory.ProcessarArquivoComResultado(formato, linhas, config));



                _estacoesEmMemoria = _organizador.UnificarEstacoes(result.Estacoes);
                AtualizarRedeDetectada(result.Estacoes); // ocupações cruas, uma por STN
                _ultimasSentinelasDescartadas = result.SentinelasDescartadas;



                InvalidarResultado();



                AtualizarListaEstacoes();



                SugerirSequenciaPoligonalPorVante();



                ResultadosCaderneta.Clear();



                Visadas.Clear();







                var leituras = new List<LeituraViewModel>();



                foreach (var est in _estacoesEmMemoria)



                {



                    foreach (var l in est.Leituras)



                    {



                        leituras.Add(new LeituraViewModel(l) { AlturaInstrumento = est.AlturaInstrumento, NumeroSessao = est.NumeroSessao });



                    }



                }



                Visadas.AddRange(leituras);







                var pontos = _estacoesEmMemoria



                    .SelectMany(e => e.Leituras



                        .Select(l => new PontoCoordenada { Nome = l.PontoVisado ?? string.Empty }))



                    .ToList();



                if (result.PontosImportados != null && result.PontosImportados.Count > 0)

                {

                    ResultadosCaderneta.AddRange(result.PontosImportados);

                }

                else

                {

                    ResultadosCaderneta.AddRange(pontos);

                }



                if (_estacoesEmMemoria.Count > 0 && Poligonais.Count > 0)



                {



                    var pe = _estacoesEmMemoria.FirstOrDefault(e => RedeDetectada?.Principal != null
                                 && string.Equals(e.Nome, RedeDetectada.Principal.Partida, StringComparison.OrdinalIgnoreCase) && e.Leituras.Count > 0)
                             ?? _estacoesEmMemoria[0];



                    if (pe.CoordenadaConhecida != null)



                    {



                        Poligonais[0].PartidaX = pe.CoordenadaConhecida.X.ToString("F3", System.Globalization.CultureInfo.InvariantCulture);



                        Poligonais[0].PartidaY = pe.CoordenadaConhecida.Y.ToString("F3", System.Globalization.CultureInfo.InvariantCulture);



                        Poligonais[0].PartidaZ = pe.CoordenadaConhecida.Z.ToString("F3", System.Globalization.CultureInfo.InvariantCulture);



                    }



                    _pontosConhecidosGlobais = new Dictionary<string, PontoCoordenada>(result.PontosConhecidosGlobais, StringComparer.OrdinalIgnoreCase);

                    // Auto-preenchimento da Ré e Azimute a partir da leitura de Ré (BS) ou de pontos de apoio conhecidos
                    var leituraRe = pe.Leituras
                        .FirstOrDefault(l => string.Equals(l.Purpose, "re", StringComparison.OrdinalIgnoreCase));

                    PontoCoordenada? pontoRe = null;
                    string? nomeReIdentificado = null;

                    if (leituraRe != null && !string.IsNullOrWhiteSpace(leituraRe.PontoVisado))
                    {
                        nomeReIdentificado = leituraRe.PontoVisado;
                        _pontosConhecidosGlobais.TryGetValue(nomeReIdentificado, out pontoRe);
                    }

                    // Se não há visada polar explícita de ré, mas existe outro ponto conhecido no arquivo (ex: COORD;REF;...)
                    if (pontoRe == null && _pontosConhecidosGlobais.Count > 1)
                    {
                        var outroPonto = _pontosConhecidosGlobais.Values
                            .FirstOrDefault(p => !string.Equals(p.Nome, pe.Nome, StringComparison.OrdinalIgnoreCase));
                        if (outroPonto != null)
                        {
                            pontoRe = outroPonto;
                            nomeReIdentificado = outroPonto.Nome;
                        }
                    }

                    // Nova caderneta: a orientação da importação anterior não vale para esta (D8).
                    Poligonais[0].LimparOrientacao();
                    _decisoesExclusao.Clear(); // decisões D9 valem só para a caderneta em que foram tomadas

                    if (!string.IsNullOrWhiteSpace(nomeReIdentificado))
                    {
                        Poligonais[0].NomeRe = nomeReIdentificado;
                    }

                    var azimuteDaCaderneta = AzimuteConhecido.Resolver(result.AzimutesConhecidos, pe.Nome, nomeReIdentificado)
                        ?? (string.IsNullOrWhiteSpace(nomeReIdentificado)
                            ? result.AzimutesConhecidos.FirstOrDefault(a => string.Equals(a.De, pe.Nome, StringComparison.OrdinalIgnoreCase))
                            : null);

                    if (pontoRe != null)
                    {
                        Poligonais[0].UsarCoordenadaRe = true;
                        Poligonais[0].ReX = pontoRe.X.ToString("F3", System.Globalization.CultureInfo.InvariantCulture);
                        Poligonais[0].ReY = pontoRe.Y.ToString("F3", System.Globalization.CultureInfo.InvariantCulture);
                        Poligonais[0].ReZ = pontoRe.Z.ToString("F3", System.Globalization.CultureInfo.InvariantCulture);

                        if (pe.CoordenadaConhecida != null)
                        {
                            var az = TopoGente.Core.Utilities.GeometriaTopograficaHelper.CalcularAzimutePorCoordenadas(
                                pe.CoordenadaConhecida.X, pe.CoordenadaConhecida.Y, pontoRe.X, pontoRe.Y);
                            var azCompacto = TopoGente.Core.Utilities.ConversorAngulos.ParaFormatoCompacto(az);
                            Poligonais[0].Azimute = azCompacto.ToString("F4", System.Globalization.CultureInfo.InvariantCulture);

                            // A3/D11: a coordenada da ré prevalece; o AZ da caderneta só é conferido contra ela.
                            if (azimuteDaCaderneta != null)
                            {
                                string? divergencia = ConferenciaOrientacao.CompararAzimuteComCoordenadas(
                                    azimuteDaCaderneta,
                                    pe.CoordenadaConhecida.X, pe.CoordenadaConhecida.Y, pontoRe.X, pontoRe.Y,
                                    ToleranciasAtuais.CalcularToleranciaAngularSegundos(1));
                                if (divergencia != null)
                                {
                                    _messageService.MostrarAviso(divergencia, "Orientação da partida");
                                }
                            }
                        }
                    }
                    else if (azimuteDaCaderneta != null)
                    {
                        // Ré sem coordenada, mas a caderneta declara o azimute da direção partida → ré (comando AZ do FBK).
                        Poligonais[0].NomeRe = azimuteDaCaderneta.Para;
                        var azCompacto = TopoGente.Core.Utilities.ConversorAngulos.ParaFormatoCompacto(azimuteDaCaderneta.AzimuteGraus);
                        // F6 no formato GGG.MMSSss preserva o centésimo de segundo declarado na caderneta.
                        Poligonais[0].DefinirAzimuteDaCaderneta(
                            azCompacto.ToString("F6", System.Globalization.CultureInfo.InvariantCulture),
                            azimuteDaCaderneta.LinhaArquivo);
                    }
                    else
                    {
                        // D8: sem AZ e sem coordenada da ré, a orientação fica em branco e o cálculo, bloqueado.
                        // A leitura do limbo na ré é só a leitura do círculo horizontal (aqui, em geral, ~0°) e
                        // nunca é tomada como azimute: foi isso que girou cadernetadecampo.FBK em ~15°25'.
                        string re = string.IsNullOrWhiteSpace(nomeReIdentificado) ? string.Empty : $" '{nomeReIdentificado}'";
                        _messageService.MostrarAviso(
                            $"A caderneta não informa a orientação da partida: não há comando AZ nem coordenada da ré{re}.\n\n" +
                            "Antes de calcular, informe o azimute de partida (GGG.MMSS) ou as coordenadas da ré. " +
                            "Para trabalhar em sistema local, digite o azimute 0 explicitamente.",
                            "Orientação da partida");
                    }



                    if (ModoCalculo == ModoCalculoPoligonal.VerificacaoLinhaBase)

                    {

                        SugerirLinhaBasePreliminar();

                    }



                    // Geração preliminar de esboço bruto logo após importação

                    try

                    {

                        var seqs = Poligonais.Select(p => p.ToEntity()).ToList();

                        var esboco = _processador.GerarEsbocoBruto(seqs, _estacoesEmMemoria);

                        var todosPontosEsboco = esboco.TodosOsPontos.ToList();
                        _pontosAtivosCanvas = todosPontosEsboco;

                        if (todosPontosEsboco.Count > 0)

                        {

                            _originX = todosPontosEsboco.Min(p => p.X);

                            _originY = todosPontosEsboco.Min(p => p.Y);

                        }



                        if (esboco.PoligonalBruta?.Count >= 2)

                        {

                            var draft = new StreamGeometry();

                            using (var ctx = draft.Open())

                            {

                                var pts = esboco.PoligonalBruta;

                                bool coincidentes = pts.Count >= 3 &&

                                    Math.Abs(pts[0].X - pts[^1].X) < 1e-3 &&

                                    Math.Abs(pts[0].Y - pts[^1].Y) < 1e-3;

                                bool isClosed = pts.Count >= 3 && (coincidentes || esboco.PoligonalFechada || esboco.TipoCenario == TipoCenarioPoligonal.Fechada);

                                int count = (coincidentes && isClosed) ? pts.Count - 1 : pts.Count;

                                ctx.BeginFigure(new System.Windows.Point(pts[0].X - _originX, pts[0].Y - _originY), false, isClosed);

                                for (int i = 1; i < count; i++)

                                    ctx.LineTo(new System.Windows.Point(pts[i].X - _originX, pts[i].Y - _originY), true, false);

                            }

                            draft.Freeze();

                            StaticDraftGeometry = draft;



                            if (todosPontosEsboco.Count > 0)

                            {

                                var ptsGeom = new StreamGeometry();

                                using (var ctx = ptsGeom.Open())

                                {

                                    foreach (var p in todosPontosEsboco)

                                    {

                                        double px = p.X - _originX;

                                        double py = p.Y - _originY;

                                        ctx.BeginFigure(new System.Windows.Point(px - 0.75, py), false, false);

                                        ctx.LineTo(new System.Windows.Point(px + 0.75, py), true, false);

                                        ctx.BeginFigure(new System.Windows.Point(px, py - 0.75), false, false);

                                        ctx.LineTo(new System.Windows.Point(px, py + 0.75), true, false);

                                    }

                                }

                                ptsGeom.Freeze();

                                StaticPointsGeometry = ptsGeom;

                                SpatialIndex = new KdTree2D([.. todosPontosEsboco.Select((p, i) => new KdNode(p.X, p.Y, i))]);

                            }



                            ZoomExtents(todosPontosEsboco);

                        }

                    }

                    catch { }



                }



                NomeArquivoAtual = System.IO.Path.GetFileName(fileName);



                ProjetoModificado = true;



            }



            catch (Exception ex) { _messageService.MostrarErro($"Erro ao ler arquivo:\n\n{ex.Message}", "Erro de Leitura"); }



        }







        private void AtualizarListaEstacoes()



        {



            EstacoesDisponiveis.Clear();



            foreach (var n in _estacoesEmMemoria.Select(e => e.Nome).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct())



                EstacoesDisponiveis.Add(n!);



        }







        private void SugerirSequenciaPoligonalPorVante()



        {



            if (_estacoesEmMemoria.Count == 0 || Poligonais.Count == 0) return;
            // T5: a sequência da PP vem do detector topológico (não depende do descritor "V" da visada).
            if (RedeDetectada?.Principal is { } pp && pp.Estacoes.Count > 1)
            {
                Poligonais[0].Estacoes.Clear();
                foreach (var n in pp.Estacoes) Poligonais[0].Estacoes.Add(n);
                return;
            }



            var nomes     = _estacoesEmMemoria.Select(e => e.Nome).ToHashSet(StringComparer.OrdinalIgnoreCase);



            var seq       = new List<string>();



            var visitadas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);



            string? cur   = _estacoesEmMemoria[0].Nome;



            while (!string.IsNullOrWhiteSpace(cur) && visitadas.Add(cur))



            {



                seq.Add(cur);



                var est    = _estacoesEmMemoria.FirstOrDefault(e => string.Equals(e.Nome, cur, StringComparison.OrdinalIgnoreCase));



                var vante  = est?.Leituras.FirstOrDefault(l => string.Equals((l.Purpose ?? "").Trim(), "vante", StringComparison.OrdinalIgnoreCase));



                if (vante == null || string.IsNullOrWhiteSpace(vante.PontoVisado)) break;



                var prox = vante.PontoVisado.Trim();



                if (visitadas.Contains(prox) || !nomes.Contains(prox)) { seq.Add(prox); break; }



                cur = prox;



            }



            if (seq.Count > 1) { Poligonais[0].Estacoes.Clear(); foreach (var n in seq) Poligonais[0].Estacoes.Add(n); }



        }







        // === ETAPA 2 - Poligonais ===



        private void OnAdicionarPoligonal()



        {



            var sec = new SequenciaPoligonalViewModel { Nome = $"Ramal Secundario {Poligonais.Count}" };



            sec.PropertyChanged += (_, _) => ((AsyncRelayCommand)ProcessarCommand).NotifyCanExecuteChanged();



            Poligonais.Add(sec); PoligonalSelecionada = sec;



        }



        private void OnRemoverPoligonal()



        {



            if (PoligonalSelecionada?.EhPrincipal == false) { Poligonais.Remove(PoligonalSelecionada); PoligonalSelecionada = Poligonais.FirstOrDefault(); InvalidarResultado(); }



        }



        private void OnAdicionarSequencia()



        {



            if (PoligonalSelecionada != null && !string.IsNullOrWhiteSpace(EstacaoDisponivelSelecionada))



            { PoligonalSelecionada.Estacoes.Add(EstacaoDisponivelSelecionada!); InvalidarResultado(); }



        }



        private void OnRemoverSequencia()



        {



            if (PoligonalSelecionada != null && !string.IsNullOrWhiteSpace(EstacaoSequenciaSelecionada))



            { PoligonalSelecionada.Estacoes.Remove(EstacaoSequenciaSelecionada!); InvalidarResultado(); }



        }



        private void OnSubirSequencia()



        {



            if (PoligonalSelecionada == null || string.IsNullOrWhiteSpace(EstacaoSequenciaSelecionada)) return;



            var i = PoligonalSelecionada.Estacoes.IndexOf(EstacaoSequenciaSelecionada!); if (i > 0) PoligonalSelecionada.Estacoes.Move(i, i - 1);



        }



        private void OnDescerSequencia()



        {



            if (PoligonalSelecionada == null || string.IsNullOrWhiteSpace(EstacaoSequenciaSelecionada)) return;



            var i = PoligonalSelecionada.Estacoes.IndexOf(EstacaoSequenciaSelecionada!);



            if (i >= 0 && i < PoligonalSelecionada.Estacoes.Count - 1) PoligonalSelecionada.Estacoes.Move(i, i + 1);



        }







        // === ETAPA 3 - Processamento e Tolerâncias ===



private bool PodeProcessar() => 



    _estacoesEmMemoria.Count > 0 && 



    Poligonais.Count > 0 && 



    Poligonais.All(p => p.Estacoes.Count > 0) && 
    Poligonais.All(p => p.OrientacaoInformada) && 



    EstadoAtualMotor != EstadoMotor.Calculando;







private async Task ProcessarAsync(bool perguntarExclusoes = true)



{



    if (!PodeProcessar()) return;







    // Transição Reativa I: Bloqueia interface e acende StatusBar em Amarelo/Laranja



    EstadoAtualMotor = EstadoMotor.Calculando;



    AvisosDiagnostico.Clear(); // Apaga o laudo anterior preventivamente







    try



    {



        // 1. Extração Passiva das Entidades Logicas do Core 



        var sequencias = Poligonais.Select(p => p.ToEntity()).ToList();

        foreach (var s in sequencias)

        {

            if (s.Metadados != null) { 

                s.Metadados.Tolerancias = ToleranciasAtuais;
                s.Metadados.PerfilInstrumento = PerfilInstrumento.PerfilInformado;
                s.Metadados.DecisoesExclusao = _decisoesExclusao.ToList();
                s.Metadados.LancesForaDoCalculo = LancesDetectadosForaDoCalculo(
                    sequencias.Where(x => x.Metadados != null).Select(x => (IReadOnlyList<string>)x.Metadados!.SequenciaEstacoesSelecionadas));
                s.Metadados.SentinelasDescartadas = _ultimasSentinelasDescartadas;
            }

                }



        var ptosConhecidos = new Dictionary<string, PontoCoordenada>(_pontosConhecidosGlobais, StringComparer.OrdinalIgnoreCase);

        foreach (var e in _estacoesEmMemoria.Where(e => e.CoordenadaConhecida != null))

        {

            ptosConhecidos[e.Nome] = e.CoordenadaConhecida!;

        }







        var principal = sequencias.FirstOrDefault(p => p.EhPrincipal);

        if (ModoCalculo == ModoCalculoPoligonal.VerificacaoLinhaBase && principal?.Metadados != null)

        {

            principal.Metadados.TipoCenario = TipoCenarioPoligonal.VerificacaoLinhaBase;

            if (!string.IsNullOrWhiteSpace(PontoChegadaLinhaBase))

            {

                principal.Metadados.NomeChegada = PontoChegadaLinhaBase;

                if (ptosConhecidos.TryGetValue(PontoChegadaLinhaBase, out var ptChegada))

                {

                    principal.Metadados.ChegadaX = ptChegada.X;

                    principal.Metadados.ChegadaY = ptChegada.Y;

                    principal.Metadados.ChegadaZ = ptChegada.Z;

                }

            }

        }



        



        // 2. Processamento Geodésico em Thread Pool Secundária (Desafoga a Thread STA)



        ResultadoLevantamento Calcular()
        {
            if (principal != null)
            {
                _classificadorGrafo.ClassificarArestasGrafo(_estacoesEmMemoria, principal.Metadados);
            }
            return _processador.Processar(sequencias, _estacoesEmMemoria, ptosConhecidos);
        }
        var resultado = await Task.Run(Calcular);

        // D9: exclusões de medições redundantes entram pré-aplicadas; o usuário confirma ou reverte cada uma.
        if (perguntarExclusoes && resultado.PossuiExclusaoPendente && PerguntarExclusoesPendentes(resultado))
        {
            foreach (var s in sequencias.Where(s => s.Metadados != null))
            {
                s.Metadados!.DecisoesExclusao = _decisoesExclusao.ToList();
            }
            resultado = await Task.Run(Calcular);
        }

        // T6: registra a versão da PP; se as coordenadas compensadas mudaram, as PS calculadas antes ficam invalidadas.
        if (!string.IsNullOrWhiteSpace(resultado.VersaoPrincipal))
        {
            var invalidadas = _calculoRede.RegistrarCalculoPrincipal(resultado.VersaoPrincipal!, resultado.AprovadoNorma);
            // T10: as PS pedidas são recalculadas sobre a PP em vigor; os pontos delas entram no resultado.
            var secundarias = ProcessarSecundarias(resultado);
            resultado.PrecisaoRede = CalcularPrecisaoRede(resultado);
            resultado.PrecisaoIrradiacoes = CalcularPrecisaoIrradiacoes(resultado);
            AtualizarSituacaoPoligonaisDetectadas();
            var recalculadas = invalidadas.Where(n => _secundariasCalculadas.ContainsKey(n)).ToList();
            var perdidas = invalidadas.Where(n => !_secundariasCalculadas.ContainsKey(n)).ToList();
            var avisosSecundarias = new List<string>();
            if (recalculadas.Count > 0)
                avisosSecundarias.Add($"A poligonal principal mudou: {string.Join(", ", recalculadas)} foram recalculadas sobre a nova PP.");
            if (perdidas.Count > 0)
                avisosSecundarias.Add($"A poligonal principal mudou: {string.Join(", ", perdidas)} e as irradiações delas foram invalidadas. Calcule-as de novo.");
            if (secundarias?.AceitesDescartados.Count > 0)
                avisosSecundarias.Add($"O aceite do responsável técnico de {string.Join(", ", secundarias.AceitesDescartados)} foi descartado: a poligonal principal ou o resultado da secundária mudou. Registre o aceite de novo.");
            if (secundarias != null) avisosSecundarias.AddRange(secundarias.Avisos);
            if (avisosSecundarias.Count > 0)
                _messageService.MostrarAviso(string.Join("\n", avisosSecundarias), "Secundárias invalidadas");
        }







        // 3. Geração do Relat3rio de Auditoria da NBR 13.133 (QA checks)



        // Nomes repetidos pelo limite atual do projeto: numeração "(2)" no desenho e resumo do painel.
        AtualizarClassificacaoNomesRepetidos(resultado);

        var relatorio = _qaCheckService.GerarRelatorioQaChecks(_estacoesEmMemoria, resultado, ptosConhecidos, ToleranciasAtuais);







        // 4. Armazenamento do Estado de Cálculo e Atualização das Propriedades Reativas



        _resultadoAtual = resultado;

        LaudoLinhaBase = ModoCalculo == ModoCalculoPoligonal.VerificacaoLinhaBase ? resultado.LaudoLinhaBase : null;

        OnPropertyChanged(nameof(TotalPontos));































        RelatorioQaAtual = relatorio;







        // 5. Preenche as Coleções Tabulares de Apresentação O(N) de forma rápida



        EstacoesCaminhamento.Clear();

        var seqEstacoes = principal?.Metadados?.SequenciaEstacoesSelecionadas ?? [];

        if (seqEstacoes.Count > 0)

        {

            var usadasPorNome = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < seqEstacoes.Count; i++)

            {

                string nomeOrigem = seqEstacoes[i].Trim();

                usadasPorNome.TryGetValue(nomeOrigem, out int usadas);



                var estacaoOrigem = _estacoesEmMemoria

                    .Where(e => string.Equals(e.Nome, nomeOrigem, StringComparison.OrdinalIgnoreCase))

                    .Skip(usadas)

                    .FirstOrDefault();

                usadasPorNome[nomeOrigem] = usadas + 1;



                string nomeRe;

                string nomeVante;

                double hzVante = 0;

                double distVante = 0;



                if (i == 0)

                {

                    nomeRe = principal?.Metadados?.NomeRe ?? "";

                    if (string.IsNullOrEmpty(nomeRe))

                    {

                        var lRe = estacaoOrigem?.Leituras.FirstOrDefault(l => string.Equals(l.Purpose, "re", StringComparison.OrdinalIgnoreCase));

                        nomeRe = lRe?.PontoVisado ?? "Ré";

                    }

                    nomeVante = (seqEstacoes.Count > 1) ? seqEstacoes[1] : "";

                }

                else if (i < seqEstacoes.Count - 1)

                {

                    nomeRe = seqEstacoes[i - 1];

                    nomeVante = seqEstacoes[i + 1];

                }

                else

                {

                    nomeRe = (i > 0) ? seqEstacoes[i - 1] : "Ré";

                    var lFecho = estacaoOrigem?.Leituras.FirstOrDefault(l => 

                        !string.Equals(l.PontoVisado, nomeRe, StringComparison.OrdinalIgnoreCase) && 

                        (string.Equals(l.Purpose, "vante", StringComparison.OrdinalIgnoreCase) || string.Equals(l.PontoVisado, principal?.Metadados?.NomeRe, StringComparison.OrdinalIgnoreCase)));

                    nomeVante = lFecho?.PontoVisado ?? (principal?.Metadados?.NomeRe ?? seqEstacoes[0]);

                }



                var visadaVante = estacaoOrigem?.Leituras.FirstOrDefault(l =>

                    string.Equals(l.PontoVisado, nomeVante, StringComparison.OrdinalIgnoreCase));



                if (visadaVante != null)

                {

                    hzVante = visadaVante.AnguloHorizontal;

                    distVante = visadaVante.DistanciaInclinada;

                }



                EstacoesCaminhamento.Add(new EstacaoCaminhamentoItemViewModel

                {

                    NomeEstacao = nomeOrigem,

                    NomeRe = nomeRe,

                    AnguloHorizontalVante = hzVante,

                    NomeVante = nomeVante,

                    DistanciaVante = distVante

                });

            }

        }







        // 6. Atualização síncrona de tabelas de visualização na Thread Gráfica STA



        await RunOnUiThreadAsync(() =>



        {



            ResultadosCaderneta.Clear();



            Visadas.Clear();



            var leituras = new List<LeituraViewModel>();



            foreach (var est in _estacoesEmMemoria)



            {



                foreach (var l in est.Leituras)



                {



                    leituras.Add(new LeituraViewModel(l) { AlturaInstrumento = est.AlturaInstrumento, NumeroSessao = est.NumeroSessao });



                }



            }



            Visadas.AddRange(leituras);



            var todosPontosProc = resultado.TodosOsPontos;
            _pontosAtivosCanvas = todosPontosProc;

            if (todosPontosProc.Count > 0)

            {

                _originX = todosPontosProc.Min(p => p.X);

                _originY = todosPontosProc.Min(p => p.Y);

            }



            // Esboço bruto da poligonal (StaticDraftGeometry)

            if (resultado.PoligonalBruta?.Count >= 2)

            {

                var draft = new StreamGeometry();

                using (var ctx = draft.Open())

                {

                    var pts = resultado.PoligonalBruta;

                    bool coincidentes = pts.Count >= 3 &&

                        Math.Abs(pts[0].X - pts[^1].X) < 1e-3 &&

                        Math.Abs(pts[0].Y - pts[^1].Y) < 1e-3;

                    bool isClosed = pts.Count >= 3 && (coincidentes || resultado.PoligonalFechada || resultado.TipoCenario == TipoCenarioPoligonal.Fechada);

                    int count = (coincidentes && isClosed) ? pts.Count - 1 : pts.Count;

                    ctx.BeginFigure(new System.Windows.Point(pts[0].X - _originX, pts[0].Y - _originY), false, isClosed);

                    for (int i = 1; i < count; i++)

                        ctx.LineTo(new System.Windows.Point(pts[i].X - _originX, pts[i].Y - _originY), true, false);

                }

                draft.Freeze();

                StaticDraftGeometry = draft;

            }

            else

            {

                StaticDraftGeometry = Geometry.Empty;

            }



            // Poligonal Compensada Oficial (StaticPoligonalCompensadaGeometry)

            if (resultado.Poligonal?.Count >= 2)

            {

                var compGeom = new StreamGeometry();

                using (var ctx = compGeom.Open())

                {

                    var pts = resultado.Poligonal;

                    bool coincidentes = pts.Count >= 3 &&

                        Math.Abs(pts[0].X - pts[^1].X) < 1e-3 &&

                        Math.Abs(pts[0].Y - pts[^1].Y) < 1e-3;

                    bool isClosed = pts.Count >= 3 && (coincidentes || resultado.PoligonalFechada || resultado.TipoCenario == TipoCenarioPoligonal.Fechada);

                    int count = (coincidentes && isClosed) ? pts.Count - 1 : pts.Count;

                    ctx.BeginFigure(new System.Windows.Point(pts[0].X - _originX, pts[0].Y - _originY), false, isClosed);

                    for (int i = 1; i < count; i++)

                        ctx.LineTo(new System.Windows.Point(pts[i].X - _originX, pts[i].Y - _originY), true, false);

                }

                compGeom.Freeze();

                StaticPoligonalCompensadaGeometry = compGeom;

            }

            else

            {

                StaticPoligonalCompensadaGeometry = Geometry.Empty;

            }
            var secundariasDesenho = SecundariasDeApoioParaDesenho();
            if (secundariasDesenho.Count > 0)
            {
                var secGeom = new StreamGeometry();
                using (var ctx = secGeom.Open())
                {
                    foreach (var ps in secundariasDesenho)
                    {
                        ctx.BeginFigure(new System.Windows.Point(ps[0].X - _originX, ps[0].Y - _originY), false, false);
                        for (int i = 1; i < ps.Count; i++)
                            ctx.LineTo(new System.Windows.Point(ps[i].X - _originX, ps[i].Y - _originY), true, false);
                    }
                }
                secGeom.Freeze();
                StaticPoligonaisSecundariasGeometry = secGeom;
            }
            else
            {
                StaticPoligonaisSecundariasGeometry = Geometry.Empty;
            }



            // Pontos Calculados (StaticPointsGeometry) - renderização visual imediata

            if (todosPontosProc.Any())

            {

                var ptsGeom = new StreamGeometry();

                using (var ctx = ptsGeom.Open())

                {

                    foreach (var p in todosPontosProc)

                    {

                        double px = p.X - _originX;

                        double py = p.Y - _originY;

                        // Micro-cruz de 1.5m (amplitude ±0.75m) centrada no vértice para renderização nítida

                        ctx.BeginFigure(new System.Windows.Point(px - 0.75, py), false, false);

                        ctx.LineTo(new System.Windows.Point(px + 0.75, py), true, false);

                        ctx.BeginFigure(new System.Windows.Point(px, py - 0.75), false, false);

                        ctx.LineTo(new System.Windows.Point(px, py + 0.75), true, false);

                    }

                }

                ptsGeom.Freeze();

                StaticPointsGeometry = ptsGeom;

            }



            // Vetor de Erro de Fechamento (StaticErrorVectorGeometry) se houver erro

            if (resultado.PoligonalBruta?.Count >= 2 && resultado.Poligonal?.Count >= 2)

            {

                var ultBruto = resultado.PoligonalBruta[^1];

                var ultComp = resultado.Poligonal[^1];

                var erroGeom = new StreamGeometry();

                using (var ctx = erroGeom.Open())

                {

                    ctx.BeginFigure(new System.Windows.Point(ultBruto.X - _originX, ultBruto.Y - _originY), false, false);

                    ctx.LineTo(new System.Windows.Point(ultComp.X - _originX, ultComp.Y - _originY), true, false);

                }

                erroGeom.Freeze();

                StaticErrorVectorGeometry = erroGeom;

            }



            // Inicialização imediata do índice espacial KdTree2D para snapping imediato no CAD

            if (todosPontosProc.Any())

            {

                SpatialIndex = new KdTree2D([.. todosPontosProc.Select((p, i) => new KdNode(p.X, p.Y, i))]);

            }



            ResultadosCaderneta.AddRange(todosPontosProc);



            // Ajuste automático do enquadramento (Zoom Extents)

            ZoomExtents(todosPontosProc);



        });







        // =========================================================================



        // 7. MAQUINA DE DECISAO DE COMPENSACAO (Tolerâncias da NBR 13.133)



        // =========================================================================



        if (!resultado.AprovadoNorma && resultado.PossuiExclusaoPendente &&
            resultado.Memorial?.Ajustamento is { AngularAprovado: true, LinearAprovado: true })
        {
            // D9: os fechamentos passam, mas há exclusão de medição sem decisão do usuário.
            EstadoAtualMotor = EstadoMotor.PendenteConfirmacao;
            foreach (var alerta in resultado.Alertas ?? [])
            {
                AvisosDiagnostico.Add(alerta);
            }
            _messageService.MostrarAviso(
                "PENDENTE DE CONFIRMAÇÃO\n\nOs fechamentos estão dentro da tolerância, mas há medições excluídas por discordarem " +
                "das demais que ainda não foram confirmadas. A poligonal só é aprovada depois da sua decisão: calcule de novo e " +
                "responda a cada exclusão.",
                "Exclusão pendente");
        }
        else if (!resultado.AprovadoNorma)
        {
            // Transição Reativa II (Reprovado): Acende StatusBar em Vermelho Crítico



            EstadoAtualMotor = EstadoMotor.ReprovadoNorma;







            if (resultado.Alertas != null)



            {



                foreach (var alerta in resultado.Alertas)



                {



                    AvisosDiagnostico.Add(alerta);



                }



            }







            _messageService.MostrarAviso(



                $"LEVANTAMENTO REPROVADO (NBR 13.133):\n\n{string.Join("\n", resultado.Alertas ?? [])}\n\n" +



                (resultado.Memorial?.Ajustamento is { AngularAprovado: true, LinearAprovado: true, AltimetricoAprovado: false }
                    ? "A planimetria foi compensada; as cotas são brutas e impróprias para uso cartográfico legal."
                    : "As coordenadas calculadas são brutas e impróprias para uso cartográfico legal."),



                "Falha de Tolerância"



            );



        }



        else



        {



            // Transição Reativa III (Compensado): Acende StatusBar em Verde Esmeralda (Sucesso)



            EstadoAtualMotor = EstadoMotor.Compensado;



            



            // Dispara regeneração assíncrona do Modelo MDT e Curvas de Nível (Tinfour.NET)



            await RenderizarTinDeResultadoAsync(resultado);

            AutodetectarLinhaBase();







            if (resultado.TipoCenario == TipoCenarioPoligonal.AbertaOrientada)



            {



                _messageService.MostrarAviso("Poligonal ABERTA: deriva linear não auditada.", "Aviso");



            }



            else



            {



                var observacoes = resultado.Alertas ?? [];
                foreach (var observacao in observacoes)
                {
                    AvisosDiagnostico.Add(observacao);
                }

                // Aprovado pelos fechamentos; as observações (ex.: medições discordantes mantidas) não mudam a aprovação,
                // mas o título não pode dizer "Sucesso" sem ressalva quando há lance a reobservar.
                const string concluida = "Compensação concluída: os fechamentos estão dentro das tolerâncias.";
                _messageService.MostrarSucesso(
                    observacoes.Count == 0
                        ? concluida
                        : $"{concluida}\n\n{observacoes.Count} observação(ões) para conferir (não mudam a aprovação):\n\n" +
                          string.Join("\n\n", observacoes.Select(o => "• " + o)),
                    observacoes.Count == 0 ? "Sucesso" : "Concluído, com observações");



            }



        }



    }
    catch (PoligonalPrincipalNaoAprovadaException ex)
    {
        // T6: secundária pedida antes de a PP estar aprovada.
        EstadoAtualMotor = EstadoMotor.Bruto;
        _messageService.MostrarErro(ex.Message, "Secundária bloqueada");
    }
    catch (DadosInsuficientesException ex)
    {



        EstadoAtualMotor = EstadoMotor.Bruto;



        _messageService.MostrarErro($"A caderneta de campo tem uma inconsistência:\n\n{ex.Message}", "Caderneta inconsistente");



    }



    catch (Exception ex)



    {



        EstadoAtualMotor = EstadoMotor.Bruto;



        _messageService.MostrarErro($"Erro interno no cálculo:\n\n{ex.Message}", "Falha Física");



    }



}







// === ETAPA 4 - Projeto ===



        /// <summary>
        /// Sequências gravadas no projeto: a principal volta para o item existente (que já avisa o botão Processar)
        /// e as demais são recriadas. Projeto antigo, sem sequências, deixa a tela como está.
        /// </summary>
        private void RestaurarSequencias(List<ConfiguracaoSequenciaDto>? sequencias)
        {
            if (sequencias == null || sequencias.Count == 0) return;
            var principal = Poligonais.First(p => p.EhPrincipal);
            foreach (var extra in Poligonais.Where(p => !ReferenceEquals(p, principal)).ToList()) Poligonais.Remove(extra);
            var gravadaPrincipal = sequencias.FirstOrDefault(s => s.EhPrincipal) ?? sequencias[0];
            principal.CarregarDoProjeto(gravadaPrincipal);
            principal.EhPrincipal = true;
            foreach (var c in sequencias.Where(s => !ReferenceEquals(s, gravadaPrincipal)))
            {
                var sec = new SequenciaPoligonalViewModel();
                sec.CarregarDoProjeto(c);
                sec.EhPrincipal = false;
                sec.PropertyChanged += (_, _) => ((AsyncRelayCommand)ProcessarCommand).NotifyCanExecuteChanged();
                Poligonais.Add(sec);
            }
            PoligonalSelecionada = principal;
            ((AsyncRelayCommand)ProcessarCommand).NotifyCanExecuteChanged();
        }

        private async Task AbrirProjetoAsync()



        {



            var caminho = _dialogService.SelecionarArquivoAbertura("Projeto TopoGENTE (*.topogente)|*.topogente|Todos (*.*)|*.*", "Abrir Projeto");



            if (string.IsNullOrEmpty(caminho)) return;



            try



            {



                var projeto = await Task.Run(() => _projetoService.CarregarProjeto(caminho));



                _estacoesEmMemoria = projeto.Estacoes ?? [];
                AtualizarRedeDetectada(_estacoesEmMemoria);

                if (projeto.PreferenciasExibicao != null)
                {
                    if (Enum.TryParse<UnidadeLinearEnum>(projeto.PreferenciasExibicao.UnidadeLinear, out var uLin))
                    {
                        _unidadeLinearSelecionada = uLin;
                        OnPropertyChanged(nameof(UnidadeLinearSelecionada));
                    }
                    if (Enum.TryParse<UnidadeAngularEnum>(projeto.PreferenciasExibicao.UnidadeAngular, out var uAng))
                    {
                        _unidadeAngularSelecionada = uAng;
                        OnPropertyChanged(nameof(UnidadeAngularSelecionada));
                    }
                }

                if (projeto.Tolerancias != null)
                {
                    var tol = projeto.Tolerancias;
                    _profundidadeAtualizacaoInterna++;
                    try
                    {
                        EdicaoNormaSelecionada = tol.EdicaoNorma;
                        PresetToleranciaSelecionado = tol.Preset;
                        ToleranciaPrecisaoP = tol.PrecisaoInstrumentoP;
                        ToleranciaB = tol.CoeficienteAngularB;
                        ToleranciaK = tol.FactorK;
                        ToleranciaSigmaA = tol.SigmaA;
                        ToleranciaTermoCentragemCa = tol.TermoCentragemCa;
                        ToleranciaDenominadorLinear = tol.DenominadorPrecisaoLinear;
                        ToleranciaCLinear = tol.ErroLinearConstanteC;
                        ToleranciaDLinear = tol.CoeficienteLinearD;
                        ToleranciaC = tol.C;
                        ModoAvaliacaoLinearSelecionado = tol.ModoAvaliacaoLinear;
                        ToleranciaCheckDeltaXY = tol.ToleranciaCheckDeltaXY;
                        ToleranciaCheckDeltaZ = tol.ToleranciaCheckDeltaZ;
                        LimiteNomeRepetidoMetros = tol.LimiteNomeRepetidoEfetivoMetros;
                    }
                    finally
                    {
                        _profundidadeAtualizacaoInterna = Math.Max(0, _profundidadeAtualizacaoInterna - 1);
                    }
                }



                PerfilInstrumento.Carregar(projeto.PerfilInstrumento);
                _finalidade = projeto.Finalidade; // sem marcar o projeto como modificado
                _secundariasSolicitadas.Clear();
                foreach (var nome in projeto.SecundariasCalculadas ?? new List<string>()) _secundariasSolicitadas.Add(nome);
                _aceitesSecundarias.Clear();
                foreach (var a in projeto.AceitesSecundarias ?? new List<AceiteSecundariaDto>())
                {
                    try
                    {
                        _aceitesSecundarias.Add(new AceiteRegistrado(a.Secundaria,
                            new AceiteResponsavelTecnico(a.NomeResponsavel, a.Data, a.Justificativa), a.VersaoPrincipal, a.AssinaturaSecundaria));
                    }
                    catch (ArgumentException) { /* aceite gravado incompleto: não vale */ }
                }
                _decisoesExclusao.Clear();
                foreach (var d in projeto.DecisoesExclusao ?? new List<DecisaoExclusaoDto>())
                {
                    // Só confirmar ou manter são decisões; texto desconhecido ou chave vazia não vale (a exclusão volta a ser perguntada).
                    if (string.IsNullOrWhiteSpace(d.Chave)) continue;
                    if (!Enum.TryParse<DecisaoExclusaoEnum>(d.Decisao, ignoreCase: true, out var decisao) ||
                        decisao == DecisaoExclusaoEnum.Pendente) continue;
                    _decisoesExclusao.Add(new DecisaoExclusaoMedicao(d.Chave, decisao, d.Usuario ?? string.Empty, d.Data));
                }
                RestaurarSequencias(projeto.Sequencias);
                OnPropertyChanged(nameof(FinalidadeSelecionada));
                OnPropertyChanged(nameof(FinalidadeAviso));
                InvalidarResultado(); AtualizarListaEstacoes();



                ResultadosCaderneta.Clear();



                Visadas.Clear();







                var leituras = new List<LeituraViewModel>();



                foreach (var est in _estacoesEmMemoria)



                {



                    foreach (var l in est.Leituras)



                    {



                        leituras.Add(new LeituraViewModel(l) { AlturaInstrumento = est.AlturaInstrumento, NumeroSessao = est.NumeroSessao });



                    }



                }



                Visadas.AddRange(leituras);







                var pontos = _estacoesEmMemoria



                    .SelectMany(e => e.Leituras



                        .Select(l => new PontoCoordenada { Nome = l.PontoVisado ?? string.Empty }))



                    .ToList();



                ResultadosCaderneta.AddRange(pontos);











                NomeArquivoAtual = System.IO.Path.GetFileName(caminho); ProjetoModificado = false;



            }



            catch (Exception ex) { _messageService.MostrarErro($"Erro ao abrir: {ex.Message}", "Erro"); }



        }



        private async Task SalvarProjetoAsync()



        {



            var caminho = _dialogService.SelecionarArquivoSalvamento("Projeto TopoGENTE (*.topogente)|*.topogente|Todos (*.*)|*.*", "Salvar Projeto", NomeArquivoAtual.Replace(".topogente", ""), ".topogente");



            if (string.IsNullOrEmpty(caminho)) return;



            try



            {



                var projeto = new ProjetoTopo
                {
                    Estacoes = _estacoesEmMemoria,
                    Tolerancias = ToleranciasAtuais,
                    PerfilInstrumento = PerfilInstrumento.PerfilInformado,
                    Finalidade = FinalidadeSelecionada,
                    SecundariasCalculadas = _secundariasSolicitadas.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList(),
                    AceitesSecundarias = _aceitesSecundarias.Select(a => new AceiteSecundariaDto
                    {
                        Secundaria = a.Secundaria,
                        NomeResponsavel = a.Aceite.Nome,
                        Data = a.Aceite.Data,
                        Justificativa = a.Aceite.Justificativa,
                        VersaoPrincipal = a.VersaoPrincipal,
                        AssinaturaSecundaria = a.AssinaturaSecundaria
                    }).ToList(),
                    DecisoesExclusao = _decisoesExclusao.Select(d => new DecisaoExclusaoDto
                    {
                        Chave = d.Chave,
                        Decisao = d.Decisao.ToString(),
                        Usuario = d.Usuario,
                        Data = d.Data
                    }).ToList(),
                    Sequencias = Poligonais.Select(p => p.ParaProjeto()).ToList(),
                    PreferenciasExibicao = new PreferenciasExibicaoDTO
                    {
                        UnidadeLinear = UnidadeLinearSelecionada.ToString(),
                        UnidadeAngular = UnidadeAngularSelecionada.ToString()
                    },
                    RelatorioQA = RelatorioQaAtual
                };



                await Task.Run(() => _projetoService.SalvarProjeto(projeto, caminho));



                NomeArquivoAtual = System.IO.Path.GetFileName(caminho); ProjetoModificado = false;



                _messageService.MostrarSucesso($"Projeto salvo:\n{caminho}", "Salvo");



            }



            catch (Exception ex) { _messageService.MostrarErro($"Erro ao salvar: {ex.Message}", "Erro"); }



        }







        // === ETAPA 6-  Exportação ===



        private void OnExportarTxt()



        {



            if (_resultadoAtual == null) return;



            var caminho = _dialogService.SelecionarArquivoSalvamento("Texto (*.txt)|*.txt|Todos (*.*)|*.*", "Salvar Coordenadas", "Levantamento.txt", ".txt");



            if (string.IsNullOrEmpty(caminho)) return;



            try



            {



                string dir = System.IO.Path.GetDirectoryName(caminho) ?? "";



                string sem = System.IO.Path.GetFileNameWithoutExtension(caminho);



                string mem = System.IO.Path.Combine(dir, $"{sem}_MemoriaCalculo.txt");



                _exportarTxtService.ExportarCoordenadasGestor(_resultadoAtual, caminho);



                _exportarTxtService.ExportarMemoriaCalculo(_resultadoAtual, mem);



                _messageService.MostrarSucesso($"Exportado:\n1. {caminho}\n2. {mem}", "Exportação Concluída");



            }



            catch (Exception ex) { _messageService.MostrarErro($"Erro TXT: {ex.Message}", "Erro"); }



        }



        private void OnExportarDxf()

        {

            if (_resultadoAtual == null) return;

            var caminho = _dialogService.SelecionarArquivoSalvamento("DXF (*.dxf)|*.dxf|Todos (*.*)|*.*", "Salvar DXF", "Levantamento.dxf", ".dxf");

            if (string.IsNullOrEmpty(caminho)) return;

            try

            {

                TerrainVertex[]? tinVertices = null;

                TerrainTriangle[]? tinTriangulos = null;

                Breakline[]? breaklines = null;

                Isoline[]? curvasNivel = null;



                if (EstadoAtualMotor == EstadoMotor.Compensado)

                {

                    var (verts, tris) = _triangulator.GetCurrentMesh();

                    if (tris != null && tris.Length > 0)

                    {

                        tinVertices = verts;

                        tinTriangulos = tris;

                        breaklines = _triangulator.GetActiveBreaklines().ToArray();

                        curvasNivel = Analytics.ComputeContourMap(_stepInterval, _anchorElevation).ToArray();

                    }

                }



                var payload = new DxfExportPayload(

                    _resultadoAtual.Poligonal,

                    _resultadoAtual.Irradiacoes,

                    TinVertices: tinVertices,

                    TinTriangulos: tinTriangulos,

                    CurvasNivel: curvasNivel,

                    Breaklines: breaklines,

                    EquidistanciaCurva: _stepInterval,

                    FrequenciaCurvaMestra: _majorContourFrequency,

                    AnchorElevation: _anchorElevation,
                    PoligonaisSecundarias: SecundariasDeApoioParaDesenho()

                );

                _exportadorDxfService.SalvarDxf(payload, caminho);

                _messageService.MostrarSucesso($"DXF: {caminho}", "Exportado");

            }

            catch (Exception ex) { _messageService.MostrarErro($"Erro DXF: {ex.Message}", "Erro"); }

        }



        private void OnExportarRelatorioQa()
        {
            if (RelatorioQaAtual == null) return;
            var caminho = _dialogService.SelecionarArquivoSalvamento("Relatório da poligonal (*.txt)|*.txt|Todos (*.*)|*.*", "Exportar relatório da poligonal", "Relatorio_Poligonal.txt", ".txt");
            if (string.IsNullOrEmpty(caminho)) return;
            try
            {
                System.IO.File.WriteAllText(caminho, MontarTextoRelatorioPoligonal(), System.Text.Encoding.UTF8);
                _messageService.MostrarSucesso($"Relatório da poligonal exportado:\n{caminho}", "Relatório exportado");
            }
            catch (Exception ex)
            {
                _messageService.MostrarErro($"Erro ao exportar o relatório da poligonal: {ex.Message}", "Falha na exportação");
            }
        }

        /// <summary>
        /// Reúne os dados do relatório; todo o texto é montado por <see cref="FormatadorRelatorioPoligonal"/>
        /// (fora da UI e testável sem WPF).
        /// </summary>
        private string MontarTextoRelatorioPoligonal()
        {
            double? cotaMin = null, cotaMax = null;
            if (TotalTriangulosMdt > 0)
            {
                cotaMin = CotaMinimaTerreno;
                cotaMax = CotaMaximaTerreno;
            }
            else if (_resultadoAtual?.TodosOsPontos is { Count: > 0 } pontos)
            {
                cotaMin = pontos.Min(p => p.Z);
                cotaMax = pontos.Max(p => p.Z);
            }

            return new FormatadorRelatorioPoligonal(_formatadorMemorialPericial).Formatar(new DadosRelatorioPoligonal
            {
                Relatorio = RelatorioQaAtual!,
                NomeArquivo = NomeArquivoAtual,
                Cenario = _resultadoAtual?.TipoCenario ?? TipoCenarioPoligonal.Fechada,
                MensagensCalculo = _resultadoAtual?.AvisosNaoBloqueantes ?? Array.Empty<string>(),
                TotalPontos = TotalPontos,
                TotalTriangulosMdt = TotalTriangulosMdt,
                TotalVerticesMdt = TotalTriangulosMdt > 0 ? TotalVerticesMdt : 0,
                MedidosDuasVezesForaDoMdt = _medidosDuasVezesForaDoMdt,
                CoincidentesForaDoMdt = _coincidentesForaDoMdt,
                FalhaMdt = _falhaMdt,
                MdtEmGeracao = IsTopologyRebuilding,
                CotaMinima = cotaMin,
                CotaMaxima = cotaMax,
                UnidadeLinear = UnidadeLinearSelecionada,
                UnidadeAngular = UnidadeAngularSelecionada,
                OrientacaoPartida = _resultadoAtual?.OrientacaoPartida,
                PerfilInstrumento = PerfilInstrumento.PerfilEfetivo,
                AngulosCombinados = _resultadoAtual?.AngulosCombinados ?? Array.Empty<AnguloCombinadoDto>(),
                LancesRedundantes = _resultadoAtual?.LancesRedundantes ?? Array.Empty<LanceRedundanteDto>(),
                CotasSobSuspeita = _resultadoAtual?.Irradiacoes.Count(p => p.CotaSobSuspeita) ?? 0,
                Secundarias = ResumirSecundariasParaRelatorio(),
                Precisao = _resultadoAtual?.PrecisaoRede,
                PrecisaoIrradiacoes = _resultadoAtual?.PrecisaoIrradiacoes
            });
        }

        // === ICadCanvasContext ===



        public void EmitirLinhaVetorizada(int startVertexId, int endVertexId)



        {



            var bl = new Breakline(startVertexId, endVertexId);



            if (ConsolidarBreaklineCommand.CanExecute(bl)) ConsolidarBreaklineCommand.Execute(bl);



        }



        private async Task ConsolidarBreaklineAsync(Breakline bl)

        {

            try { ExecuteCommand(new Commands.AddBreaklineCommand(_triangulator, bl)); }

            catch (BreaklineConflictException ex) { WeakReferenceMessenger.Default.Send(new RollbackVetorizacaoMensagem(bl.StartVertexId, bl.EndVertexId, ex.Message)); }

            catch (TopoGenteDomainException ex) { _messageService.MostrarAviso(ex.Message, "MDT Não Inicializado"); }

            await Task.CompletedTask;

        }



        private async Task DeletarElementoSelecionadoAsync() { await Task.Yield(); }



        public bool ExisteBreakline(Breakline bl) => _triangulator.ExisteBreakline(bl);



        public void NotificarConflitoSelecao(Breakline bl) =>



            WeakReferenceMessenger.Default.Send(new RollbackVetorizacaoMensagem(bl.StartVertexId, bl.EndVertexId, $"Linha entre {bl.StartVertexId} e {bl.EndVertexId} removida concorrentemente."));







        // === AVISOS ===



        public void Receive(TopologyChangedMessage message)

        {

            if (IsTopologyRebuilding) return;

            IsTopologyRebuilding = true;

            Task.Run(() => { try { ProcessarGeometriasAtuais(); } finally { RunOnUiThread(() => IsTopologyRebuilding = false); } });

        }



        public void Receive(ResultadoMdtMensagem message) { Task.Run(() => ProcessarResultadoTopologico(message.Value)); }







        // === Pipeline TIN ===



        private async Task RenderizarTinDeResultadoAsync(ResultadoLevantamento resultado)

        {

            // Regra do Core: só poligonal compensada; medidos duas vezes e reocupações entram uma vez.
            var entrada = EntradaMdt.Montar(resultado, _limiteNomeRepetidoMetros, ToleranciaCoincidenciaMdt);
            DefinirResumoNomesRepetidos(resultado, entrada.NomesRepetidos);
            if (!entrada.Permitida) return;

            var todosPontosTin = resultado.TodosOsPontos;
            _pontosAtivosCanvas = todosPontosTin;
            var verts = entrada.Vertices;
            _medidosDuasVezesForaDoMdt = entrada.MedidosDuasVezesForaDoMdt;
            _coincidentesForaDoMdt = entrada.CoincidentesForaDoMdt;



            if (_originX == 0 && _originY == 0 && verts.Length > 0 && (Math.Abs(verts[0].X) > 1000 || Math.Abs(verts[0].Y) > 1000))

            {

                _originX = verts.Min(v => v.X);

                _originY = verts.Min(v => v.Y);

            }



            if (IsTopologyRebuilding) return;

            IsTopologyRebuilding = true;
            _falhaMdt = null;



            try

            {

                var dadosMalha = await Task.Run(() =>

                {

                    var (mv, tr) = _triangulator.GenerateBaseDelaunayMesh(verts, [], ToleranciaCoincidenciaMdt);

                    var iso = Analytics.ComputeContourMap(_stepInterval, _anchorElevation).ToArray();

                    var (tin, minor, major) = ConstruirBuffersGeometricos(mv, tr, iso);



                    var pts = new StreamGeometry();

                    using (var ctx = pts.Open())

                    {

                        foreach (var v in verts)

                        {

                            double px = v.X - _originX;

                            double py = v.Y - _originY;

                            ctx.BeginFigure(new System.Windows.Point(px - 0.75, py), false, false);

                            ctx.LineTo(new System.Windows.Point(px + 0.75, py), true, false);

                            ctx.BeginFigure(new System.Windows.Point(px, py - 0.75), false, false);

                            ctx.LineTo(new System.Windows.Point(px, py + 0.75), true, false);

                        }

                    }

                    pts.Freeze();



                    int totalTri = tr.Length;

                    int totalVerts = mv.Length;

                    double minZ = verts.Length > 0 ? verts.Min(v => v.Z) : 0;

                    double maxZ = verts.Length > 0 ? verts.Max(v => v.Z) : 0;

                    double desnivel = maxZ - minZ;



                    return (tin, minor, major, pts, totalTri, totalVerts, minZ, maxZ, desnivel);

                });



                await RunOnUiThreadAsync(() =>

                {

                    SpatialIndex = new KdTree2D([.. verts.Select(v => new KdNode(v.X, v.Y, v.Id))]);

                    StaticTinGeometry = dadosMalha.tin;

                    StaticMinorContoursGeometry = dadosMalha.minor;

                    StaticMajorContoursGeometry = dadosMalha.major;

                    StaticBreaklinesGeometry = Geometry.Empty;

                    EdgeSpatialIndex = null;

                    StaticPointsGeometry = dadosMalha.pts;

                    TotalTriangulosMdt = dadosMalha.totalTri;

                    TotalVerticesMdt = dadosMalha.totalVerts;

                    CotaMinimaTerreno = dadosMalha.minZ;

                    CotaMaximaTerreno = dadosMalha.maxZ;

                    DesnivelTerreno = dadosMalha.desnivel;

                    OnPropertyChanged(nameof(TotalPontos));

                });

            }

            catch (Exception ex)

            {

                NotificarFalhaMdt(ex, limparMalha: true);

            }

            finally

            {

                RunOnUiThread(() => IsTopologyRebuilding = false);

            }

        }



        private void RenderizarTinDeResultado(ResultadoLevantamento resultado)

        {

            _ = RenderizarTinDeResultadoAsync(resultado);

        }



        private void ProcessarResultadoTopologico(ResultadoLevantamento resultado) { RenderizarTinDeResultado(resultado); }



        private void ProcessarGeometriasAtuais()

        {

            try

            {

                var (mv, tr) = _triangulator.GetCurrentMesh();

                var iso = Analytics.ComputeContourMap(_stepInterval, _anchorElevation).ToArray();

                var (tin, minor, major) = ConstruirBuffersGeometricos(mv, tr, iso);



                int totalTri = tr.Length;

                int totalVerts = mv.Length;

                double minZ = mv.Length > 0 ? mv.Min(v => v.Z) : 0;

                double maxZ = mv.Length > 0 ? mv.Max(v => v.Z) : 0;

                double desnivel = maxZ - minZ;



                // Construir geometria de breaklines e índice espacial de arestas

                var activeBreaklines = _triangulator.GetActiveBreaklines().ToArray();

                var breaklinesGeom = new StreamGeometry();

                BvhTree2D? edgeIndex = null;



                if (activeBreaklines.Length > 0)

                {

                    var vertexLookup = new Dictionary<int, TerrainVertex>();

                    foreach (var v in mv) vertexLookup[v.Id] = v;



                    using (var ctx = breaklinesGeom.Open())

                    {

                        foreach (var bl in activeBreaklines)

                        {

                            if (vertexLookup.TryGetValue(bl.StartVertexId, out var v1) &&

                                vertexLookup.TryGetValue(bl.EndVertexId, out var v2))

                            {

                                ctx.BeginFigure(new System.Windows.Point(v1.X - _originX, v1.Y - _originY), false, false);

                                ctx.LineTo(new System.Windows.Point(v2.X - _originX, v2.Y - _originY), true, false);

                            }

                        }

                    }

                    breaklinesGeom.Freeze();

                    edgeIndex = new BvhTree2D(activeBreaklines, vertexLookup);

                }

                else

                {

                    breaklinesGeom.Freeze();

                }



                Action atualizarUi = () =>

                {

                    StaticTinGeometry = tin;

                    StaticMinorContoursGeometry = minor;

                    StaticMajorContoursGeometry = major;

                    StaticBreaklinesGeometry = breaklinesGeom;

                    EdgeSpatialIndex = edgeIndex;

                    TotalTriangulosMdt = totalTri;

                    TotalVerticesMdt = totalVerts;

                    CotaMinimaTerreno = minZ;

                    CotaMaximaTerreno = maxZ;

                    DesnivelTerreno = desnivel;

                };



                RunOnUiThread(atualizarUi);

            }

            catch (Exception ex)

            {

                NotificarFalhaMdt(ex, limparMalha: false);

            }

        }



        private (StreamGeometry Tin, StreamGeometry Minor, StreamGeometry Major) ConstruirBuffersGeometricos(

            TerrainVertex[] meshVertices, TerrainTriangle[] triangles, Isoline[] isolines)

        {

            var tin = new StreamGeometry(); var minor = new StreamGeometry(); var major = new StreamGeometry();

            int maxId = meshVertices.Length > 0 ? meshVertices.Max(v => v.Id) : 0;

            var lk = new TerrainVertex[maxId + 1];

            foreach (var v in meshVertices) lk[v.Id] = v;



            using (var ctx = tin.Open()) foreach (var t in triangles)

            {

                var v0 = lk[t.V0]; var v1 = lk[t.V1]; var v2 = lk[t.V2];

                ctx.BeginFigure(new System.Windows.Point(v0.X - _originX, v0.Y - _originY), true, true);

                ctx.LineTo(new System.Windows.Point(v1.X - _originX, v1.Y - _originY), true, false);

                ctx.LineTo(new System.Windows.Point(v2.X - _originX, v2.Y - _originY), true, false);

            }

            tin.Freeze();



            using (var ctxMi = minor.Open()) using (var ctxMa = major.Open()) foreach (var iso in isolines)

            {

                double rel = (iso.Elevation - _anchorElevation) / _stepInterval;

                double rnd = Math.Round(rel);

                bool mestra = Math.Abs(rel - rnd) < 1e-7 && ((int)rnd % _majorContourFrequency == 0);

                var ctx2 = mestra ? ctxMa : ctxMi;

                var pts2 = iso.Vertices.Span;

                if (pts2.Length > 1)

                {

                    ctx2.BeginFigure(new System.Windows.Point(pts2[0].X - _originX, pts2[0].Y - _originY), false, false);

                    var wp = new System.Windows.Point[pts2.Length - 1];

                    for (int i = 1; i < pts2.Length; i++) wp[i - 1] = new System.Windows.Point(pts2[i].X - _originX, pts2[i].Y - _originY);

                    ctx2.PolyLineTo(wp, true, false);

                }

            }



            minor.Freeze(); major.Freeze();



            return (tin, minor, major);



        }







        private FalhaGeracaoMdt? _falhaMdt;
        private int _medidosDuasVezesForaDoMdt;
        private int _coincidentesForaDoMdt;

        /// <summary>Tolerância planimétrica de coincidência do MDT (m), repassada ao triangulador.</summary>
        private const double ToleranciaCoincidenciaMdt = EntradaMdt.ToleranciaCoincidenciaMetros;

        /// <summary>
        /// Torna visível ao operador uma falha na geração do MDT. Regra de domínio violada (pontos
        /// coincidentes, breaklines em conflito): aviso com a mensagem do domínio. Falha inesperada: erro.
        /// Com <paramref name="limparMalha"/>, descarta a superfície anterior para que a tela não
        /// mostre o MDT de outro levantamento.
        /// </summary>
        private void NotificarFalhaMdt(Exception ex, bool limparMalha)
        {
            // Guardada para o relatório: o aviso da tela some, o motivo precisa chegar ao laudo exportado.
            _falhaMdt = new FalhaGeracaoMdt(ex is not TopoGenteDomainException, ex.Message);
            RunOnUiThread(() =>
            {
                if (limparMalha)
                {
                    StaticTinGeometry = Geometry.Empty;
                    StaticMinorContoursGeometry = Geometry.Empty;
                    StaticMajorContoursGeometry = Geometry.Empty;
                    StaticBreaklinesGeometry = Geometry.Empty;
                    EdgeSpatialIndex = null;
                    TotalTriangulosMdt = 0;
                    TotalVerticesMdt = 0;
                }

                if (ex is TopoGenteDomainException)
                    _messageService?.MostrarAviso(ex.Message, "MDT não gerado");
                else
                    _messageService?.MostrarErro($"Falha inesperada ao gerar o MDT:\n\n{ex.Message}", "MDT não gerado");
            });
        }

        // === Helpers ===



        private void InvalidarResultado()

{

    _resultadoAtual = null;
    _falhaMdt = null;
    _medidosDuasVezesForaDoMdt = 0;
    _coincidentesForaDoMdt = 0;
    _pontosAtivosCanvas = null;

    RelatorioQaAtual = null;



    StaticDraftGeometry = Geometry.Empty;

    StaticPoligonalCompensadaGeometry = Geometry.Empty;
    StaticPoligonaisSecundariasGeometry = Geometry.Empty;

    StaticPointsGeometry = Geometry.Empty;

    StaticErrorVectorGeometry = Geometry.Empty;

    StaticTinGeometry = Geometry.Empty;

    StaticMinorContoursGeometry = Geometry.Empty;

    StaticMajorContoursGeometry = Geometry.Empty;

    StaticBreaklinesGeometry = Geometry.Empty;



    TotalTriangulosMdt = 0;

    TotalVerticesMdt = 0;

    CotaMinimaTerreno = 0;

    CotaMaximaTerreno = 0;

    DesnivelTerreno = 0;

    OnPropertyChanged(nameof(TotalPontos));



    _originX = 0;

    _originY = 0;



    // Reseta os relatórios de QA



    AvisosDiagnostico.Clear(); 



    // Reseta o estado do motor de volta a Bruto (StatusBar Cinza)



    if (EstadoAtualMotor != EstadoMotor.Calculando)



    {



        EstadoAtualMotor = EstadoMotor.Bruto;



    }



    NotifyCommandStates(); // Atualiza o CanExecute dos botões de exportação



}







// Método interceptado reativamente pela edição de linha da caderneta de campo



private async Task OnRowEditEndingAsync(object? args)



{



    InvalidarResultado();



    await Task.Yield();



}











        private void NotifyCommandStates()



        {



            ((AsyncRelayCommand)ProcessarCommand).NotifyCanExecuteChanged();



            (ExportarTxtCommand as RelayCommand)?.RaiseCanExecuteChanged();



            (ExportarDxfCommand as RelayCommand)?.RaiseCanExecuteChanged();

            (ExportarRelatorioQaCommand as RelayCommand)?.RaiseCanExecuteChanged();

            (RecalcularMalhaCommand as AsyncRelayCommand)?.NotifyCanExecuteChanged();



            (RemoverPoligonalCommand as RelayCommand)?.RaiseCanExecuteChanged();



            (AdicionarSequenciaCommand as RelayCommand)?.RaiseCanExecuteChanged();



            (RemoverSequenciaCommand as RelayCommand)?.RaiseCanExecuteChanged();



            (SubirSequenciaCommand as RelayCommand)?.RaiseCanExecuteChanged();



            (DescerSequenciaCommand as RelayCommand)?.RaiseCanExecuteChanged();



            ((AsyncRelayCommand<Breakline>)ConsolidarBreaklineCommand)?.NotifyCanExecuteChanged();

            OnPropertyChanged(nameof(PodeTraçarBreaklines));

            OnPropertyChanged(nameof(TooltipBreaklines));



        }



        







        // === Modulo 3: Verificacao de Linha de Base ===



        public void SugerirLinhaBasePreliminar()

        {

            if (!string.IsNullOrWhiteSpace(PontoPartidaLinhaBase) && !string.IsNullOrWhiteSpace(PontoChegadaLinhaBase))

                return;



            var principal = Poligonais.FirstOrDefault(p => p.EhPrincipal) ?? Poligonais.FirstOrDefault();



            if (string.IsNullOrWhiteSpace(PontoPartidaLinhaBase))

            {

                PontoPartidaLinhaBase = principal?.Estacoes.FirstOrDefault() 

                    ?? _estacoesEmMemoria.FirstOrDefault()?.Nome 

                    ?? string.Empty;

            }



            if (string.IsNullOrWhiteSpace(PontoChegadaLinhaBase))

            {

                if (!string.IsNullOrWhiteSpace(principal?.NomeRe))

                {

                    PontoChegadaLinhaBase = principal.NomeRe;

                }

                else if (_estacoesEmMemoria.Count > 0)

                {

                    var primeiraEstacao = _estacoesEmMemoria[0];

                    var leituraRe = primeiraEstacao.Leituras.FirstOrDefault(l => string.Equals(l.Purpose, "re", StringComparison.OrdinalIgnoreCase));

                    if (!string.IsNullOrWhiteSpace(leituraRe?.PontoVisado))

                    {

                        PontoChegadaLinhaBase = leituraRe.PontoVisado;

                    }

                    else if (_pontosConhecidosGlobais != null)

                    {

                        var outroPontoConhecido = _pontosConhecidosGlobais.Keys.FirstOrDefault(k => !string.Equals(k, PontoPartidaLinhaBase, StringComparison.OrdinalIgnoreCase));

                        if (!string.IsNullOrWhiteSpace(outroPontoConhecido))

                        {

                            PontoChegadaLinhaBase = outroPontoConhecido;

                        }

                    }

                }

            }

        }



        public void AutodetectarLinhaBase()

        {

            if (_resultadoAtual == null)

            {

                SugerirLinhaBasePreliminar();

                return;

            }



            var poligonal = _resultadoAtual.Poligonal ?? _resultadoAtual.PoligonalBruta;

            if (poligonal == null || poligonal.Count < 2)

            {

                SugerirLinhaBasePreliminar();

                return;

            }



            var primeiro = poligonal[0];

            var ultimo = poligonal[^1];



            if (string.IsNullOrWhiteSpace(PontoPartidaLinhaBase))

                PontoPartidaLinhaBase = primeiro.Nome ?? string.Empty;



            // Se for poligonal fechada (onde primeiro == ultimo), prioriza a ré de controle conhecida

            if (string.Equals(primeiro.Nome, ultimo.Nome, StringComparison.OrdinalIgnoreCase))

            {

                var principal = Poligonais.FirstOrDefault(p => p.EhPrincipal) ?? Poligonais.FirstOrDefault();

                if (!string.IsNullOrWhiteSpace(principal?.NomeRe))

                {

                    if (string.IsNullOrWhiteSpace(PontoChegadaLinhaBase))

                        PontoChegadaLinhaBase = principal.NomeRe;

                    return;

                }

            }



            if (string.IsNullOrWhiteSpace(PontoChegadaLinhaBase))

                PontoChegadaLinhaBase = ultimo.Nome ?? string.Empty;

        }



        public async Task ExecutarVerificacaoLinhaBaseAsync()

        {

            if (_resultadoAtual == null)

            {

                if (PodeProcessar())

                {

                    await ProcessarAsync();

                    return;

                }

                _messageService.MostrarAviso("Execute o processamento da poligonal antes de verificar a linha de base.", "Dados Insuficientes");

                return;

            }



            if (string.IsNullOrWhiteSpace(PontoPartidaLinhaBase) || string.IsNullOrWhiteSpace(PontoChegadaLinhaBase))

            {

                AutodetectarLinhaBase();

                if (string.IsNullOrWhiteSpace(PontoPartidaLinhaBase) || string.IsNullOrWhiteSpace(PontoChegadaLinhaBase))

                {

                    _messageService.MostrarAviso("Informe o ponto de partida e o ponto de chegada da linha de base.", "Dados Insuficientes");

                    return;

                }

            }



            var ptosConhecidos = _pontosConhecidosGlobais != null

                ? new Dictionary<string, PontoCoordenada>(_pontosConhecidosGlobais, StringComparer.OrdinalIgnoreCase)

                : new Dictionary<string, PontoCoordenada>(StringComparer.OrdinalIgnoreCase);



            if (_resultadoAtual.TodosOsPontos != null)

            {

                foreach (var p in _resultadoAtual.TodosOsPontos.Where(p => !string.IsNullOrWhiteSpace(p.Nome)))

                {

                    if (!ptosConhecidos.ContainsKey(p.Nome!))

                        ptosConhecidos[p.Nome!] = p;

                }

            }



            if (!ptosConhecidos.TryGetValue(PontoPartidaLinhaBase, out var ptPartida))

            {

                _messageService.MostrarAviso($"Ponto de partida '{PontoPartidaLinhaBase}' não encontrado nos pontos conhecidos.", "Ponto não localizado");

                return;

            }



            if (!ptosConhecidos.TryGetValue(PontoChegadaLinhaBase, out var ptChegada))

            {

                _messageService.MostrarAviso($"Ponto de chegada '{PontoChegadaLinhaBase}' não encontrado nos pontos conhecidos.", "Ponto não localizado");

                return;

            }



            try

            {

                var factory = new TopoGente.Core.Strategies.CompensacaoStrategyFactory();

                var strategy = factory.Criar(TipoCenarioPoligonal.VerificacaoLinhaBase);



                var sequencias = Poligonais.Select(p => p.ToEntity()).ToList();

                var principal = sequencias.FirstOrDefault(p => p.EhPrincipal) ?? sequencias.FirstOrDefault();



                var todasLeituras = _estacoesEmMemoria.SelectMany(e => e.Leituras).ToList();

                var leiturasPoligonal = todasLeituras.Where(l => l.Tipo == TipoLeitura.Poligonal).ToList();



                var input = new CompensacaoPoligonalInputDTO

                { 

                    PontoPartida = ptPartida,

                    PontoChegada = ptChegada,

                    Tolerancias = ToleranciasAtuais,

                    PoligonalBruta = _resultadoAtual.PoligonalBruta != null ? _resultadoAtual.PoligonalBruta.ToList() : new List<PontoCoordenada>(),

                    // O mesmo azimute que orientou a poligonal bruta (D8). Antes, com orientação por coordenada da ré,
                    // os metadados traziam 0° e a conferência angular comparava contra 0°.
                    AzimuteInicial = _resultadoAtual.OrientacaoPartida?.AzimuteGraus
                        ?? principal?.Metadados?.AzimutePartida
                        ?? ptPartida.AzimuteChegada,

                    AzimuteChegada = principal?.Metadados?.AzimuteChegada,

                    Leituras = leiturasPoligonal,

                    Metadados = new MetadadosCenario

                    {

                        TipoCenario = TipoCenarioPoligonal.VerificacaoLinhaBase,

                        PartidaX = ptPartida.X,

                        PartidaY = ptPartida.Y,

                        PartidaZ = ptPartida.Z,

                        ChegadaX = ptChegada.X,

                        ChegadaY = ptChegada.Y,

                        ChegadaZ = ptChegada.Z,

                        NomeChegada = ptChegada.Nome,

                        Tolerancias = ToleranciasAtuais

                    }

                };



                var resultado = await Task.Run(() => strategy.Compensar(input));



                LaudoLinhaBase = resultado.LaudoLinhaBase;

                ModoCalculo = ModoCalculoPoligonal.VerificacaoLinhaBase;



                var laudo = resultado.LaudoLinhaBase;

                string msgLinear = laudo != null ? laudo.ErroLinearFormatado : $"{resultado.ErroLinearTotal * 1000.0:F1} mm";

                string msgAngular = laudo != null ? laudo.ErroAngularFormatado : $"{Math.Abs(resultado.ErroAngular) * 3600.0:F1}\"";

                string msgPrecisao = laudo != null ? laudo.PrecisaoRelativaFormatada : "1 : 0";



                if (resultado.AprovadoNorma)

                {

                    _messageService.MostrarSucesso(

                        $"Linha de Base APROVADA (NBR 13.133):\n\n" +

                        $"Base: {PontoPartidaLinhaBase} -> {PontoChegadaLinhaBase}\n" +

                        $"Discrepância Linear: {msgLinear}\n" +

                        $"Discrepância Angular: {msgAngular}\n" +

                        $"Precisão: {msgPrecisao}",

                        "Verificação de Linha de Base");

                }

                else

                {

                    _messageService.MostrarAviso(

                        $"Linha de Base REPROVADA:\n\n{resultado.AlertaReprovacao}",

                        "Verificação de Linha de Base");

                }

            }

            catch (Exception ex)

            {

                _messageService.MostrarErro($"Erro na verificação de linha de base:\n{ex.Message}", "Falha");

            }

        }



        // === IDisposable ===



        public void Dispose()

        {

            if (_disposed) return; 

            _disposed = true;



            // Desinscreve o ViewModel de todas as mensagens do barramento fraco

            WeakReferenceMessenger.Default.UnregisterAll(this);



            _undoStack.Clear(); 

            _redoStack.Clear();



            StaticTinGeometry = Geometry.Empty; 

            StaticMajorContoursGeometry = Geometry.Empty;

            StaticMinorContoursGeometry = Geometry.Empty; 

            StaticBreaklinesGeometry = Geometry.Empty;

            StaticPointsGeometry = Geometry.Empty; 

            DynamicRubberBandGeometry = Geometry.Empty;



            // Libera o adaptador do Tinfour

            if (_triangulator is IDisposable disposableTriangulator)

            {

                disposableTriangulator.Dispose();

            }



            // Alerta o Garbage Collector para desconsiderar o finalizador (Prevenção de vazamento de Gen1)

            GC.SuppressFinalize(this);

        }



    }



}