using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;

namespace AcaiEstoque.Nucleo
{
    public sealed class ArquivoBackup
    {
        public string Nome { get; set; } = "";
        public string Caminho { get; set; } = "";
        public long TamanhoBytes { get; set; }
    }

    /// <summary>
    /// Cópias de segurança locais do banco. A cópia é feita com VACUUM INTO, que gera um arquivo
    /// consistente mesmo com o app aberto (copiar o .db direto com WAL ativo pode gerar cópia corrompida).
    /// </summary>
    public static class Backup
    {
        const string Prefixo = "acai-";
        const string Extensao = ".db";

        /// <summary>Cria uma cópia verificada em pasta e mantém só as `manter` mais recentes.</summary>
        public static string CriarLocal(SqliteConnection c, string pasta, int manter)
        {
            Directory.CreateDirectory(pasta);
            var nome = Prefixo + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + Extensao;
            var destino = Path.Combine(pasta, nome);
            var temporario = destino + ".parcial";
            if (File.Exists(temporario)) File.Delete(temporario);

            Sql.Executar(c, "VACUUM INTO $destino", ("$destino", temporario));
            try
            {
                Verificar(temporario);
            }
            catch
            {
                try { File.Delete(temporario); } catch { /* melhor esforço */ }
                throw;
            }
            // Só ganha o nome definitivo depois de verificado: um arquivo acai-*.db na pasta
            // é sempre uma cópia íntegra.
            File.Move(temporario, destino);
            Podar(pasta, manter);
            return destino;
        }

        /// <summary>Abre a cópia só para leitura e roda a checagem de integridade do SQLite.</summary>
        public static void Verificar(string caminho)
        {
            var texto = new SqliteConnectionStringBuilder
            {
                DataSource = caminho,
                Mode = SqliteOpenMode.ReadOnly,
                Pooling = false,
            }.ToString();
            using var copia = new SqliteConnection(texto);
            copia.Open();
            var resultado = (string?)Sql.Escalar(copia, "PRAGMA integrity_check");
            if (resultado != "ok")
                throw new ErroValidacao($"A cópia de segurança falhou na verificação: {resultado}");
        }

        /// <summary>Backups locais, do mais recente para o mais antigo.</summary>
        public static List<ArquivoBackup> ListarLocais(string pasta)
        {
            if (!Directory.Exists(pasta)) return new List<ArquivoBackup>();
            return new DirectoryInfo(pasta).GetFiles(Prefixo + "*" + Extensao)
                // GetFiles com "*.db" também casa "*.dbx" em nomes curtos 8.3: confere de novo.
                .Where(f => f.Name.StartsWith(Prefixo, StringComparison.Ordinal) && f.Name.EndsWith(Extensao, StringComparison.Ordinal))
                .Select(f => new ArquivoBackup { Nome = f.Name, Caminho = f.FullName, TamanhoBytes = f.Length })
                // O nome tem data e hora com zeros à esquerda: ordem alfabética = cronológica.
                .OrderByDescending(a => a.Nome, StringComparer.Ordinal)
                .ToList();
        }

        static void Podar(string pasta, int manter)
        {
            foreach (var antigo in ListarLocais(pasta).Skip(manter))
                File.Delete(antigo.Caminho);
        }
    }
}
