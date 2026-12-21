using System;
using System.Globalization;
using TopoGente.Core.Entities;

namespace TopoGente.UI.ViewModels
{
    /// <summary>
    /// Tela do perfil do instrumento usado em campo (D12/T14). Os presets da Tabela 2 preenchem direção,
    /// distância e compensador; editar um desses campos passa o perfil a "Personalizado" (ficha técnica).
    /// A centragem não faz parte da Tabela 2 e é editada à parte, sem mudar o preset.
    /// </summary>
    public class PerfilInstrumentoViewModel : ObservableObject
    {
        public const int IndiceNaoInformado = 0;
        public const int IndicePersonalizado = 4;

        private readonly Func<ParametrosTolerancia> _tolerancias;
        private bool _aplicandoPreset;
        private bool _carregando;

        public PerfilInstrumentoViewModel(Func<ParametrosTolerancia> tolerancias)
        {
            _tolerancias = tolerancias ?? throw new ArgumentNullException(nameof(tolerancias));
            AplicarValores(PerfilInstrumento.NominalPara(_tolerancias()));
        }

        /// <summary>Disparado quando o perfil efetivo muda (para marcar o projeto como modificado).</summary>
        public event EventHandler? PerfilAlterado;

        /// <summary>Itens do seletor, na ordem dos índices.</summary>
        public string[] Presets { get; } =
        {
            "Não informado (usa a classe da poligonal)",
            "NBR classe 1 (≤ 2\"; 1 mm + 1 ppm)",
            "NBR classe 2 (≤ 5\"; 2 mm + 2 ppm)",
            "NBR classe 3 (≤ 10\"; 3 mm + 3 ppm)",
            "Personalizado (ficha técnica)"
        };

        private int _presetIndex = IndiceNaoInformado;
        public int PresetIndex
        {
            get => _presetIndex;
            set
            {
                if (value < 0 || value >= Presets.Length) return;
                if (!SetProperty(ref _presetIndex, value)) return;

                if (value == IndiceNaoInformado)
                    AplicarValores(PerfilInstrumento.NominalPara(_tolerancias()));
                else if (value != IndicePersonalizado)
                    AplicarValores(PerfilInstrumento.ClasseNbr(value, LerOu(_centragemInstrumento, 1.5), LerOu(_centragemRefletor, 1.5)));

                OnPropertyChanged(nameof(CamposDoInstrumentoEditaveis));
                Notificar();
            }
        }

        /// <summary>Com "Não informado" os valores mostrados são os nominais e não se editam.</summary>
        public bool CamposDoInstrumentoEditaveis => PresetIndex != IndiceNaoInformado;

        private string? _nomeInstrumento;
        public string? NomeInstrumento { get => _nomeInstrumento; set { if (SetProperty(ref _nomeInstrumento, value)) Notificar(); } }

        private string _direcao = "5";
        public string DirecaoSegundos { get => _direcao; set => DefinirCampoDoInstrumento(ref _direcao, value); }

        private string _linearConstante = "2";
        public string LinearConstanteMm { get => _linearConstante; set => DefinirCampoDoInstrumento(ref _linearConstante, value); }

        private string _linearPpm = "2";
        public string LinearPpm { get => _linearPpm; set => DefinirCampoDoInstrumento(ref _linearPpm, value); }

        private string _compensador = "5";
        public string CompensadorSegundos { get => _compensador; set => DefinirCampoDoInstrumento(ref _compensador, value); }

        private string _centragemInstrumento = "1.5";
        public string CentragemInstrumentoMm { get => _centragemInstrumento; set { if (SetProperty(ref _centragemInstrumento, value)) Notificar(); } }

        private string _centragemRefletor = "1.5";
        public string CentragemRefletorMm { get => _centragemRefletor; set { if (SetProperty(ref _centragemRefletor, value)) Notificar(); } }

        /// <summary>Erro de digitação; null quando o perfil é válido.</summary>
        public string? MensagemErro
        {
            get
            {
                try { MontarPerfil(); return null; }
                catch (Exception ex) when (ex is ArgumentException or FormatException) { return ex.Message; }
            }
        }

        public bool PerfilValido => MensagemErro == null;

        /// <summary>Aviso de instrumento menos preciso que o exigido para a poligonal; null quando compatível.</summary>
        public string? AvisoCompatibilidade
        {
            get
            {
                if (PresetIndex == IndiceNaoInformado) return null;
                try { return MontarPerfil().AvisoCompatibilidade(_tolerancias()); }
                catch (Exception ex) when (ex is ArgumentException or FormatException) { return null; }
            }
        }

        /// <summary>O que o relatório vai dizer sobre o perfil.</summary>
        public string Resumo
        {
            get
            {
                try { return MontarPerfil().Descricao; }
                catch (Exception ex) when (ex is ArgumentException or FormatException) { return "perfil inválido: " + ex.Message; }
            }
        }

        /// <summary>
        /// Perfil a salvar no projeto: null quando não informado (o motor usa o nominal da classe da poligonal,
        /// que pode mudar com a classe escolhida), ou quando há erro de digitação.
        /// </summary>
        public PerfilInstrumento? PerfilInformado
        {
            get
            {
                if (PresetIndex == IndiceNaoInformado) return null;
                try { return MontarPerfil(); }
                catch (Exception ex) when (ex is ArgumentException or FormatException) { return null; }
            }
        }

        /// <summary>Perfil efetivo, para o relatório: o informado ou, sem ele, o nominal da classe da poligonal.</summary>
        public PerfilInstrumento PerfilEfetivo => PerfilInformado ?? PerfilInstrumento.NominalPara(_tolerancias());

