using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using AcaiEstoque.Nucleo;
using AcaiEstoque.Telas;

namespace AcaiEstoque.Demonstracao
{
    /// <summary>
    /// Usa o app devagar, à vista de quem assiste: a faixa de baixo diz o que está sendo feito e, depois de
    /// cada passo, confere no banco se deu certo. Os testes automáticos equivalentes estão em UsoDasTelasTestes.
    /// </summary>
    internal sealed class Roteiro
    {
        const string Taca = "Taça de demonstração";

        readonly Servico servico;
        readonly string? resultado;
        readonly bool ensaio;
        readonly Form faixa;
        readonly Label texto, placar;
        int certos, errados;
        bool terminou;

        public Form Janela { get; }
        public bool TudoCerto => terminou && errados == 0;

        public Roteiro(Servico servico, string? resultado, bool ensaio)
        {
            this.servico = servico;
            this.resultado = resultado;
            this.ensaio = ensaio;

            var tela = Screen.PrimaryScreen.WorkingArea;
            if (ensaio) tela.X -= 20_000;
            var altura = Ui.Px(74);
            Janela = new FormPrincipal(servico)
            {
                Text = "DEMONSTRAÇÃO com dados fictícios",
                WindowState = FormWindowState.Normal,
                StartPosition = FormStartPosition.Manual,
                Bounds = new Rectangle(tela.X, tela.Y, tela.Width, tela.Height - altura),
            };
            faixa = new Form
            {
                FormBorderStyle = FormBorderStyle.None,
                ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual,
                BackColor = Color.FromArgb(35, 35, 40),
                Bounds = new Rectangle(tela.X, tela.Bottom - altura, tela.Width, altura),
            };
            texto = new Label { Dock = DockStyle.Fill, ForeColor = Color.White, Font = Ui.Subtitulo, TextAlign = ContentAlignment.MiddleLeft, Padding = Ui.Pad(16, 0, 0, 0) };
            placar = new Label { Dock = DockStyle.Right, Width = Ui.Px(170), ForeColor = Color.LightGreen, Font = Ui.Subtitulo, TextAlign = ContentAlignment.MiddleCenter };
            faixa.Controls.Add(texto);
            faixa.Controls.Add(placar);

            Janela.Shown += async (s, e) =>
            {
                faixa.Show(Janela);
                Janela.Activate();
                await Rodar();
            };
        }

        async Task Rodar()
        {
            try
            {
                await Passos();
                terminou = true;
            }
            catch (Exception e)
            {
                // Fechar a janela no meio também cai aqui: não há mais nada para mostrar.
                if (Janela.IsDisposed) return;
                Marcar("a demonstração parou: " + e.Message, false);
            }
            Anotar($"Demonstração: {certos} certo(s), {errados} erro(s)");
            texto.ForeColor = TudoCerto ? Color.LightGreen : Color.Salmon;
            texto.Text = TudoCerto
                ? $"Terminou: {certos} de {certos} conferências certas. Agora pode mexer à vontade; ao fechar, tudo é apagado."
                : $"Terminou com {errados} erro(s).";
            if (ensaio) Janela.Close();
        }

