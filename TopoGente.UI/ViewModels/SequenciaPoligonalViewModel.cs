using System;
using System.Collections.ObjectModel;
using TopoGente.Core.Entities;
using System.Globalization;
using System.Linq;

namespace TopoGente.UI.ViewModels
{
    public class SequenciaPoligonalViewModel : ObservableObject
    {
        private string _id;
        private string _nome;
        private bool _ehPrincipal;
        private string? _estacaoAncoragemNome;
        
        public SequenciaPoligonalViewModel()
        {
            _id = Guid.NewGuid().ToString();
            _nome = "Nova Sequência";
            _ehPrincipal = false;
            Estacoes = new ObservableCollection<string>();
            AtualizarPreviewAzimute();
            AtualizarPreviewAzimuteChegada();
        }

        public string Id { get => _id; set => SetProperty(ref _id, value); }
        public string Nome { get => _nome; set => SetProperty(ref _nome, value); }
        public bool EhPrincipal { get => _ehPrincipal; set => SetProperty(ref _ehPrincipal, value); }
        public string? EstacaoAncoragemNome { get => _estacaoAncoragemNome; set => SetProperty(ref _estacaoAncoragemNome, value); }

        private int _cenarioIndex = 1; // Default Fechada
        public int CenarioIndex
        {
            get => _cenarioIndex;
            set
            {
                if (SetProperty(ref _cenarioIndex, value))
                {
                    OnPropertyChanged(nameof(MostrarPainelChegada));
                }
            }
        }
        public bool MostrarPainelChegada => CenarioIndex == 0; // 0 = Enquadrada

        private string _partidaX = "1000,000";
        public string PartidaX
        {
            get => _partidaX;
            set
            {
                if (SetProperty(ref _partidaX, value))
                {
                    TentarAtualizarAzimutePorCoordenadas();
                }
            }
        }

        private string _partidaY = "1000,000";
        public string PartidaY
        {
            get => _partidaY;
            set
            {
                if (SetProperty(ref _partidaY, value))
                {
                    TentarAtualizarAzimutePorCoordenadas();
                }
            }
        }

        private string _partidaZ = "100,000";
        public string PartidaZ { get => _partidaZ; set => SetProperty(ref _partidaZ, value); }

        private bool _usarAzimute = true;
        public bool UsarAzimute
        {
            get => _usarAzimute;
            set
            {
                if (SetProperty(ref _usarAzimute, value))
                {
                    OnPropertyChanged(nameof(UsarCoordenadaRe));
                    OnPropertyChanged(nameof(MostrarPainelAzimute));
                    OnPropertyChanged(nameof(MostrarPainelCoordenadaRe));
                    OnPropertyChanged(nameof(OrientacaoInformada));
                    OnPropertyChanged(nameof(OrientacaoPendente));
                    OnPropertyChanged(nameof(MensagemOrientacao));
                }
            }
        }

        public bool UsarCoordenadaRe
        {
            get => !_usarAzimute;
            set => UsarAzimute = !value;
        }

        public bool MostrarPainelAzimute => UsarAzimute;
        public bool MostrarPainelCoordenadaRe => !UsarAzimute;

        // Vazio = não informado (D8). Antes nascia "0", e uma poligonal sem orientação era calculada com 0° sem aviso.
        private string _azimute = string.Empty;
        public string Azimute
        {
            get => _azimute;
            set
            {
                if (SetProperty(ref _azimute, value))
                {
                    // O usuário digitou: o valor deixa de ser o AZ da caderneta.
                    AzimuteDaCaderneta = false;
                    LinhaAzimuteCaderneta = null;
                    AtualizarPreviewAzimute();
                }
            }
        }

        private bool _azimuteDaCaderneta;
        /// <summary>O azimute de partida foi preenchido com o comando AZ da caderneta (e não editado depois).</summary>
        public bool AzimuteDaCaderneta
        {
            get => _azimuteDaCaderneta;
            private set { if (SetProperty(ref _azimuteDaCaderneta, value)) OnPropertyChanged(nameof(OrigemAzimuteTexto)); }
        }

        private int? _linhaAzimuteCaderneta;
        public int? LinhaAzimuteCaderneta { get => _linhaAzimuteCaderneta; private set => SetProperty(ref _linhaAzimuteCaderneta, value); }

