using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AcaiEstoque.Telas
{
    /// <summary>Cores, fontes e peças de tela reaproveitadas (mesma identidade visual da versão anterior).</summary>
    internal static class Ui
    {
        public static readonly Color Roxo = Color.FromArgb(0x4a, 0x1a, 0x5c);
        public static readonly Color RoxoEscuro = Color.FromArgb(0x32, 0x10, 0x40);
        public static readonly Color RoxoMenu = Color.FromArgb(0x5c, 0x2e, 0x6d);
        public static readonly Color RoxoClaro = Color.FromArgb(0xf4, 0xec, 0xf7);
        public static readonly Color RoxoBorda = Color.FromArgb(0xdc, 0xcb, 0xe3);
        public static readonly Color Texto = Color.FromArgb(0x1f, 0x17, 0x24);
        public static readonly Color TextoSuave = Color.FromArgb(0x6b, 0x5d, 0x72);
        public static readonly Color Fundo = Color.FromArgb(0xfa, 0xf8, 0xfb);
        public static readonly Color Verde = Color.FromArgb(0x1f, 0x7a, 0x3a);
        public static readonly Color VerdeClaro = Color.FromArgb(0xe6, 0xf4, 0xea);
        public static readonly Color Vermelho = Color.FromArgb(0xb3, 0x26, 0x1e);
        public static readonly Color VermelhoClaro = Color.FromArgb(0xfb, 0xe9, 0xe7);
        public static readonly Color Amarelo = Color.FromArgb(0x8a, 0x5a, 0x00);
        public static readonly Color AmareloClaro = Color.FromArgb(0xff, 0xf4, 0xd6);

        public static readonly Font Fonte = new Font("Segoe UI", 10f);
        public static readonly Font Negrito = new Font("Segoe UI Semibold", 10f);
        public static readonly Font Pequena = new Font("Segoe UI", 9f);
        public static readonly Font PequenaNegrito = new Font("Segoe UI Semibold", 9f);
        public static readonly Font Titulo = new Font("Segoe UI Semibold", 17f);
        public static readonly Font Subtitulo = new Font("Segoe UI Semibold", 12.5f);
        public static readonly Font Marca = new Font("Segoe UI", 19f, FontStyle.Bold);
        public static readonly Font Menu = new Font("Segoe UI", 11f);
        public static readonly Font MenuAtivo = new Font("Segoe UI Semibold", 11f);

        /// <summary>Escala da tela (1 = 100%, 1,25 = 125%...). Definida ao abrir o app.</summary>
        public static float Escala = 1f;

        public static int Px(int n) => (int)Math.Round(n * Escala);
        public static Padding Pad(int todos) => new Padding(Px(todos));
        public static Padding Pad(int esq, int cima, int dir, int baixo) => new Padding(Px(esq), Px(cima), Px(dir), Px(baixo));

        public static Label Rotulo(string texto, Font? fonte = null, Color? cor = null, int larguraMaxima = 0) => new Label
        {
            Text = texto,
            AutoSize = true,
            UseMnemonic = false, // "&" aparece como "&", não vira atalho de teclado
            Font = fonte ?? Fonte,
            ForeColor = cor ?? Texto,
            Margin = Pad(0, 0, 0, 4),
            MaximumSize = larguraMaxima > 0 ? new Size(Px(larguraMaxima), 0) : Size.Empty,
        };

        public static Button Botao(string texto, bool primario = false, bool pequeno = false)
        {
            var b = new Button
            {
                Text = texto,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlatStyle = FlatStyle.Flat,
                Font = primario ? Negrito : (pequeno ? Pequena : Fonte),
                BackColor = primario ? Roxo : Color.White,
                ForeColor = primario ? Color.White : Roxo,
                Padding = pequeno ? Pad(6, 1, 6, 1) : Pad(10, 4, 10, 4),
                Margin = Pad(6, 0, 0, 0),
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false,
            };
            b.FlatAppearance.BorderColor = primario ? Roxo : RoxoBorda;
            b.FlatAppearance.MouseOverBackColor = primario ? RoxoEscuro : RoxoClaro;
            b.FlatAppearance.MouseDownBackColor = primario ? RoxoEscuro : RoxoBorda;
            // Desabilitado, o texto escuro sobre roxo fica ilegível: clareia o botão.
            b.EnabledChanged += (s, e) =>
            {
                var fundo = !primario ? Color.White : b.Enabled ? Roxo : RoxoBorda;
                b.BackColor = fundo;
                b.FlatAppearance.BorderColor = primario ? fundo : RoxoBorda;
            };
            return b;
        }

        public static TextBox CaixaTexto(int maximo = 0) => new TextBox
        {
            Font = Fonte,
            MaxLength = maximo > 0 ? maximo : 32767,
            Margin = Pad(0),
        };

        public static RadioButton Opcao(string texto) => new RadioButton
        {
            Text = texto,
            AutoSize = true,
            Font = Fonte,
            Margin = Pad(0, 4, 18, 0),
        };

        public static CheckBox Marcador(string texto) => new CheckBox
        {
            Text = texto,
            AutoSize = true,
            Font = Fonte,
            Margin = Pad(0, 6, 12, 0),
        };

        /// <summary>Tabela de uma coluna que ocupa a largura e cresce com o conteúdo.</summary>
        public static TableLayoutPanel Coluna(params Control[] filhos)
        {
            var t = new TableLayoutPanel
            {
                ColumnCount = 1,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Fill,
                Margin = Pad(0),
                Padding = Pad(0),
            };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (var f in filhos) Adicionar(t, f);
            return t;
        }

        /// <summary>Acrescenta uma linha de altura automática numa Coluna.</summary>
        public static void Adicionar(TableLayoutPanel coluna, Control filho)
        {
            coluna.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            coluna.RowCount = coluna.RowStyles.Count;
            coluna.Controls.Add(filho, 0, coluna.RowCount - 1);
        }

        /// <summary>
        /// Campo de formulário: rótulo em cima, controle embaixo ocupando a largura.
        /// Painel de altura fixa (calculada uma vez pela fonte), e não um painel de tamanho automático:
        /// painéis automáticos aninhados fazem o WinForms recalcular a tela inteira a cada exibição,
        /// o que deixava a troca de abas lenta.
        /// </summary>
        public static Panel ComRotulo(string rotulo, Control campo, out Label label)
        {
            label = Rotulo(rotulo, Negrito);
            label.Location = Point.Empty;
            var alturaRotulo = label.PreferredHeight + label.Margin.Bottom;
            var alturaCampo = campo.GetPreferredSize(Size.Empty).Height;
            const int largura = 200; // provisória: o Anchor estica o campo junto com o painel
            campo.Dock = DockStyle.None;
            campo.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            campo.Bounds = new Rectangle(0, alturaRotulo, largura, alturaCampo);
            var painel = new Panel
            {
                Size = new Size(largura, alturaRotulo + alturaCampo),
                Dock = DockStyle.Fill,
                Margin = Pad(0, 0, 16, 12),
                Padding = Pad(0),
            };
            painel.Controls.Add(label);
            painel.Controls.Add(campo);
            return painel;
        }

        public static Panel ComRotulo(string rotulo, Control campo) => ComRotulo(rotulo, campo, out _);

        /// <summary>Grade de duas colunas iguais para formulários.</summary>
        public static TableLayoutPanel Grade(params Control[] celulas)
        {
            var t = new TableLayoutPanel
            {
                ColumnCount = 2,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Fill,
                Margin = Pad(0),
            };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            for (var i = 0; i < celulas.Length; i++)
            {
                if (i % 2 == 0) t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                t.RowCount = t.RowStyles.Count;
                t.Controls.Add(celulas[i], i % 2, i / 2);
            }
            return t;
        }

        /// <summary>Linha de controles lado a lado.</summary>
        public static FlowLayoutPanel Linha(params Control[] filhos)
        {
            var f = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false,
                Margin = Pad(0),
                Padding = Pad(0),
            };
            f.Controls.AddRange(filhos);
            return f;
        }

        /// <summary>Linha com o conteúdo da esquerda e os controles da direita alinhados ao fim.</summary>
        public static TableLayoutPanel Cabecalho(Control esquerda, params Control[] direita)
        {
            var t = new TableLayoutPanel
            {
                ColumnCount = 2,
                RowCount = 1,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Fill,
                Margin = Pad(0, 0, 0, 10),
            };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            esquerda.Anchor = AnchorStyles.Left;
            t.Controls.Add(esquerda, 0, 0);
            var fluxo = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.RightToLeft,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false,
                Dock = DockStyle.Fill,
                Margin = Pad(0),
            };
            // RightToLeft: o primeiro fica mais à direita. Inverte para manter a ordem de leitura.
            foreach (var c in Enumerable.Reverse(direita))
            {
                c.Anchor = AnchorStyles.Right;
                fluxo.Controls.Add(c);
            }
            t.Controls.Add(fluxo, 1, 0);
            return t;
        }

        /// <summary>Cartão branco com borda, como na versão anterior.</summary>
        public static TableLayoutPanel Cartao(params Control[] filhos)
        {
            var t = Coluna(filhos);
            t.BackColor = Color.White;
            t.Padding = Pad(18, 16, 18, 14);
            t.Margin = Pad(0, 0, 0, 16);
            t.Paint += (s, e) =>
            {
                using var caneta = new Pen(RoxoBorda);
                e.Graphics.DrawRectangle(caneta, 0, 0, t.Width - 1, t.Height - 1);
            };
            return t;
        }

        public static Label TituloPagina(string texto) => Rotulo(texto, Titulo);
        public static Label TituloSecao(string texto) => Rotulo(texto, Subtitulo);

        public static readonly Font Destaque = new Font("Segoe UI Semibold", 20f);

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        /// <summary>Texto cinza de exemplo dentro do campo vazio (ex.: "0,385").</summary>
        public static void Dica(Control campo, string texto)
        {
            void Aplicar()
            {
                const int EM_SETCUEBANNER = 0x1501, CB_SETCUEBANNER = 0x1703;
                SendMessage(campo.Handle, campo is ComboBox ? CB_SETCUEBANNER : EM_SETCUEBANNER, (IntPtr)1, texto);
            }
            if (campo.IsHandleCreated) Aplicar();
            else campo.HandleCreated += (s, e) => Aplicar();
        }
    }

    internal static class Dialogos
    {
        /// <summary>Pergunta um texto curto. Nulo se a pessoa cancelar.</summary>
        public static string? PedirTexto(IWin32Window dono, string titulo, string pergunta, string botaoOk)
        {
            using var form = new Form
            {
                Text = titulo,
                Font = Ui.Fonte,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterParent,
                MinimizeBox = false,
                MaximizeBox = false,
                ShowInTaskbar = false,
                AutoScaleMode = AutoScaleMode.None,
                BackColor = Color.White,
                ClientSize = new Size(Ui.Px(440), Ui.Px(128)),
            };
            var texto = Ui.CaixaTexto(200);
            var ok = Ui.Botao(botaoOk, primario: true);
            var cancelar = Ui.Botao("Voltar");
            ok.DialogResult = DialogResult.OK;
            cancelar.DialogResult = DialogResult.Cancel;
            var corpo = Ui.Coluna(Ui.ComRotulo(pergunta, texto), Ui.Cabecalho(new Label { AutoSize = true }, cancelar, ok));
            corpo.Padding = Ui.Pad(16);
            corpo.Dock = DockStyle.Fill;
            form.Controls.Add(corpo);
            form.AcceptButton = ok;
            form.CancelButton = cancelar;
            form.Shown += (s, e) => texto.Focus();
            return form.ShowDialog(dono) == DialogResult.OK ? texto.Text : null;
        }
    }

    /// <summary>Faixa de aviso: erro (vermelho) ou sucesso (verde). Some quando vazia.</summary>
    internal sealed class Aviso : Label
    {
        public Aviso()
        {
            AutoSize = true;
            Font = Ui.Fonte;
            Padding = Ui.Pad(12, 8, 12, 8);
            Margin = Ui.Pad(0, 0, 0, 12);
            MaximumSize = new Size(Ui.Px(1100), 0);
            Visible = false;
        }

        public void Erro(string texto) => Mostrar(texto, Ui.VermelhoClaro, Ui.Vermelho);
        public void Ok(string texto) => Mostrar(texto, Ui.VerdeClaro, Ui.Verde);
        public void Erro(Exception e) => Erro(Nucleo.Mensagens.De(e));

        public void Limpar()
        {
            Text = "";
            Visible = false;
        }

        void Mostrar(string texto, Color fundo, Color cor)
        {
            Text = texto;
            BackColor = fundo;
            ForeColor = cor;
            Visible = true;
        }
    }

    /// <summary>Lista em colunas, sem piscar, com larguras proporcionais ao espaço disponível.</summary>
    internal sealed class Lista : ListView
    {
        float[] pesos = Array.Empty<float>();

        public Lista()
        {
            View = View.Details;
            FullRowSelect = true;
            HideSelection = false;
            MultiSelect = false;
            GridLines = false;
            HeaderStyle = ColumnHeaderStyle.Nonclickable;
            BorderStyle = BorderStyle.FixedSingle;
            Font = Ui.Fonte;
            Dock = DockStyle.Fill;
            Margin = Ui.Pad(0);
            DoubleBuffered = true;
        }

        /// <summary>Colunas: (título, peso relativo da largura, alinhar à direita).</summary>
        public void DefinirColunas(params (string Titulo, float Peso, bool Direita)[] colunas)
        {
            Columns.Clear();
            foreach (var c in colunas)
                Columns.Add(c.Titulo, 100, c.Direita ? HorizontalAlignment.Right : HorizontalAlignment.Left);
            pesos = colunas.Select(c => c.Peso).ToArray();
            AjustarColunas();
        }

        public void AjustarColunas()
        {
            if (pesos.Length == 0 || pesos.Length != Columns.Count) return;
            var total = pesos.Sum();
            var livre = ClientSize.Width - 2;
            if (livre <= 0) return;
            BeginUpdate();
            var usado = 0;
            for (var i = 0; i < pesos.Length; i++)
            {
                var largura = i == pesos.Length - 1 ? livre - usado : (int)(livre * pesos[i] / total);
                Columns[i].Width = Math.Max(Ui.Px(40), largura);
                usado += largura;
            }
            EndUpdate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            AjustarColunas();
        }
    }

    /// <summary>Página do menu lateral.</summary>
    internal interface IPagina
    {
        /// <summary>A página ficou visível: recarrega os dados.</summary>
        void AoMostrar();
        /// <summary>Chamado a cada segundo enquanto a página está visível.</summary>
        void Tique();
    }

    /// <summary>Base das páginas: fundo, margens e a coluna principal.</summary>
    internal abstract class Pagina : UserControl, IPagina
    {
        protected readonly TableLayoutPanel Raiz;

        protected Pagina()
        {
            Dock = DockStyle.Fill;
            BackColor = Ui.Fundo;
            Font = Ui.Fonte;
            DoubleBuffered = true;
            Raiz = new TableLayoutPanel
            {
                ColumnCount = 1,
                Dock = DockStyle.Fill,
                Margin = Ui.Pad(0),
                Padding = Ui.Pad(0),
            };
            Raiz.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Controls.Add(Raiz);
        }

        /// <summary>Acrescenta uma linha: de altura automática ou ocupando o resto da página.</summary>
        protected void Linha(Control c, bool ocupaResto = false)
        {
            Raiz.RowStyles.Add(ocupaResto ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
            Raiz.RowCount = Raiz.RowStyles.Count;
            Raiz.Controls.Add(c, 0, Raiz.RowCount - 1);
        }

        public virtual void AoMostrar() { }
        public virtual void Tique() { }
    }
}