        async Task Passos()
        {
            await Dizer("Demonstração automática, com uma loja fictícia. Espere terminar antes de mexer.", 4_000);

            await Dizer("1. Produtos: cadastrar um produto novo");
            await Clicar("Produtos");
            await Clicar("Novo produto");
            await Digitar(Campo<TextBox>("Nome"), Taca);
            Achar<RadioButton>("Por unidade").Checked = true;
            await Digitar(Campo<TextBox>("Preço por unidade (R$)"), "10,00");
            await Digitar(Campo<TextBox>("Avisar quando o estoque chegar a (un)"), "5");
            await Clicar("Salvar");
            await Conferir("Produto salvo: R$ 10,00 por unidade", () => Produto.PrecoCentavos == 1_000 && Produto.EstoqueMinimo == 5);

            await Dizer("2. Estoque: dar entrada de 20 unidades");
            await Clicar("Estoque");
            var produtos = Campo<ComboBox>("Produto");
            produtos.SelectedItem = produtos.Items.Cast<object>().First(o => o.ToString().StartsWith(Taca, StringComparison.Ordinal));
            await Digitar(Campo<TextBox>("Quantidade (un)"), "20");
            await Clicar("Lançar");
            await Conferir("Entrada lançada: o estoque foi de 0 para 20", () => Produto.Saldo == 20);

            await Dizer("Estoque: registrar a perda de 2 unidades");
            Achar<RadioButton>("Perda").Checked = true;
            await Digitar(Campo<TextBox>("Quantidade (un)"), "2");
            await Digitar(Campo<TextBox>("Observação (opcional)"), "Caiu no chão");
            await Clicar("Lançar");
            await Conferir("Perda lançada: o estoque foi de 20 para 18", () => Produto.Saldo == 18);

            await Dizer("3. Caixa: vender 2 unidades e receber R$ 50,00 em dinheiro");
            await Clicar("Caixa");
            await PorNaVenda("2");
            await Digitar(Campo<TextBox>("Dinheiro recebido"), "50,00");
            await Pausa(900);
            await Clicar("Finalizar venda (F10)");
            await Conferir("Venda de R$ 20,00 com troco de R$ 30,00; estoque de 18 para 16",
                () => Produto.Saldo == 16 && Aviso.Contains("TROCO: " + Formato.Reais(3_000)));

            await Dizer("Caixa: cancelar essa venda");
            var venda = servico.ComBanco(c => Caixas.Vendas(c, CaixaAberto!.Id)).Max(v => v.Id);
            var linha = Lista.Items.Cast<ListViewItem>().Single(i => i.Tag is VendaResumo v && v.Id == venda);
            linha.Selected = true;
            linha.EnsureVisible();
            await Pausa(700);
            await Clicar("Cancelar venda");
            var dialogo = await Dialogo();
            await Digitar(Visiveis(dialogo).OfType<TextBox>().Single(), "Cliente desistiu");
            await Clicar("Cancelar venda", dialogo);
            await Conferir("Venda cancelada: os 2 itens voltaram, estoque 18",
                () => Produto.Saldo == 18 && servico.ComBanco(c => Caixas.Vendas(c, CaixaAberto!.Id)).Single(v => v.Id == venda).Cancelada);

            await Dizer("4. Venda passada: lançar hoje uma venda de ontem, com 3 unidades");
            await Clicar("Venda passada");
            var quando = Visiveis(Janela).OfType<DateTimePicker>().Single().Value;
            await PorNaVenda("3");
            await Clicar("Pix");
            await Conferir("Venda entrou no dia de ontem e baixou o estoque de 18 para 15",
                () => Produto.Saldo == 15 && servico.ComBanco(c => Caixas.VendasNoDia(c, quando)).Count(v => v.Passada && v.TotalCentavos == 3_000) == 1);
            await Clicar("Voltar para hoje");

            await Dizer("5. Relatórios: passando pelas quatro listas");
            await Clicar("Relatórios");
            foreach (var (secao, coluna) in new[]
            {
                ("Vendas por dia", "Dia"), ("Caixas", "Aberto em"), ("Estoque baixo", "Saldo agora"), ("Mais vendidos", "Produto"),
            })
            {
                await Clicar(secao);
                await Pausa(1_300);
                await Conferir($"\"{secao}\" abriu com dados",
                    () => Lista.Items.Count > 0 && Lista.Columns.Cast<ColumnHeader>().Any(c => c.Text == coluna), 700);
            }

            await Dizer("Relatórios: salvar a planilha dos mais vendidos");
            var planilha = Path.Combine(servico.PastaDados, "planilha.csv");
            Visiveis(Janela).OfType<PaginaRelatorios>().Single().SalvarPlanilha(planilha);
            await Conferir("Planilha salva com todas as linhas da lista", () => File.ReadAllLines(planilha).Length == Lista.Items.Count + 1);

            await Dizer("6. Backup: fazer uma cópia local e verificar");
            await Clicar("Backup");
            await Clicar("Fazer cópia local agora");
            for (var i = 0; i < 50 && !Aviso.Contains("verificada"); i++) await Task.Delay(100);
            await Conferir("Cópia criada e verificada",
                () => Aviso.Contains("verificada") && Directory.GetFiles(servico.PastaBackups, "acai-*.db").Length == 1);

            await Dizer("7. Caixa: fechar, conferindo o dinheiro da gaveta");
            await Clicar("Caixa");
            var esperado = servico.ComBanco(c => Caixas.Resumo(c, CaixaAberto!.Id)).DinheiroEsperadoCentavos;
            await Clicar("Fechar caixa");
            dialogo = await Dialogo();
            await Pausa(1_500);
            await Digitar(Campo<TextBox>("Dinheiro contado na gaveta (R$)", dialogo), Formato.CentavosParaCampo(esperado));
            await Pausa(1_200);
            await Clicar("Fechar caixa", dialogo);
            await Conferir("Caixa fechado e o dinheiro bateu", () => CaixaAberto == null && Aviso.Contains(FormFechamento.TextoDiferenca(0)));

            await Dizer("Caixa: abrir de novo com R$ 150,00 de troco");
            await Digitar(Campo<TextBox>("Fundo de troco (R$)"), "150,00");
            await Clicar("Abrir caixa");
            await Conferir("Caixa aberto com R$ 150,00", () => CaixaAberto?.AberturaCentavos == 15_000);
        }