        /// <summary>Texto curto para a tela: de onde veio o azimute de partida.</summary>
        public string OrigemAzimuteTexto => AzimuteDaCaderneta
            ? $"AZ da caderneta (linha {LinhaAzimuteCaderneta})"
            : (string.IsNullOrWhiteSpace(_azimute) ? "não informado" : "informado pelo usuário");

        /// <summary>Preenche o azimute de partida com o AZ da caderneta (formato GGG.MMSS), marcando a origem.</summary>
        public void DefinirAzimuteDaCaderneta(string azimuteCompacto, int linhaArquivo)
        {
            UsarAzimute = true;
            Azimute = azimuteCompacto;          // o setter limpa a marca...
            AzimuteDaCaderneta = true;          // ...e ela é posta de volta aqui
            LinhaAzimuteCaderneta = linhaArquivo;
            OnPropertyChanged(nameof(OrientacaoInformada));
            OnPropertyChanged(nameof(OrientacaoPendente));
        }

        /// <summary>Volta a orientação ao estado "não informada" (usado ao importar uma nova caderneta).</summary>
        public void LimparOrientacao()
        {
            Azimute = string.Empty;
            AzimuteDaCaderneta = false;         // o setter não dispara se o campo já estava vazio
            LinhaAzimuteCaderneta = null;
            ReX = "0";
            ReY = "0";
            ReZ = "0";
            UsarAzimute = true;
        }

        private string _azimutePreview = "não informado";
        public string AzimutePreview { get => _azimutePreview; private set => SetProperty(ref _azimutePreview, value); }

        private bool _azimuteValido = true;
        public bool AzimuteValido { get => _azimuteValido; private set { if (SetProperty(ref _azimuteValido, value)) OnPropertyChanged(nameof(AzimuteInvalido)); } }
        public bool AzimuteInvalido => !AzimuteValido;

        private string? _azimuteMensagemErro;
        public string? AzimuteMensagemErro { get => _azimuteMensagemErro; private set => SetProperty(ref _azimuteMensagemErro, value); }

        private string _reX = "0";
        public string ReX
        {
            get => _reX;
            set
            {
                if (SetProperty(ref _reX, value))
                {
                    TentarAtualizarAzimutePorCoordenadas();
                }
            }
        }

        private string _reY = "0";
        public string ReY
        {
            get => _reY;
            set
            {
                if (SetProperty(ref _reY, value))
                {
                    TentarAtualizarAzimutePorCoordenadas();
                }
            }
        }

        private string _reZ = "0";
        public string ReZ { get => _reZ; set => SetProperty(ref _reZ, value); }

        private string _nomeRe = "REF";
        public string NomeRe { get => _nomeRe; set => SetProperty(ref _nomeRe, value); }

        private string _chegadaX = "0";
        public string ChegadaX { get => _chegadaX; set => SetProperty(ref _chegadaX, value); }

        private string _chegadaY = "0";
        public string ChegadaY { get => _chegadaY; set => SetProperty(ref _chegadaY, value); }

        private string _chegadaZ = "0";
        public string ChegadaZ { get => _chegadaZ; set => SetProperty(ref _chegadaZ, value); }

        private string _nomeChegada = "M99";
        public string NomeChegada { get => _nomeChegada; set => SetProperty(ref _nomeChegada, value); }

        private string _azimuteChegada = "0";
        public string AzimuteChegada
        {
            get => _azimuteChegada;
            set
            {
                if (SetProperty(ref _azimuteChegada, value))
                {
                    AtualizarPreviewAzimuteChegada();
                }
            }
        }

        private string _azimuteChegadaPreview = "0° 00' 00.00\"";
        public string AzimuteChegadaPreview { get => _azimuteChegadaPreview; private set => SetProperty(ref _azimuteChegadaPreview, value); }

        private bool _azimuteChegadaValido = true;
        public bool AzimuteChegadaValido { get => _azimuteChegadaValido; private set { if (SetProperty(ref _azimuteChegadaValido, value)) OnPropertyChanged(nameof(AzimuteChegadaInvalido)); } }
        public bool AzimuteChegadaInvalido => !AzimuteChegadaValido;

        private string? _azimuteChegadaMensagemErro;
        public string? AzimuteChegadaMensagemErro { get => _azimuteChegadaMensagemErro; private set => SetProperty(ref _azimuteChegadaMensagemErro, value); }

