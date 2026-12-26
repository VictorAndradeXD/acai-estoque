using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using AcaiEstoque.Nucleo;
using AcaiEstoque.Telas;

namespace AcaiEstoque
{
    internal static class Program
    {
        /// <summary>Marca que o app está aberto: abrir de novo só traz a janela existente para a frente.</summary>
        const string NomeMutex = "AcaiEstoqueAberto";

        [STAThread]
        static int Main(string[] args)
        {
            // Chamado pelo instalador de uma loja: grava as credenciais da nuvem cifradas e sai, sem janela.
            if (args.Length == 2 && args[0] == "--importar-nuvem")
                return ImportarNuvem(args[1]);

            Abrir();
            return 0;
        }

        static string PastaDados()
        {
            // ACAI_PASTA_DADOS permite desenvolver/testar sem tocar nos dados reais da loja.
            var pasta = Environment.GetEnvironmentVariable("ACAI_PASTA_DADOS");
            return string.IsNullOrWhiteSpace(pasta) ? Servico.PastaPadrao : pasta!;
        }

        static int ImportarNuvem(string arquivo)
        {
            try
            {
                Nucleo.Nuvem.Configuracao.Importar(PastaDados(), arquivo);
                return 0;
            }
            catch (Exception e)
            {
                MessageBox.Show("Não foi possível salvar o backup na nuvem:\n\n" + Mensagens.De(e) +
                                "\n\nConfigure depois pela tela Backup.", "Açaí Estoque",
                                MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return 1;
            }
        }

        static void Abrir()
        {
            using var mutex = new Mutex(true, NomeMutex, out var primeiraInstancia);
            if (!primeiraInstancia)
            {
                TrazerInstanciaAbertaParaFrente();
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => MostrarErro(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                if (e.ExceptionObject is Exception ex) MostrarErro(ex);
            };

            using (var g = Graphics.FromHwnd(IntPtr.Zero)) Ui.Escala = g.DpiX / 96f;

            var pasta = PastaDados();
            Servico servico;
            try
            {
                servico = new Servico(pasta);
            }
            catch (Exception e)
            {
                MessageBox.Show("Não foi possível abrir o banco de dados.\n\n" + Mensagens.De(e) +
                                "\n\nPasta: " + pasta, "Açaí Estoque", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            using (servico)
                Application.Run(new FormPrincipal(servico));
        }

        static void MostrarErro(Exception e) =>
            MessageBox.Show(Mensagens.De(e), "Açaí Estoque", MessageBoxButtons.OK, MessageBoxIcon.Error);

        static void TrazerInstanciaAbertaParaFrente()
        {
            var atual = Process.GetCurrentProcess();
            var outra = Process.GetProcessesByName(atual.ProcessName).FirstOrDefault(p => p.Id != atual.Id);
            var janela = outra?.MainWindowHandle ?? IntPtr.Zero;
            if (janela == IntPtr.Zero) return;
            if (IsIconic(janela)) ShowWindow(janela, 9 /* SW_RESTORE */);
            SetForegroundWindow(janela);
        }

        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hWnd);
    }
}