        async Task PorNaVenda(string quantidade)
        {
            await Digitar(Campo<ComboBox>("Produto ou código (F2)"), Taca);
            await Digitar(Campo<TextBox>("Peso (kg)"), quantidade);
            await Clicar("Adicionar");
        }

        // ---------------- O que está no banco e na tela ----------------

        Produto Produto => servico.ComBanco(c => Produtos.Listar(c, false)).Single(p => p.Nome == Taca);
        Caixa? CaixaAberto => servico.ComBanco(Caixas.Aberto);
        ListView Lista => Visiveis(Janela).OfType<ListView>().Last();
        string Aviso => Visiveis(Janela).OfType<Aviso>().SingleOrDefault()?.Text ?? "";

        static IEnumerable<Control> Visiveis(Control pai) =>
            pai.Controls.Cast<Control>().Where(c => c.Visible).SelectMany(c => new[] { c }.Concat(Visiveis(c)));

        T Achar<T>(string rotulo, Control? pai = null) where T : Control =>
            Visiveis(pai ?? Janela).OfType<T>().FirstOrDefault(c => c.Text == rotulo)
            ?? throw new InvalidOperationException($"\"{rotulo}\" não está na tela");

        T Campo<T>(string rotulo, Control? pai = null) where T : Control =>
            Achar<Label>(rotulo, pai).Parent.Controls.OfType<T>().Single();

        async Task<Form> Dialogo()
        {
            for (var i = 0; i < 50; i++)
            {
                var aberto = Application.OpenForms.Cast<Form>().FirstOrDefault(f => f != Janela && f != faixa);
                if (aberto != null) return aberto;
                await Task.Delay(100);
            }
            throw new InvalidOperationException("a janela de confirmação não abriu");
        }

        // ---------------- Ações, no ritmo de quem assiste ----------------

        Task Pausa(int ms) => Task.Delay(ensaio ? Math.Min(ms, 50) : ms);

        async Task Dizer(string frase, int ms = 1_800)
        {
            texto.ForeColor = Color.White;
            texto.Text = frase;
            await Pausa(ms);
        }

        async Task Clicar(string rotulo, Control? pai = null)
        {
            var botao = Achar<Button>(rotulo, pai);
            if (!botao.Enabled) throw new InvalidOperationException($"o botão \"{rotulo}\" está desabilitado");
            var (fundo, cor) = (botao.BackColor, botao.ForeColor);
            (botao.BackColor, botao.ForeColor) = (Color.Gold, Color.Black);
            await Pausa(650);
            (botao.BackColor, botao.ForeColor) = (fundo, cor);
            // Por mensagem: se o clique abrir um diálogo, o roteiro continua rodando.
            botao.BeginInvoke(new Action(botao.PerformClick));
            await Pausa(700);
        }

        async Task Digitar(Control campo, string valor)
        {
            campo.Focus();
            if (campo is ComboBox || ensaio) campo.Text = valor;
            else
            {
                campo.Text = "";
                foreach (var letra in valor)
                {
                    campo.Text += letra;
                    await Task.Delay(55);
                }
            }
            await Pausa(500);
        }

        async Task Conferir(string oque, Func<bool> certo, int ms = 2_600)
        {
            Marcar(oque, certo());
            await Pausa(ms);
        }

        void Marcar(string oque, bool certo)
        {
            if (certo) certos++;
            else errados++;
            texto.ForeColor = certo ? Color.LightGreen : Color.Salmon;
            texto.Text = (certo ? "✔  " : "✘  ERRO: ") + oque;
            placar.Text = $"✔ {certos}" + (errados > 0 ? $"   ✘ {errados}" : "");
            Anotar((certo ? "OK    " : "ERRO  ") + oque);
        }

        void Anotar(string linha)
        {
            if (resultado != null) File.AppendAllText(resultado, linha + Environment.NewLine);
        }
    }
}
