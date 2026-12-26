using System;
using System.IO;
using Microsoft.Data.Sqlite;

namespace AcaiEstoque.Testes
{
    /// <summary>Pasta descartável para um teste; apagada no fim.</summary>
    internal sealed class PastaTemporaria : IDisposable
    {
        public string Caminho { get; } = Path.Combine(Path.GetTempPath(), "acai-teste-" + Guid.NewGuid().ToString("N"));

        public PastaTemporaria() => Directory.CreateDirectory(Caminho);

        public string this[string nome] => Path.Combine(Caminho, nome);

        public void Dispose()
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(Caminho, true); } catch { /* o Windows às vezes segura o arquivo por um instante */ }
        }
    }
}