        private void AtualizarPreviewAzimute()
        {
            OnPropertyChanged(nameof(OrigemAzimuteTexto));
            OnPropertyChanged(nameof(OrientacaoInformada));
            OnPropertyChanged(nameof(OrientacaoPendente));
            OnPropertyChanged(nameof(MensagemOrientacao));

            if (string.IsNullOrWhiteSpace(_azimute))
            {
                AzimutePreview = "não informado";
                AzimuteValido = false;
                AzimuteMensagemErro = "Informe o azimute de partida (formato GGG.MMSS) ou use a coordenada da ré. Para sistema local, digite 0.";
                return;
            }

            if (TopoGente.Core.Utilities.ConversorAngulos.TryDeFormatoCompactoTexto(_azimute, out _, out string formatado, out string? erro))
            {
                AzimutePreview = formatado;
                AzimuteValido = true;
                AzimuteMensagemErro = null;
            }
            else
            {
                AzimutePreview = "--";
                AzimuteValido = false;
                AzimuteMensagemErro = erro;
            }
        }

        private void AtualizarPreviewAzimuteChegada()
        {
            if (TopoGente.Core.Utilities.ConversorAngulos.TryDeFormatoCompactoTexto(_azimuteChegada, out _, out string formatado, out string? erro))
            {
                AzimuteChegadaPreview = formatado;
                AzimuteChegadaValido = true;
                AzimuteChegadaMensagemErro = null;
            }
            else
            {
                AzimuteChegadaPreview = "--";
                AzimuteChegadaValido = false;
                AzimuteChegadaMensagemErro = erro;
            }
        }

        public void TentarAtualizarAzimutePorCoordenadas()
        {
            OnPropertyChanged(nameof(OrientacaoInformada));
            OnPropertyChanged(nameof(OrientacaoPendente));
            OnPropertyChanged(nameof(MensagemOrientacao));

            // No modo azimute a ré não é usada (vale 0,0): recalcular aqui apagaria o azimute informado ou
            // preencheria um azimute sem sentido, e a poligonal passaria a ter orientação sem ninguém informar.
            if (!UsarCoordenadaRe) return;

            if (TryParseDouble(PartidaX, out double px) &&
                TryParseDouble(PartidaY, out double py) &&
                TryParseDouble(ReX, out double rx) &&
                TryParseDouble(ReY, out double ry))
            {
                if (Math.Abs(px - rx) > 1e-4 || Math.Abs(py - ry) > 1e-4)
                {
                    double azDecimal = TopoGente.Core.Utilities.GeometriaTopograficaHelper.CalcularAzimutePorCoordenadas(px, py, rx, ry);
                    double azCompacto = TopoGente.Core.Utilities.ConversorAngulos.ParaFormatoCompacto(azDecimal);
                    _azimute = azCompacto.ToString("F4", CultureInfo.InvariantCulture);
                    OnPropertyChanged(nameof(Azimute));
                    AtualizarPreviewAzimute();
                }
            }
        }

        private static bool TryParseDouble(string? s, out double val)
        {
            val = 0;
            if (string.IsNullOrWhiteSpace(s)) return false;
            string normalizado = s.Trim().Replace(',', '.');
            return double.TryParse(normalizado, NumberStyles.Float, CultureInfo.InvariantCulture, out val);
        }

        /// <summary>
        /// A partida tem orientação atribuída (D8): azimute válido digitado/da caderneta, ou coordenada da ré
        /// distinta da partida. Sem isso o botão Calcular fica desabilitado (o motor também recusa).
        /// </summary>
        public bool OrientacaoInformada => MensagemOrientacao == null;

        /// <summary>Inverso de <see cref="OrientacaoInformada"/>, para a tela mostrar o motivo do bloqueio.</summary>
        public bool OrientacaoPendente => !OrientacaoInformada;

