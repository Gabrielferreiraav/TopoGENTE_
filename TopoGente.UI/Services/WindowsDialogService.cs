using Microsoft.Win32;
using TopoGente.Core.Entities;
using TopoGente.UI.ViewModels;
using TopoGente.UI.Views;

namespace TopoGente.UI.Services
{
    public class WindowsDialogService : IDialogService
    {
        public string? SelecionarArquivoAbertura(string filtro, string titulo)
        {
            var openFileDialog = new OpenFileDialog
            {
                Filter = filtro,
                Title = titulo
            };

            if (openFileDialog.ShowDialog() == true)
            {
                return openFileDialog.FileName;
            }
            return null;
        }

        public string? SelecionarArquivoSalvamento(string filtro, string titulo, string nomePadrao, string extensaoPadrao)
        {
            var saveDialog = new SaveFileDialog
            {
                Title = titulo,
                Filter = filtro,
                FileName = nomePadrao,
                DefaultExt = extensaoPadrao
            };

            if (saveDialog.ShowDialog() == true)
            {
                return saveDialog.FileName;
            }
            return null;
        }

        public ConfiguracaoImportacao? ConfigurarImportacao(string caminhoArquivo, string[] linhas, FormatoArquivoEntrada formato)
        {
            var vm = new ImportarConfiguracaoDialogViewModel(caminhoArquivo, linhas, formato);
            var dialog = new ImportarConfiguracaoDialogView(vm);

            if (System.Windows.Application.Current?.MainWindow != null)
            {
                dialog.Owner = System.Windows.Application.Current.MainWindow;
            }

            var result = dialog.ShowDialog();
            if (result == true)
            {
                return vm.ObterConfiguracaoFinal();
            }

            return null;
        }

        public AceiteResponsavelTecnico? SolicitarAceiteRt(string secundaria, string resumo)
        {
            var janela = new System.Windows.Window
            {
                Title = $"Aceite do responsável técnico — {secundaria}",
                Width = 560,
                SizeToContent = System.Windows.SizeToContent.Height,
                WindowStartupLocation = System.Windows.WindowStartupLocation.CenterOwner,
                ResizeMode = System.Windows.ResizeMode.NoResize,
                Owner = System.Windows.Application.Current?.MainWindow
            };
            var painel = new System.Windows.Controls.StackPanel { Margin = new System.Windows.Thickness(14) };
            painel.Children.Add(new System.Windows.Controls.TextBlock { Text = resumo, TextWrapping = System.Windows.TextWrapping.Wrap, Margin = new System.Windows.Thickness(0, 0, 0, 10) });
            painel.Children.Add(new System.Windows.Controls.TextBlock { Text = "Nome do responsável técnico:" });
            var nome = new System.Windows.Controls.TextBox { Margin = new System.Windows.Thickness(0, 2, 0, 8) };
            painel.Children.Add(nome);
            painel.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = $"Justificativa (pelo menos {AceiteResponsavelTecnico.TamanhoMinimoJustificativa} caracteres): por que a falta do fechamento angular é aceitável.",
                TextWrapping = System.Windows.TextWrapping.Wrap
            });
            var justificativa = new System.Windows.Controls.TextBox
            {
                AcceptsReturn = true, TextWrapping = System.Windows.TextWrapping.Wrap, Height = 90, Margin = new System.Windows.Thickness(0, 2, 0, 6)
            };
            painel.Children.Add(justificativa);
            var erro = new System.Windows.Controls.TextBlock { Foreground = System.Windows.Media.Brushes.OrangeRed, TextWrapping = System.Windows.TextWrapping.Wrap };
            painel.Children.Add(erro);
            var botoes = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right, Margin = new System.Windows.Thickness(0, 8, 0, 0) };
            var ok = new System.Windows.Controls.Button { Content = "Registrar aceite", Padding = new System.Windows.Thickness(12, 3, 12, 3), Margin = new System.Windows.Thickness(0, 0, 8, 0), IsDefault = true };
            var cancelar = new System.Windows.Controls.Button { Content = "Cancelar", Padding = new System.Windows.Thickness(12, 3, 12, 3), IsCancel = true };
            botoes.Children.Add(ok);
            botoes.Children.Add(cancelar);
            painel.Children.Add(botoes);
            janela.Content = painel;

            AceiteResponsavelTecnico? aceite = null;
            ok.Click += (_, _) =>
            {
                try
                {
                    aceite = new AceiteResponsavelTecnico(nome.Text, DateTime.Now, justificativa.Text);
                    janela.DialogResult = true;
                }
                catch (ArgumentException ex)
                {
                    erro.Text = ex.Message.Split(" (Parameter")[0];
                }
            };
            return janela.ShowDialog() == true ? aceite : null;
        }
    }
}
