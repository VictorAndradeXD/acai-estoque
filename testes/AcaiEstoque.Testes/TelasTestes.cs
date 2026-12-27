using System;
using System.Collections.Generic;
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
    /// <summary>
    /// Regressão: até a 0.5.1, "Crédito", "Limpar venda" e o rótulo do produto apareciam cortados no
    /// Caixa em janelas estreitas. Abre a janela de verdade no tamanho mínimo e procura o que passa da borda.
    /// </summary>
    public class TelasTestes
    {
        [Theory]
        [InlineData("Caixa")]
        [InlineData("Produtos")]
        [InlineData("Estoque")]
        [InlineData("Relatórios")]
        [InlineData("Backup")]
        public void Nada_aparece_cortado_na_janela_minima(string pagina) => NaJanelaMinima((janela, _) =>
        {
            Clicar(janela, pagina);
            Assert.Empty(Cortados(janela));
        });

        [Fact]
        public void Caixa_com_venda_em_andamento_nao_corta_nada() => NaJanelaMinima((janela, _) =>
        {
            AdicionarItem(janela);
            // O maior texto que esse rótulo mostra (produto vendido por unidade).
            Achar<Label>(janela, "Peso (kg)").Text = "Quantidade (un)";
            Application.DoEvents();
            Assert.Empty(Cortados(janela));
        });

        [Fact]
        public void Venda_passada_nao_corta_nada() => NaJanelaMinima((janela, _) =>
        {
            Clicar(janela, "Venda passada");
            AdicionarItem(janela);
            Assert.Empty(Cortados(janela));
        });

        [Fact]
        public void O_detector_encontra_um_botao_cortado() => EmThreadDeTela(() =>
        {
            // Sem isto, um detector quebrado deixaria todos os testes acima verdes.
            using var janela = new Form { ClientSize = new Size(200, 100), StartPosition = FormStartPosition.Manual, Location = ForaDaTela };
            janela.Controls.Add(new Button { Text = "Inteiro", Bounds = new Rectangle(10, 10, 80, 30) });
            janela.Controls.Add(new Button { Text = "Cortado", Bounds = new Rectangle(150, 10, 80, 30) });
            janela.Show();
            Assert.Equal(new[] { "Cortado" }, Cortados(janela));
        });

        static readonly Point ForaDaTela = new Point(-20_000, 0);

        static void NaJanelaMinima(Action<Form, Servico> teste) => EmThreadDeTela(() =>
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
        static void EmThreadDeTela(Action corpo)
        {
            Exception? erro = null;
            var thread = new Thread(() =>
            {
                try { corpo(); }
                catch (Exception e) { erro = e; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (erro != null) ExceptionDispatchInfo.Capture(erro).Throw();
        }

        static IEnumerable<Control> Visiveis(Control pai) =>
            pai.Controls.Cast<Control>().Where(c => c.Visible).SelectMany(c => new[] { c }.Concat(Visiveis(c)));

        static T Achar<T>(Control pai, string texto) where T : Control =>
            Visiveis(pai).OfType<T>().First(c => c.Text == texto);

        static void Clicar(Control janela, string botao)
        {
            Achar<Button>(janela, botao).PerformClick();
            Application.DoEvents();
        }

        /// <summary>29,9 kg de açaí: um total alto, para os valores ocuparem bastante espaço.</summary>
        static void AdicionarItem(Control janela)
        {
            Visiveis(janela).OfType<ComboBox>().First().Text = ProdutosTestes.AcaiKg().Nome;
            Achar<Label>(janela, "Peso (kg)").Parent.Controls.OfType<TextBox>().Single().Text = "29,900";
            Clicar(janela, "Adicionar");
            Assert.Contains(Visiveis(janela).OfType<Label>(), l => l.Text == Formato.Reais(179_101));
        }

        /// <summary>Textos dos controles visíveis que passam da borda de algum painel que os contém.</summary>
        static List<string> Cortados(Control janela) =>
            Visiveis(janela)
                .Where(c => c is ButtonBase || c is Label || c is TextBox || c is ComboBox || c is DateTimePicker)
                .Where(c => c.Width > 0 && c.Height > 0)
                .Where(c =>
                {
                    var area = c.Parent.RectangleToScreen(c.Bounds);
                    for (var pai = c.Parent; pai != null; pai = pai.Parent)
                        if (!pai.RectangleToScreen(pai.ClientRectangle).Contains(area)) return true;
                    return false;
                })
                .Select(c => c.Text)
                .ToList();
    }
}