        /// <summary>Por que a orientação não está completa; null quando está.</summary>
        public string? MensagemOrientacao
        {
            get
            {
                if (UsarCoordenadaRe)
                {
                    if (!TryParseDouble(ReX, out double rx) || !TryParseDouble(ReY, out double ry))
                        return "Informe as coordenadas da ré.";
                    if (TryParseDouble(PartidaX, out double px) && TryParseDouble(PartidaY, out double py) &&
                        Math.Abs(px - rx) < 1e-3 && Math.Abs(py - ry) < 1e-3)
                        return "A coordenada da ré coincide com a da partida: ela não define uma direção.";
                    return null;
                }

                if (string.IsNullOrWhiteSpace(_azimute))
                    return "Orientação da partida não informada: digite o azimute de partida ou use a coordenada da ré.";
                return AzimuteValido ? null : AzimuteMensagemErro ?? "Azimute de partida inválido.";
            }
        }

        public ObservableCollection<string> Estacoes { get; }

        /// <summary>Configuração da tela para gravar no projeto, com os números como foram digitados.</summary>
        public ConfiguracaoSequenciaDto ParaProjeto() => new()
        {
            Nome = Nome,
            EhPrincipal = EhPrincipal,
            EstacaoAncoragemNome = EstacaoAncoragemNome,
            Cenario = CenarioIndex switch
            {
                0 => TipoCenarioPoligonal.Enquadrada,
                2 => TipoCenarioPoligonal.AbertaOrientada,
                _ => TipoCenarioPoligonal.Fechada
            },
            Estacoes = Estacoes.ToList(),
            PartidaX = PartidaX, PartidaY = PartidaY, PartidaZ = PartidaZ,
            UsarCoordenadaRe = UsarCoordenadaRe,
            Azimute = Azimute,
            AzimuteDaCaderneta = AzimuteDaCaderneta,
            LinhaAzimuteCaderneta = LinhaAzimuteCaderneta,
            NomeRe = NomeRe, ReX = ReX, ReY = ReY, ReZ = ReZ,
            NomeChegada = NomeChegada, ChegadaX = ChegadaX, ChegadaY = ChegadaY, ChegadaZ = ChegadaZ,
            AzimuteChegada = AzimuteChegada
        };

        /// <summary>Restaura a configuração gravada no projeto (a origem "AZ da caderneta" volta junto).</summary>
        public void CarregarDoProjeto(ConfiguracaoSequenciaDto c)
        {
            Nome = c.Nome;
            EhPrincipal = c.EhPrincipal;
            EstacaoAncoragemNome = c.EstacaoAncoragemNome;
            CenarioIndex = c.Cenario switch
            {
                TipoCenarioPoligonal.Enquadrada => 0,
                TipoCenarioPoligonal.AbertaOrientada => 2,
                _ => 1
            };
            Estacoes.Clear();
            foreach (var e in c.Estacoes ?? new System.Collections.Generic.List<string>()) Estacoes.Add(e);
            PartidaX = c.PartidaX; PartidaY = c.PartidaY; PartidaZ = c.PartidaZ;
            NomeRe = c.NomeRe;
            ReX = c.ReX; ReY = c.ReY; ReZ = c.ReZ;
            NomeChegada = c.NomeChegada; ChegadaX = c.ChegadaX; ChegadaY = c.ChegadaY; ChegadaZ = c.ChegadaZ;
            AzimuteChegada = c.AzimuteChegada;
            if (c.UsarCoordenadaRe)
            {
                UsarCoordenadaRe = true;
                Azimute = c.Azimute;
            }
            else if (c.AzimuteDaCaderneta && c.LinhaAzimuteCaderneta is int linha)
            {
                DefinirAzimuteDaCaderneta(c.Azimute, linha);
            }
            else
            {
                UsarAzimute = true;
                Azimute = c.Azimute;
            }
        }

        public SequenciaPoligonal ToEntity()
        {
            return new SequenciaPoligonal
            {
                Id = this.Id,
                Nome = this.Nome,
                EhPrincipal = this.EhPrincipal,
                EstacaoAncoragemNome = this.EstacaoAncoragemNome,
                Metadados = ColetarMetadados(),
                Estacoes = new System.Collections.Generic.List<string>(this.Estacoes)
            };
        }

