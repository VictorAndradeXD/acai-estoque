using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows.Forms;
using AcaiEstoque.Nucleo;
using AcaiEstoque.Telas;
using Xunit;

namespace AcaiEstoque.Testes
{
    /// <summary>As janelas abertas são uma lista única do processo: os testes de tela rodam um de cada vez.</summary>
    [CollectionDefinition("Telas")]
    public class ColecaoTelas { }

    /// <summary>Abre a janela do app fora da área visível e usa os controles como a pessoa usaria.</summary>
    internal static class Janela
    {
        internal static readonly Point ForaDaTela = new Point(-20_000, 0);

        /// <summary>Janela no tamanho mínimo, com um produto por peso cadastrado e o caixa aberto com R$ 150,00.</summary>
        internal static void NaJanelaMinima(Action<Form, Servico> teste) => EmThreadDeTela(() =>
        {
            using var pasta = new PastaTemporaria();
            using var servico = new Servico(pasta.Caminho);
            servico.ComBanco(c =>
            {
                Produtos.Salvar(c, ProdutosTestes.AcaiKg());
                Caixas.Abrir(c, 15_000);
            });
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) Ui.Escala = g.DpiX / 96f;
            using var janela = new FormPrincipal(servico)
            {
                WindowState = FormWindowState.Normal,
                StartPosition = FormStartPosition.Manual,
                Location = ForaDaTela,
                ShowInTaskbar = false,
            };
            janela.Size = janela.MinimumSize;
            janela.Show();
            Application.DoEvents();
            Assert.Equal(janela.MinimumSize, janela.Size);
            teste(janela, servico);
        });

        /// <summary>O WinForms exige uma thread STA, e o xUnit usa MTA.</summary>
        internal static void EmThreadDeTela(Action corpo)
        {
            Exception? erro = null;
            var thread = new Thread(() =>
            {
                // Sem Application.Run, o DoEvents descarta o contexto criado pelo WinForms e o que vem
                // depois de um await voltaria fora da thread da tela. Este fica até o fim do teste.
                WindowsFormsSynchronizationContext.AutoInstall = false;
                using var contexto = new WindowsFormsSynchronizationContext();
                SynchronizationContext.SetSynchronizationContext(contexto);
                try { corpo(); }
                catch (Exception e) { erro = e; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (erro != null) ExceptionDispatchInfo.Capture(erro).Throw();
        }

        internal static IEnumerable<Control> Visiveis(Control pai) =>
            pai.Controls.Cast<Control>().Where(c => c.Visible).SelectMany(c => new[] { c }.Concat(Visiveis(c)));

        internal static T Achar<T>(Control pai, string texto) where T : Control =>
            Visiveis(pai).OfType<T>().FirstOrDefault(c => c.Text == texto)
            ?? throw new InvalidOperationException($"{typeof(T).Name} \"{texto}\" não está na tela.");

        /// <summary>O campo que fica embaixo de um rótulo (ver Ui.ComRotulo).</summary>
        internal static T Campo<T>(Control pai, string rotulo) where T : Control =>
            Achar<Label>(pai, rotulo).Parent.Controls.OfType<T>().Single();

        internal static void Clicar(Control pai, string botao)
        {
            var b = Achar<Button>(pai, botao);
            Assert.True(b.Enabled, $"O botão \"{botao}\" está desabilitado.");
            b.PerformClick();
            Application.DoEvents();
        }

        /// <summary>Clica em um botão que abre um diálogo, e responde o diálogo.</summary>
        internal static void ClicarEResponder(Control pai, string botao, Action<Form> responder)
        {
            // O clique só volta quando o diálogo fecha: quem responde é um timer, que roda dentro dele.
            Exception? erro = null;
            var respondeu = false;
            var antes = Application.OpenForms.Cast<Form>().ToList();
            using var timer = new System.Windows.Forms.Timer { Interval = 20 };
            timer.Tick += (s, e) =>
            {
                var dialogo = Application.OpenForms.Cast<Form>().Except(antes).FirstOrDefault();
                if (dialogo == null) return;
                timer.Stop();
                respondeu = true;
                try { responder(dialogo); }
                catch (Exception x) { erro = x; }
                // Se a resposta não fechou o diálogo, fecha aqui: o teste falha em vez de travar.
                if (dialogo.Visible && dialogo.DialogResult == DialogResult.None)
                {
                    erro ??= new InvalidOperationException($"O diálogo \"{dialogo.Text}\" não fechou.");
                    dialogo.DialogResult = DialogResult.Cancel;
                }
            };
            timer.Start();
            Clicar(pai, botao);
            if (erro != null) ExceptionDispatchInfo.Capture(erro).Throw();
            Assert.True(respondeu, $"\"{botao}\" não abriu nenhum diálogo.");
        }

        internal static void Esperar(Func<bool> pronto, string oque)
        {
            var relogio = Stopwatch.StartNew();
            while (!pronto())
            {
                Assert.True(relogio.Elapsed < TimeSpan.FromSeconds(15), "Demorou demais: " + oque);
                Application.DoEvents();
                Thread.Sleep(10);
            }
        }

        /// <summary>Texto da faixa verde ou vermelha no alto da página.</summary>
        internal static string TextoDoAviso(Control janela) => Visiveis(janela).OfType<Aviso>().SingleOrDefault()?.Text ?? "";
    }
}