using TopoGente.Core.Entities;

namespace TopoGente.UI.Services
{
    public interface IDialogService
    {
        string? SelecionarArquivoAbertura(string filtro, string titulo);
        string? SelecionarArquivoSalvamento(string filtro, string titulo, string nomePadrao, string extensaoPadrao);
        ConfiguracaoImportacao? ConfigurarImportacao(string caminhoArquivo, string[] linhas, FormatoArquivoEntrada formato) => null;

        /// <summary>T10: pede nome e justificativa do RT para aceitar uma PS sem fechamento angular; null = cancelou.</summary>
        AceiteResponsavelTecnico? SolicitarAceiteRt(string secundaria, string resumo) => null;
    }

    public interface IMessageService
    {
        void MostrarErro(string mensagem, string titulo);
        void MostrarAviso(string mensagem, string titulo);
        void MostrarSucesso(string mensagem, string titulo);

        /// <summary>Pergunta Sim/Não/Cancelar: true = Sim, false = Não, null = Cancelar (decidir depois).</summary>
        bool? Perguntar(string mensagem, string titulo) => null;
    }

    public interface IFileService
    {
        string[] LerLinhas(string caminho);
    }
}
