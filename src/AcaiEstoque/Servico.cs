using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AcaiEstoque.Nucleo;
using AcaiEstoque.Nucleo.Nuvem;
using Microsoft.Data.Sqlite;

namespace AcaiEstoque
{
    /// <summary>
    /// Estado do app: uma única conexão com o banco (só um computador usa) e o envio para a nuvem.
    /// </summary>
    public sealed class Servico : IDisposable
    {
        /// <summary>Quantos backups locais manter na pasta.</summary>
        public const int BackupsLocais = 30;

        /// <summary>
        /// %APPDATA%\dev.victorandrade.acaiestoque: a mesma pasta da versão anterior,
        /// então banco, backups e nuvem.json continuam onde estavam.
        /// </summary>
        public static string PastaPadrao => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "dev.victorandrade.acaiestoque");

        readonly SqliteConnection conn;
        readonly object trava = new object();
        int enviando;

        public string PastaDados { get; }
        public string PastaBackups => Path.Combine(PastaDados, "backups");

        /// <summary>A situação do backup na nuvem mudou (começou ou terminou um envio, mudou a configuração).</summary>
        public event Action? NuvemMudou;

        public Servico(string pastaDados)
        {
            PastaDados = pastaDados;
            Directory.CreateDirectory(pastaDados);
            conn = Banco.AbrirComBackupAntesDeMigrar(Path.Combine(pastaDados, "acai.db"), PastaBackups, BackupsLocais);
        }

        /// <summary>Acesso exclusivo ao banco (a tela e o envio em segundo plano usam a mesma conexão).</summary>
        public T ComBanco<T>(Func<SqliteConnection, T> f)
        {
            lock (trava) return f(conn);
        }

        public void ComBanco(Action<SqliteConnection> f)
        {
            lock (trava) f(conn);
        }

        public long VersaoSchema => ComBanco(Banco.VersaoSchema);

        public string CriarBackupLocal() => ComBanco(c => Backup.CriarLocal(c, PastaBackups, BackupsLocais));

        public bool Enviando => Volatile.Read(ref enviando) == 1;

        public Situacao SituacaoNuvem()
        {
            // Só a existência do arquivo: se a chave não puder ser decifrada, o envio falha e registra o motivo.
            var configurado = Configuracao.Existe(PastaDados);
            var s = ComBanco(c => HistoricoEnvios.Consultar(c, configurado, DateTime.UtcNow));
            s.Enviando = Enviando;
            return s;
        }

        public void AvisarNuvemMudou() => NuvemMudou?.Invoke();

        /// <summary>
        /// Faz um backup local verificado, compacta, envia e registra o resultado no histórico.
        /// O trabalho pesado roda fora da thread da janela; chame da tela (thread da interface).
        /// </summary>
        public async Task EnviarAgoraAsync()
        {
            if (!Configuracao.Existe(PastaDados))
                throw new ErroValidacao("Configure o Cloudflare R2 primeiro.");
            if (Interlocked.Exchange(ref enviando, 1) == 1)
                throw new ErroValidacao("Já tem um envio em andamento.");
            AvisarNuvemMudou();

            Exception? falha = null;
            string? objeto = null;
            long tamanho = 0;
            try
            {
                var config = Configuracao.Carregar(PastaDados)
                    ?? throw new ErroValidacao("Configure o Cloudflare R2 primeiro.");
                var (arquivo, dados) = await Task.Run(() =>
                {
                    var a = CriarBackupLocal();
                    return (a, Envio.Compactar(a));
                });
                objeto = Envio.NomeObjeto(arquivo);
                await Envio.EnviarAsync(config, objeto, dados);
                tamanho = dados.Length;
            }
            catch (Exception e)
            {
                falha = e;
            }

            try
            {
                var erro = falha == null ? null : Mensagens.De(falha);
                ComBanco(c => HistoricoEnvios.Registrar(c, DateTime.UtcNow, falha == null ? objeto : null,
                    falha == null ? tamanho : (long?)null, erro));
            }
            finally
            {
                Volatile.Write(ref enviando, 0);
                AvisarNuvemMudou();
            }
            if (falha != null) throw new ErroValidacao(Mensagens.De(falha));
        }

        public void Dispose()
        {
            lock (trava) conn.Dispose();
        }
    }
}
