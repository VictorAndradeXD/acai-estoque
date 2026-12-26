using System;
using System.IO;
using Microsoft.Data.Sqlite;

namespace AcaiEstoque.Nucleo
{
    /// <summary>Mensagem pronta para mostrar ao usuário.</summary>
    public sealed class ErroValidacao : Exception
    {
        public ErroValidacao(string mensagem) : base(mensagem) { }
    }

    public sealed class NaoEncontrado : Exception
    {
        public NaoEncontrado() : base("Registro não encontrado.") { }
    }

    public static class Mensagens
    {
        /// <summary>Texto amigável para qualquer erro que chegue à tela.</summary>
        public static string De(Exception e) => e switch
        {
            ErroValidacao or NaoEncontrado or FalhaEnvio => e.Message,
            SqliteException s => "Erro no banco de dados: " + s.Message,
            IOException or UnauthorizedAccessException => "Erro ao acessar arquivo: " + e.Message,
            AggregateException a when a.InnerException != null => De(a.InnerException),
            _ => "Erro inesperado: " + e.Message,
        };
    }
}
