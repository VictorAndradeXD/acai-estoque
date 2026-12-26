using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using AcaiEstoque.Nucleo.Nuvem;

namespace AcaiEstoque.Telas
{
    internal sealed class FormPrincipal : Form
    {
        readonly Servico servico;
        readonly EstadoNuvem nuvem;
        readonly Panel conteudo;
        readonly Dictionary<string, Func<Pagina>> fabricas;
        readonly Dictionary<string, Pagina> paginas = new Dictionary<string, Pagina>();
        readonly Dictionary<string, Button> botoesMenu = new Dictionary<string, Button>();
        readonly Button indicador;
        readonly Timer relogio = new Timer { Interval = 1000 };
        readonly Timer agendador = new Timer { Interval = 15_000 };
        Pagina? atual;

        public FormPrincipal(Servico servico)
        {
            this.servico = servico;
            nuvem = new EstadoNuvem(servico);

            Text = "Açaí — Estoque e Vendas";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Font = Ui.Fonte;
            BackColor = Ui.Fundo;
            AutoScaleMode = AutoScaleMode.None;
            MinimumSize = new Size(Ui.Px(1024), Ui.Px(640));
            Size = new Size(Ui.Px(1280), Ui.Px(760));
            StartPosition = FormStartPosition.CenterScreen;
            WindowState = FormWindowState.Maximized;
            DoubleBuffered = true;

            fabricas = new Dictionary<string, Func<Pagina>>
            {
                ["Caixa"] = () => new PaginaCaixa(servico),
                ["Produtos"] = () => new PaginaProdutos(servico),
                ["Estoque"] = () => new PaginaEstoque(servico),
                ["Relatórios"] = () => new PaginaRelatorios(servico),
                ["Backup"] = () => new PaginaBackup(servico, nuvem),
            };

            // Conteúdo (Fill) entra antes do menu (Left) para o encaixe funcionar.
            conteudo = new Panel { Dock = DockStyle.Fill, Padding = Ui.Pad(28, 20, 28, 20), BackColor = Ui.Fundo };
            Controls.Add(conteudo);

            var menu = new TableLayoutPanel
            {
                Dock = DockStyle.Left,
                Width = Ui.Px(224),
                BackColor = Ui.Roxo,
                ColumnCount = 1,
                Padding = Ui.Pad(12, 16, 12, 12),
            };
            menu.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Controls.Add(menu);

            void LinhaMenu(Control c, SizeType tipo = SizeType.AutoSize)
            {
                menu.RowStyles.Add(tipo == SizeType.Percent ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
                menu.RowCount = menu.RowStyles.Count;
                menu.Controls.Add(c, 0, menu.RowCount - 1);
            }

            var marca = Ui.Rotulo("Açaí", Ui.Marca, Color.White);
            marca.Margin = Ui.Pad(8, 0, 0, 0);
            LinhaMenu(marca);
            var sub = Ui.Rotulo("Estoque e Vendas", Ui.Fonte, Color.FromArgb(220, 205, 228));
            sub.Margin = Ui.Pad(10, 0, 0, 18);
            LinhaMenu(sub);

            foreach (var nome in fabricas.Keys)
            {
                var b = new Button
                {
                    Text = nome,
                    Dock = DockStyle.Fill,
                    Height = Ui.Px(42),
                    FlatStyle = FlatStyle.Flat,
                    TextAlign = ContentAlignment.MiddleLeft,
                    Padding = Ui.Pad(8, 0, 0, 0),
                    Margin = Ui.Pad(0, 0, 0, 4),
                    Font = Ui.Menu,
                    ForeColor = Color.White,
                    BackColor = Ui.Roxo,
                    Cursor = Cursors.Hand,
                    UseVisualStyleBackColor = false,
                };
                b.FlatAppearance.BorderSize = 0;
                b.FlatAppearance.MouseOverBackColor = Ui.RoxoMenu;
                b.Click += (s, e) => Mostrar(nome);
                botoesMenu[nome] = b;
                LinhaMenu(b);
            }
            LinhaMenu(new Panel { Margin = Ui.Pad(0) }, SizeType.Percent);

            indicador = new Button
            {
                Dock = DockStyle.Fill,
                Height = Ui.Px(78),
                FlatStyle = FlatStyle.Flat,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = Ui.Pequena,
                Padding = Ui.Pad(6, 0, 0, 0),
                Margin = Ui.Pad(0, 0, 0, 8),
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false,
            };
            indicador.Click += (s, e) => Mostrar("Backup");
            LinhaMenu(indicador);
            var versao = Ui.Rotulo($"v{Application.ProductVersion.Split('+')[0]}", Ui.Pequena, Color.FromArgb(200, 180, 210));
            versao.Margin = Ui.Pad(8, 0, 0, 0);
            LinhaMenu(versao);

            nuvem.Atualizou += AtualizarIndicador;
            relogio.Tick += (s, e) =>
            {
                AtualizarIndicador();
                atual?.Tique();
            };
            // Primeira conferência 15 s depois de abrir; depois, a cada 30 s.
            agendador.Tick += (s, e) =>
            {
                agendador.Interval = 30_000;
                ConferirAgenda();
            };

            Mostrar("Caixa");
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            nuvem.Atualizar();
            relogio.Start();
            agendador.Start();
            BeginInvoke(new Action(PrepararProximaPagina));
        }

        /// <summary>
        /// Monta as páginas ainda não abertas, uma por vez, depois que a janela já apareceu: a primeira
        /// visita a cada aba fica instantânea e a janela continua respondendo entre uma página e outra.
        /// </summary>
        void PrepararProximaPagina()
        {
            foreach (var nome in fabricas.Keys)
            {
                if (paginas.ContainsKey(nome)) continue;
                Criar(nome).CreateControl();
                BeginInvoke(new Action(PrepararProximaPagina));
                return;
            }
        }

        Pagina Criar(string nome)
        {
            var pagina = fabricas[nome]();
            paginas[nome] = pagina;
            pagina.Visible = false;
            conteudo.Controls.Add(pagina);
            return pagina;
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            relogio.Stop();
            agendador.Stop();
            base.OnFormClosed(e);
        }

        void Mostrar(string nome)
        {
            if (!paginas.TryGetValue(nome, out var pagina)) pagina = Criar(nome);
            AcceptButton = null;
            CancelButton = null;
            SuspendLayout();
            if (atual != null && atual != pagina) atual.Visible = false;
            pagina.Visible = true;
            ResumeLayout();
            atual = pagina;
            pagina.AoMostrar();

            foreach (var par in botoesMenu)
            {
                var ativo = par.Key == nome;
                par.Value.BackColor = ativo ? Color.White : Ui.Roxo;
                par.Value.ForeColor = ativo ? Ui.Roxo : Color.White;
                par.Value.Font = ativo ? Ui.MenuAtivo : Ui.Menu;
                par.Value.FlatAppearance.MouseOverBackColor = ativo ? Color.White : Ui.RoxoMenu;
            }
        }

        /// <summary>
        /// Envio automático: com tudo em dia, a cada 4 h; depois de uma falha, a cada 1 h até conseguir.
        /// A agenda vem do histórico no banco, então sobrevive a reinícios.
        /// </summary>
        async void ConferirAgenda()
        {
            if (servico.Enviando) return;
            nuvem.Atualizar();
            var s = nuvem.Situacao;
            if (s == null || s.Enviando || !HistoricoEnvios.EstaNaHora(s, DateTime.UtcNow)) return;
            try
            {
                await servico.EnviarAgoraAsync();
            }
            catch
            {
                // O resultado (inclusive a falha) fica no histórico e aparece na tela.
            }
        }

        void AtualizarIndicador()
        {
            var s = nuvem.Situacao;
            if (s == null) return;
            string texto;
            Color fundo, cor;
            var restante = nuvem.Restante;
            var temTempo = restante is TimeSpan r && r > TimeSpan.Zero;
            if (!s.Configurado)
            {
                texto = "Backup na nuvem\nNão configurado";
                (fundo, cor) = (Ui.RoxoMenu, Color.FromArgb(220, 205, 228));
            }
            else if (s.Enviando)
            {
                texto = "Backup na nuvem\nEnviando…";
                (fundo, cor) = (Ui.RoxoMenu, Color.White);
            }
            else if (s.Falhando)
            {
                var motivo = s.UltimoErro!.StartsWith("Sem conexão", StringComparison.Ordinal) ? "sem internet" : "erro";
                texto = $"Backup na nuvem\nSem backup: {motivo}\n" +
                        (temTempo ? $"Nova tentativa em {Formato.Contagem(restante!.Value)}" : "Tentando…");
                (fundo, cor) = (Ui.AmareloClaro, Ui.Amarelo);
            }
            else
            {
                var feito = s.UltimoSucessoEm is DateTime u ? $"Feito {Formato.HaQuanto(u, DateTime.UtcNow)}\n" : "";
                texto = "Backup na nuvem\n" + feito +
                        (temTempo ? $"Próximo em {Formato.Contagem(restante!.Value)}" : "Enviando em instantes…");
                (fundo, cor) = (Ui.RoxoMenu, Color.White);
            }
            if (indicador.Text != texto) indicador.Text = texto;
            if (indicador.BackColor != fundo)
            {
                indicador.BackColor = fundo;
                indicador.ForeColor = cor;
                indicador.FlatAppearance.BorderColor = fundo == Ui.AmareloClaro ? fundo : Color.FromArgb(120, 80, 135);
                indicador.FlatAppearance.MouseOverBackColor = fundo == Ui.AmareloClaro ? Color.FromArgb(0xff, 0xea, 0xb0) : Ui.RoxoEscuro;
            }
        }
    }
}
