using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using AcaiEstoque.Telas;
using Microsoft.Data.Sqlite;

namespace AcaiEstoque.Demonstracao
{
    internal static class Programa
    {
        // Uma pasta só, sempre a mesma e apagada no começo e no fim: rodar várias vezes não acumula nada no disco.
        static readonly string Pasta = Path.Combine(Path.GetTempPath(), "acai-demonstracao");

        /// <summary>
        /// Uso: AcaiEstoque.Demonstracao.exe [arquivo de resultado] [--ensaio]
        /// O ensaio roda rápido, fora da tela, e fecha sozinho. Código de saída: 0 se tudo deu certo.
        /// </summary>
        [STAThread]
        static int Main(string[] args)
        {
            using var mutex = new Mutex(true, "AcaiEstoqueDemonstracao", out var primeira);
            if (!primeira) return 2;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero)) Ui.Escala = g.DpiX / 96f;
            Apagar();
            try
            {
                Directory.CreateDirectory(Pasta);
                LojaFicticia.Criar(Pasta);
                using var servico = new Servico(Pasta);
                var roteiro = new Roteiro(servico, args.Length > 0 ? args[0] : null, ensaio: Array.IndexOf(args, "--ensaio") >= 0);
                Application.Run(roteiro.Janela);
                return roteiro.TudoCerto ? 0 : 1;
            }
            finally
            {
                Apagar();
            }
        }

        static void Apagar()
        {
            SqliteConnection.ClearAllPools();
            // O antivírus às vezes segura um arquivo por um instante.
            for (var tentativa = 0; Directory.Exists(Pasta) && tentativa < 20; tentativa++)
            {
                try { Directory.Delete(Pasta, true); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(100); }
            }
        }
    }
}