        private MetadadosCenario ColetarMetadados()
        {
            var cenario = CenarioIndex switch
            {
                0 => TipoCenarioPoligonal.Enquadrada,
                1 => TipoCenarioPoligonal.Fechada,
                2 => TipoCenarioPoligonal.AbertaOrientada,
                _ => TipoCenarioPoligonal.Fechada
            };

            var meta = new MetadadosCenario
            {
                TipoCenario = cenario,
                PartidaX = LerDoubleUi(PartidaX, "X (Partida)"),
                PartidaY = LerDoubleUi(PartidaY, "Y (Partida)"),
                PartidaZ = LerDoubleUi(PartidaZ, "Z (Partida)"),
                UsarCoordenadaRe = UsarCoordenadaRe,
                AzimutePartida = UsarCoordenadaRe ? null : ConverterAzimutePartida(Azimute),
                AzimutePartidaDaCaderneta = !UsarCoordenadaRe && AzimuteDaCaderneta,
                LinhaAzimuteCaderneta = !UsarCoordenadaRe && AzimuteDaCaderneta ? LinhaAzimuteCaderneta : null,
                ReX = UsarCoordenadaRe ? LerDoubleUi(ReX, "X (Ré)") : 0,
                ReY = UsarCoordenadaRe ? LerDoubleUi(ReY, "Y (Ré)") : 0,
                ReZ = UsarCoordenadaRe ? LerDoubleUi(ReZ, "Z (Ré)") : 0,
                AzimuteChegada = null,
                NomeRe = NomeRe.Trim(),
                SequenciaEstacoesSelecionadas = Estacoes.ToList()
            };

            if (cenario == TipoCenarioPoligonal.Enquadrada)
            {
                meta.ChegadaX = LerDoubleUi(ChegadaX, "X (Chegada)");
                meta.ChegadaY = LerDoubleUi(ChegadaY, "Y (Chegada)");
                meta.ChegadaZ = LerDoubleUi(ChegadaZ, "Z (Chegada)");
                meta.AzimuteChegada = ConverterAzimute(AzimuteChegada);
                meta.NomeChegada = NomeChegada.Trim();
            }

            return meta;
        }

        private static double LerDoubleUi(string? texto, string nomeCampo)
        {
            var s = (texto ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(s)) throw new FormatException($"Campo '{nomeCampo}' está vazio.");

            // Se contém apenas ponto decimal e nenhuma vírgula, parse direto invariante (evita interpretar ponto como milhar no pt-BR)
            if (s.Contains('.') && !s.Contains(','))
            {
                if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var vDot))
                    return vDot;
            }

            // Se contém apenas vírgula decimal e nenhum ponto, parse direto pt-BR
            if (s.Contains(',') && !s.Contains('.'))
            {
                if (double.TryParse(s, NumberStyles.Float, CultureInfo.GetCultureInfo("pt-BR"), out var vComma))
                    return vComma;
            }

            const NumberStyles styles = NumberStyles.Float | NumberStyles.AllowThousands;
            var culturePt = CultureInfo.GetCultureInfo("pt-BR");

            if (double.TryParse(s, styles, culturePt, out var vPt)) return vPt;
            if (double.TryParse(s, styles, CultureInfo.InvariantCulture, out var vInv)) return vInv;

            var sn = s.Replace(" ", "");
            var lastComma = sn.LastIndexOf(',');
            var lastDot = sn.LastIndexOf('.');

            if (lastComma >= 0 || lastDot >= 0)
            {
                var decimalSep = lastComma > lastDot ? ',' : '.';
                var groupSep = decimalSep == ',' ? '.' : ',';
                sn = sn.Replace(groupSep.ToString(), "");
                if (decimalSep != '.') sn = sn.Replace(decimalSep, '.');
                if (double.TryParse(sn, NumberStyles.Float, CultureInfo.InvariantCulture, out var vHeur)) return vHeur;
            }
            throw new FormatException($"Valor inválido no campo '{nomeCampo}': '{texto}'.");
        }

        /// <summary>Azimute de partida: vazio = não informado (null), e não 0°.</summary>
        private static double? ConverterAzimutePartida(string? entrada) =>
            string.IsNullOrWhiteSpace(entrada) ? null : ConverterAzimute(entrada);

        private static double ConverterAzimute(string entrada)
        {
            if (string.IsNullOrWhiteSpace(entrada)) return 0;
            entrada = entrada.Trim().Replace(',', '.');

            if (double.TryParse(entrada, NumberStyles.Float, CultureInfo.InvariantCulture, out double valorConvertido))
            {
                return TopoGente.Core.Utilities.ConversorAngulos.DeFormatoCompacto(valorConvertido);
            }

            throw new FormatException($"Azimute inválido: '{entrada}'.");
        }
    }
}
