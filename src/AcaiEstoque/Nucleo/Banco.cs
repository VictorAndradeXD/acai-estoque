using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.Data.Sqlite;

namespace AcaiEstoque.Nucleo
{
    /// <summary>
    /// Banco SQLite: abertura, configuração e migrações.
    /// O arquivo e o schema são os mesmos da versão anterior (Tauri), então os dados da loja seguem.
    /// </summary>
    public static class Banco
    {
        /// <summary>
        /// Migrações em ordem (embutidas no .exe). A posição + 1 é a versão gravada em PRAGMA user_version.
        /// Nunca altere uma migração já publicada: crie a próxima (004_...sql).
        /// </summary>
        internal static readonly string[] Migracoes = CarregarMigracoes();

        static string[] CarregarMigracoes()
        {
            var assembly = Assembly.GetExecutingAssembly();
            return assembly.GetManifestResourceNames()
                .Where(n => n.StartsWith("Migracoes.") && n.EndsWith(".sql"))
                .OrderBy(n => n, System.StringComparer.Ordinal)
                .Select(n =>
                {
                    using var s = assembly.GetManifestResourceStream(n)!;
                    using var leitor = new StreamReader(s);
                    return leitor.ReadToEnd();
                })
                .ToArray();
        }

        static SqliteConnection Conectar(string caminho)
        {
            var texto = new SqliteConnectionStringBuilder
            {
                DataSource = caminho,
                Pooling = false,
            }.ToString();
            var conn = new SqliteConnection(texto);
            conn.Open();
            return conn;
        }

        /// <summary>Abre (ou cria) o banco e aplica as migrações pendentes.</summary>
        public static SqliteConnection Abrir(string caminho)
        {
            var conn = Conectar(caminho);
            Configurar(conn);
            Migrar(conn);
            return conn;
        }

        /// <summary>
        /// Como Abrir, mas antes de migrar um banco que já tem dados (primeira abertura depois de
        /// instalar uma versão nova) guarda uma cópia em pastaBackups.
        /// </summary>
        public static SqliteConnection AbrirComBackupAntesDeMigrar(string caminho, string pastaBackups, int manterBackups)
        {
            var conn = Conectar(caminho);
            Configurar(conn);
            if (DeveCopiarAntesDeMigrar(VersaoSchema(conn), Migracoes.Length))
                Backup.CriarLocal(conn, pastaBackups, manterBackups);
            Migrar(conn);
            return conn;
        }

        /// <summary>Banco em memória, para testes.</summary>
        public static SqliteConnection AbrirEmMemoria()
        {
            var conn = Conectar(":memory:");
            Configurar(conn);
            Migrar(conn);
            return conn;
        }

        /// <summary>Banco com dados (schema &gt; 0) e migração pendente: é uma atualização do app.</summary>
        internal static bool DeveCopiarAntesDeMigrar(long atual, long total) => atual > 0 && atual < total;

        static void Configurar(SqliteConnection c)
        {
            // WAL: leituras não bloqueiam escrita e o arquivo resiste melhor a falhas.
            Sql.Escalar(c, "PRAGMA journal_mode = WAL");
            // FULL: cada venda confirmada sobrevive a uma queda de energia.
            Sql.Executar(c, "PRAGMA synchronous = FULL");
            Sql.Executar(c, "PRAGMA foreign_keys = ON");
            Sql.Executar(c, "PRAGMA busy_timeout = 5000");
        }

        internal static void Migrar(SqliteConnection c)
        {
            var atual = VersaoSchema(c);
            var total = Migracoes.Length;
            if (atual > total)
                throw new ErroValidacao(
                    $"O banco de dados é de uma versão mais nova do aplicativo (schema {atual}, " +
                    $"este aplicativo conhece até {total}). Atualize o aplicativo.");

            for (var i = (int)atual; i < total; i++)
            {
                var versao = i + 1;
                Sql.EmTransacao(c, () =>
                {
                    Sql.Executar(c, Migracoes[i]);
                    Sql.Executar(c, $"PRAGMA user_version = {versao}");
                    return 0;
                });
            }
        }

        public static long VersaoSchema(SqliteConnection c) => (long)Sql.Escalar(c, "PRAGMA user_version")!;
    }
}
