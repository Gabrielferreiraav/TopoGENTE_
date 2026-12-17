using System.Windows;

namespace TopoGente.UI.Services
{
    public class WindowsMessageService : IMessageService
    {
        public void MostrarErro(string mensagem, string titulo)
        {
            MessageBox.Show(mensagem, titulo, MessageBoxButton.OK, MessageBoxImage.Error);
        }

        public void MostrarAviso(string mensagem, string titulo)
        {
            MessageBox.Show(mensagem, titulo, MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        public void MostrarSucesso(string mensagem, string titulo)
        {
            MessageBox.Show(mensagem, titulo, MessageBoxButton.OK, MessageBoxImage.Information);
        }

        public bool? Perguntar(string mensagem, string titulo)
        {
            return MessageBox.Show(mensagem, titulo, MessageBoxButton.YesNoCancel, MessageBoxImage.Question) switch
            {
                MessageBoxResult.Yes => true,
                MessageBoxResult.No => false,
                _ => null
            };
        }
    }
}