        /// <summary>Carrega o perfil salvo no projeto (null = não informado).</summary>
        public void Carregar(PerfilInstrumento? perfil)
        {
            _carregando = true;
            try
            {
                CarregarSemAviso(perfil);
                Notificar(); // atualiza a tela sem disparar PerfilAlterado: abrir não modifica o projeto
            }
            finally { _carregando = false; }
        }

        private void CarregarSemAviso(PerfilInstrumento? perfil)
        {
            if (perfil == null || perfil.Origem == OrigemPerfilInstrumentoEnum.NominalNaoInformado)
            {
                PresetIndex = IndiceNaoInformado;
                AplicarValores(PerfilInstrumento.NominalPara(_tolerancias()));
                return;
            }

            _aplicandoPreset = true;
            try
            {
                _presetIndex = perfil.Origem switch
                {
                    OrigemPerfilInstrumentoEnum.NbrClasse1 => 1,
                    OrigemPerfilInstrumentoEnum.NbrClasse2 => 2,
                    OrigemPerfilInstrumentoEnum.NbrClasse3 => 3,
                    _ => IndicePersonalizado
                };
                OnPropertyChanged(nameof(PresetIndex));
                OnPropertyChanged(nameof(CamposDoInstrumentoEditaveis));
                NomeInstrumento = perfil.NomeInstrumento;
                AplicarValores(perfil);
            }
            finally { _aplicandoPreset = false; }
        }

        /// <summary>A classe da poligonal mudou: o nominal e o aviso de compatibilidade podem mudar.</summary>
        public void NotificarToleranciasAlteradas()
        {
            if (PresetIndex == IndiceNaoInformado)
                AplicarValores(PerfilInstrumento.NominalPara(_tolerancias()));
            OnPropertyChanged(nameof(AvisoCompatibilidade));
            OnPropertyChanged(nameof(Resumo));
        }

        private PerfilInstrumento MontarPerfil()
        {
            if (PresetIndex == IndiceNaoInformado)
                return PerfilInstrumento.NominalPara(_tolerancias());

            var origem = PresetIndex switch
            {
                1 => OrigemPerfilInstrumentoEnum.NbrClasse1,
                2 => OrigemPerfilInstrumentoEnum.NbrClasse2,
                3 => OrigemPerfilInstrumentoEnum.NbrClasse3,
                _ => OrigemPerfilInstrumentoEnum.Personalizado
            };

            return new PerfilInstrumento
            {
                Origem = origem,
                NomeInstrumento = string.IsNullOrWhiteSpace(NomeInstrumento) ? null : NomeInstrumento.Trim(),
                DesvioDirecaoSegundos = Ler(_direcao, "Desvio-padrão da direção"),
                LinearConstanteMm = Ler(_linearConstante, "Desvio-padrão linear (mm)"),
                LinearPpm = Ler(_linearPpm, "Desvio-padrão linear (ppm)"),
                CompensadorSegundos = Ler(_compensador, "Compensador"),
                CentragemInstrumentoMm = Ler(_centragemInstrumento, "Centragem do instrumento"),
                CentragemRefletorMm = Ler(_centragemRefletor, "Centragem do refletor")
            }.Validar();
        }

        private void DefinirCampoDoInstrumento(ref string campo, string value)
        {
            if (!SetProperty(ref campo, value)) return;
            // Editar um valor da Tabela 2 transforma o preset em ficha técnica.
            if (!_aplicandoPreset && PresetIndex is >= 1 and <= 3)
            {
                _presetIndex = IndicePersonalizado;
                OnPropertyChanged(nameof(PresetIndex));
            }
            Notificar();
        }

        private void AplicarValores(PerfilInstrumento p)
        {
            bool anterior = _aplicandoPreset;
            _aplicandoPreset = true;
            try
            {
                DirecaoSegundos = Formatar(p.DesvioDirecaoSegundos);
                LinearConstanteMm = Formatar(p.LinearConstanteMm);
                LinearPpm = Formatar(p.LinearPpm);
                CompensadorSegundos = Formatar(p.CompensadorSegundos);
                if (PresetIndex == IndiceNaoInformado || p.Origem != OrigemPerfilInstrumentoEnum.NominalNaoInformado)
                {
                    CentragemInstrumentoMm = Formatar(p.CentragemInstrumentoMm);
                    CentragemRefletorMm = Formatar(p.CentragemRefletorMm);
                }
            }
            finally { _aplicandoPreset = anterior; }
        }

        private void Notificar()
        {
            OnPropertyChanged(nameof(MensagemErro));
            OnPropertyChanged(nameof(PerfilValido));
            OnPropertyChanged(nameof(AvisoCompatibilidade));
            OnPropertyChanged(nameof(Resumo));
            if (!_aplicandoPreset && !_carregando) PerfilAlterado?.Invoke(this, EventArgs.Empty);
        }

        private static string Formatar(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        private static double LerOu(string texto, double padrao) =>
            double.TryParse((texto ?? string.Empty).Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : padrao;

        private static double Ler(string texto, string campo)
        {
            string s = (texto ?? string.Empty).Trim().Replace(',', '.');
            if (string.IsNullOrWhiteSpace(s)) throw new FormatException($"Perfil do instrumento: '{campo}' está vazio.");
            if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
                throw new FormatException($"Perfil do instrumento: valor inválido em '{campo}': '{texto}'.");
            return v;
        }
    }
}
