using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using AcaiEstoque.Nucleo;

namespace AcaiEstoque.Telas
{
    /// <summary>
    /// Caixa: abrir com fundo de troco, registrar vendas (por peso ou unidade, várias formas de
    /// pagamento), cancelar venda e fechar com a conferência do dinheiro.
    /// "Venda passada" usa a mesma tela para lançar uma venda de outro dia no caixa daquele dia.
    /// Atalhos: F2 = produto, Enter = adicionar item, F10 = finalizar venda.
    /// </summary>
    internal sealed class PaginaCaixa : Pagina
    {
        sealed class ItemNaTela
        {
            public ItemNaTela(Produto produto, long quantidade) { Produto = produto; Quantidade = quantidade; }
            public Produto Produto { get; }
            public long Quantidade { get; }
            public long Total => Produtos.ValorCentavos(Produto.Venda, Produto.PrecoCentavos, Quantidade);
        }

        sealed class OpcaoProduto
        {
            public OpcaoProduto(Produto p) { Produto = p; }
            public Produto Produto { get; }
            public override string ToString() => Produto.Nome;
        }

        /// <summary>Mais que isso num item de peso é quase sempre gramas digitadas como kg.</summary>
        const long PesoMaximoGramas = 30_000;

        readonly Servico servico;
        Caixa? caixa;
        List<Produto> produtos = new List<Produto>();
        readonly List<ItemNaTela> itens = new List<ItemNaTela>();

        readonly Label info = Ui.Rotulo("", Ui.Fonte, Ui.TextoSuave);
        readonly Button fechar = Ui.Botao("Fechar caixa");
        readonly Button vendaPassada = Ui.Botao("Venda passada");
        readonly Aviso aviso = new Aviso();

        // Venda passada: a faixa amarela mostra que a venda não é de agora.
        bool lancandoPassada;
        readonly TableLayoutPanel faixaPassada;
        readonly DateTimePicker quando = new DateTimePicker
        {
            Format = DateTimePickerFormat.Custom,
            CustomFormat = "dd/MM/yyyy HH:mm",
            Font = Ui.Fonte,
            Width = Ui.Px(170),
        };
        readonly Button voltarParaHoje = Ui.Botao("Voltar para hoje");

        // Caixa fechado
        readonly TableLayoutPanel painelFechado;
        readonly TextBox fundo = Ui.CaixaTexto(15);
        readonly Button abrir = Ui.Botao("Abrir caixa", primario: true);

        // Caixa aberto
        readonly TableLayoutPanel painelAberto;
        readonly ComboBox produto = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDown,
            AutoCompleteMode = AutoCompleteMode.SuggestAppend,
            AutoCompleteSource = AutoCompleteSource.ListItems,
            Font = Ui.Fonte,
            MaxDropDownItems = 20,
        };
        readonly TextBox quantidade = Ui.CaixaTexto(12);
        readonly Label rotuloQuantidade;
        readonly Button adicionar = Ui.Botao("Adicionar", primario: true);
        readonly Lista listaItens = new Lista();
        readonly Button remover = Ui.Botao("Remover item");
        readonly Button limpar = Ui.Botao("Limpar venda");
        readonly Label subtotal = Ui.Rotulo("", Ui.Fonte);
        readonly TextBox desconto = Ui.CaixaTexto(12);
        readonly Label total = Ui.Rotulo("", Ui.Destaque, Ui.Roxo);

        readonly TextBox dinheiro = Ui.CaixaTexto(12);
        readonly TextBox pix = Ui.CaixaTexto(12);
        readonly TextBox debito = Ui.CaixaTexto(12);
        readonly TextBox credito = Ui.CaixaTexto(12);
        readonly Label situacao = Ui.Rotulo("", Ui.Subtitulo);
        readonly Button finalizar = Ui.Botao("Finalizar venda (F10)", primario: true);

        readonly Label tituloVendas = Ui.TituloSecao("Vendas deste caixa");
        readonly Lista listaVendas = new Lista();
        readonly Button cancelarVenda = Ui.Botao("Cancelar venda", pequeno: true);

        public PaginaCaixa(Servico servico)
        {
            this.servico = servico;

            var titulo = Ui.Linha(Ui.TituloPagina("Caixa"), info);
            info.Margin = Ui.Pad(12, 10, 0, 0);
            Linha(Ui.Cabecalho(titulo, vendaPassada, fechar));
            Linha(aviso);

            var rotuloQuando = Ui.Rotulo("Quando foi a venda? (hora aproximada)", Ui.Negrito, Ui.Amarelo);
            rotuloQuando.Margin = Ui.Pad(0, 6, 10, 0);
            quando.Margin = Ui.Pad(0, 3, 0, 0);
            faixaPassada = Ui.Cabecalho(Ui.Linha(rotuloQuando, quando), voltarParaHoje);
            faixaPassada.BackColor = Ui.AmareloClaro;
            faixaPassada.Padding = Ui.Pad(12, 8, 12, 8);
            faixaPassada.Visible = false;
            Linha(faixaPassada);

            // ---- Caixa fechado ----
            fundo.Width = Ui.Px(200);
            Ui.Dica(fundo, "0,00");
            var campoFundo = Ui.ComRotulo("Fundo de troco (R$)", fundo);
            campoFundo.Dock = DockStyle.None;
            campoFundo.Width = Ui.Px(220);
            painelFechado = Ui.Cartao(
                Ui.TituloSecao("Caixa fechado"),
                Ui.Rotulo("Informe quanto tem de troco na gaveta para começar a vender.", cor: Ui.TextoSuave),
                campoFundo,
                Ui.Linha(abrir));
            abrir.Margin = Ui.Pad(0);
            Linha(painelFechado);

            // ---- Caixa aberto: venda (esquerda) e pagamento + vendas do caixa (direita) ----
            var entrada = new TableLayoutPanel { ColumnCount = 3, RowCount = 1, Dock = DockStyle.Fill, AutoSize = true, Margin = Ui.Pad(0) };
            entrada.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            entrada.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Ui.Px(130)));
            entrada.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            entrada.Controls.Add(Ui.ComRotulo("Produto ou código (F2)", produto), 0, 0);
            entrada.Controls.Add(Ui.ComRotulo("Peso (kg)", quantidade, out rotuloQuantidade), 1, 0);
            adicionar.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            adicionar.Margin = Ui.Pad(0, 0, 0, 12);
            entrada.Controls.Add(adicionar, 2, 0);

            listaItens.DefinirColunas(("Produto", 44, false), ("Quantidade", 18, true), ("Preço", 19, true), ("Total", 19, true));
            listaItens.Margin = Ui.Pad(0, 0, 0, 8);

            desconto.Width = Ui.Px(110);
            Ui.Dica(desconto, "0,00");
            var totais = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Anchor = AnchorStyles.Right | AnchorStyles.Top, Margin = Ui.Pad(0) };
            void Par(string rotulo, Control valor)
            {
                var l = Ui.Rotulo(rotulo, Ui.Negrito, Ui.TextoSuave);
                l.Anchor = AnchorStyles.Right;
                valor.Anchor = AnchorStyles.Right;
                totais.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                totais.RowCount = totais.RowStyles.Count;
                totais.Controls.Add(l, 0, totais.RowCount - 1);
                totais.Controls.Add(valor, 1, totais.RowCount - 1);
            }
            Par("Subtotal", subtotal);
            Par("Desconto (R$)", desconto);
            Par("Total", total);

            var rodapeVenda = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Dock = DockStyle.Fill, AutoSize = true, Margin = Ui.Pad(0) };
            rodapeVenda.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            rodapeVenda.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            // Um embaixo do outro: lado a lado, não cabem junto dos totais em janelas estreitas.
            var botoesItens = Ui.Linha(remover, limpar);
            botoesItens.FlowDirection = FlowDirection.TopDown;
            remover.Margin = Ui.Pad(0, 0, 0, 6);
            limpar.Margin = Ui.Pad(0);
            remover.Anchor = limpar.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            rodapeVenda.Controls.Add(botoesItens, 0, 0);
            rodapeVenda.Controls.Add(totais, 1, 0);

            var esquerda = Coluna(Ui.Pad(0, 0, 16, 0),
                (Ui.TituloSecao("Venda"), false), (entrada, false), (listaItens, true), (rodapeVenda, false));

            foreach (var t in new[] { dinheiro, pix, debito, credito }) Ui.Dica(t, "0,00");
            // Rótulo em cima: ao lado dos botões, a linha não cabe em janelas estreitas e corta o último.
            var botoesTudoEm = Ui.Linha();
            var tudoEm = Ui.Coluna(Ui.Rotulo("Receber o restante em:", Ui.Pequena, Ui.TextoSuave), botoesTudoEm);
            foreach (var (nome, campo) in new[] { ("Dinheiro", dinheiro), ("Pix", pix), ("Débito", debito), ("Crédito", credito) })
            {
                var b = Ui.Botao(nome, pequeno: true);
                b.Margin = Ui.Pad(0, 0, campo == credito ? 0 : 6, 0);
                b.Click += (s, e) => PagarRestanteEm(campo);
                botoesTudoEm.Controls.Add(b);
            }
            finalizar.Font = Ui.Subtitulo;
            finalizar.Dock = DockStyle.Fill;
            finalizar.Margin = Ui.Pad(0, 8, 0, 0);
            var pagamento = Ui.Cartao(
                Ui.TituloSecao("Pagamento"),
                Ui.Grade(
                    Ui.ComRotulo("Dinheiro recebido", dinheiro),
                    Ui.ComRotulo("Pix", pix),
                    Ui.ComRotulo("Débito", debito),
                    Ui.ComRotulo("Crédito", credito)),
                tudoEm,
                situacao,
                finalizar);
            situacao.Margin = Ui.Pad(0, 10, 0, 0);
            pagamento.Margin = Ui.Pad(0, 0, 0, 12);

            listaVendas.DefinirColunas(("Hora", 14, false), ("Itens", 46, false), ("Pagamento", 22, false), ("Total", 18, true));
            var direita = Coluna(Ui.Pad(0),
                (pagamento, false),
                (Ui.Cabecalho(tituloVendas, cancelarVenda), false),
                (listaVendas, true));

            painelAberto = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Dock = DockStyle.Fill, Margin = Ui.Pad(0) };
            painelAberto.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 57));
            painelAberto.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 43));
            painelAberto.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            painelAberto.Controls.Add(esquerda, 0, 0);
            painelAberto.Controls.Add(direita, 1, 0);
            Linha(painelAberto, ocupaResto: true);

            // ---- Eventos ----
            abrir.Click += (s, e) => AbrirCaixa();
            fundo.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; AbrirCaixa(); } };
            fechar.Click += (s, e) => FecharCaixa();
            vendaPassada.Click += (s, e) => MudarModo(passada: true);
            voltarParaHoje.Click += (s, e) => MudarModo(passada: false);
            quando.ValueChanged += (s, e) => { if (lancandoPassada) { AtualizarTextosDoModo(); CarregarVendas(); } };
            produto.KeyDown += ProdutoKeyDown;
            produto.SelectionChangeCommitted += (s, e) => BeginInvoke(new Action(ProdutoEscolhido));
            quantidade.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Adicionar(); } };
            adicionar.Click += (s, e) => Adicionar();
            remover.Click += (s, e) => RemoverItem();
            listaItens.KeyDown += (s, e) => { if (e.KeyCode == Keys.Delete) RemoverItem(); };
            limpar.Click += (s, e) => { if (itens.Count == 0 || Confirmar("Limpar a venda em andamento?")) LimparVenda(); };
            desconto.TextChanged += (s, e) => AtualizarTotais();
            foreach (var t in new[] { dinheiro, pix, debito, credito })
            {
                t.TextChanged += (s, e) => AtualizarSituacao();
                t.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Finalizar(); } };
            }
            finalizar.Click += (s, e) => Finalizar();
            cancelarVenda.Click += (s, e) => CancelarVenda();
            listaVendas.SelectedIndexChanged += (s, e) => AtualizarBotoes();
        }

        /// <summary>Coluna da tela de venda: linhas de altura automática e uma que ocupa o resto.</summary>
        static TableLayoutPanel Coluna(Padding margem, params (Control Controle, bool OcupaResto)[] linhas)
        {
            var t = new TableLayoutPanel { ColumnCount = 1, Dock = DockStyle.Fill, Margin = margem, Padding = Ui.Pad(0) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (var (c, resto) in linhas)
            {
                t.RowStyles.Add(resto ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
                t.RowCount = t.RowStyles.Count;
                t.Controls.Add(c, 0, t.RowCount - 1);
            }
            return t;
        }

        public override void AoMostrar()
        {
            try
            {
                caixa = servico.ComBanco(Caixas.Aberto);
                produtos = servico.ComBanco(c => Produtos.Listar(c, false));
            }
            catch (Exception e)
            {
                aviso.Erro(e);
            }
            var aberto = caixa != null;
            var vendendo = aberto || lancandoPassada;
            painelFechado.Visible = !vendendo;
            painelAberto.Visible = vendendo;
            faixaPassada.Visible = lancandoPassada;
            vendaPassada.Visible = !lancandoPassada;
            fechar.Visible = aberto && !lancandoPassada;
            AtualizarTextosDoModo();
            if (!vendendo)
            {
                FocarDepois(fundo);
                return;
            }

            // Lista de produtos (o cadastro pode ter mudado em outra aba).
            var texto = produto.Text;
            produto.BeginUpdate();
            produto.Items.Clear();
            foreach (var p in produtos) produto.Items.Add(new OpcaoProduto(p));
            produto.EndUpdate();
            produto.Text = texto;
            CarregarVendas();
            AtualizarTotais();
            FocarDepois(produto);
        }

        /// <summary>
        /// Põe o cursor no campo assim que a tela terminar de aparecer. Na abertura do app a janela
        /// ainda não existe (BeginInvoke falharia): aí o foco vai quando ela for criada.
        /// </summary>
        void FocarDepois(Control campo)
        {
            if (IsHandleCreated) BeginInvoke(new Action(() => campo.Focus()));
            else
            {
                void AoCriar(object? s, EventArgs e)
                {
                    HandleCreated -= AoCriar;
                    BeginInvoke(new Action(() => campo.Focus()));
                }
                HandleCreated += AoCriar;
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (painelAberto.Visible)
            {
                if (keyData == Keys.F10) { Finalizar(); return true; }
                if (keyData == Keys.F2) { produto.Focus(); produto.SelectAll(); return true; }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // ---------------- Venda passada ----------------

        void MudarModo(bool passada)
        {
            // A venda em andamento é de um dia só: trocar no meio a lançaria na data errada.
            if (itens.Count > 0)
            {
                aviso.Erro("Finalize ou limpe a venda em andamento antes de mudar o dia.");
                return;
            }
            if (passada)
            {
                var agora = DateTime.Now;
                quando.MaxDate = DateTimePicker.MaximumDateTime;
                quando.Value = agora.AddDays(-1);
                quando.MaxDate = agora;
            }
            lancandoPassada = passada;
            aviso.Limpar();
            LimparVenda();
            AoMostrar();
        }

        void AtualizarTextosDoModo()
        {
            var dia = quando.Value.ToString("dd/MM/yyyy", Formato.PtBr);
            info.Text = lancandoPassada ? "lançando venda passada"
                : caixa != null ? $"aberto em {Formato.DataHora(caixa.AbertoEm)} · fundo de troco {Formato.Reais(caixa.AberturaCentavos)}"
                : "";
            tituloVendas.Text = lancandoPassada ? $"Vendas de {dia}" : "Vendas deste caixa";
            finalizar.Text = lancandoPassada ? $"Lançar em {dia} (F10)" : "Finalizar venda (F10)";
        }

        // ---------------- Abrir e fechar ----------------

        void AbrirCaixa()
        {
            // Campo vazio não vale como zero: um Enter sem querer abriria o caixa sem fundo.
            if (fundo.Text.Trim().Length == 0)
            {
                aviso.Erro("Digite quanto tem de troco na gaveta (se não tiver nada, digite 0).");
                fundo.Focus();
                return;
            }
            var valor = Formato.LerReais(fundo.Text);
            if (valor == null)
            {
                aviso.Erro("Fundo de troco inválido. Use, por exemplo, 50,00.");
                fundo.Focus();
                return;
            }
            try
            {
                servico.ComBanco(c => Caixas.Abrir(c, valor.Value));
                fundo.Text = "";
                aviso.Ok($"Caixa aberto com {Formato.Reais(valor.Value)} de troco. Boas vendas!");
                AoMostrar();
            }
            catch (Exception e)
            {
                aviso.Erro(e);
            }
        }

        void FecharCaixa()
        {
            if (caixa == null) return;
            if (itens.Count > 0)
            {
                aviso.Erro("Finalize ou limpe a venda em andamento antes de fechar o caixa.");
                return;
            }
            try
            {
                var resumo = servico.ComBanco(c => Caixas.Resumo(c, caixa.Id));
                using var dialogo = new FormFechamento(resumo);
                if (dialogo.ShowDialog(this) != DialogResult.OK) return;
                servico.ComBanco(c => Caixas.Fechar(c, caixa.Id, dialogo.ContadoCentavos, dialogo.Observacao));
                var diferenca = dialogo.ContadoCentavos - resumo.DinheiroEsperadoCentavos;
                aviso.Ok($"Caixa fechado. Vendido: {Formato.Reais(resumo.TotalVendidoCentavos)} em {resumo.Vendas} venda(s). " +
                         FormFechamento.TextoDiferenca(diferenca));
                AoMostrar();
            }
            catch (Exception e)
            {
                aviso.Erro(e);
            }
        }

        // ---------------- Itens ----------------

        Produto? ProdutoDoTexto(out bool porCodigo)
        {
            porCodigo = false;
            var texto = produto.Text.Trim();
            if (texto.Length == 0) return null;
            if (produto.SelectedItem is OpcaoProduto o && o.ToString() == produto.Text) return o.Produto;
            var codigo = produtos.FirstOrDefault(p => p.CodigoBarras == texto);
            if (codigo != null)
            {
                porCodigo = true;
                return codigo;
            }
            var exato = produtos.FirstOrDefault(p => string.Equals(p.Nome, texto, StringComparison.CurrentCultureIgnoreCase));
            if (exato != null) return exato;
            var parecidos = produtos.Where(p => p.Nome.IndexOf(texto, StringComparison.CurrentCultureIgnoreCase) >= 0).ToList();
            return parecidos.Count == 1 ? parecidos[0] : null;
        }

        void ProdutoKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            var p = ProdutoDoTexto(out var porCodigo);
            if (p == null)
            {
                aviso.Erro(produto.Text.Trim().Length == 0
                    ? "Escolha o produto."
                    : $"Nenhum produto encontrado para \"{produto.Text.Trim()}\". Use o nome ou o código de barras.");
                return;
            }
            Selecionar(p);
            // Leitor de código de barras num produto por unidade: entra 1 unidade direto.
            if (porCodigo && p.Venda == TipoVenda.Unidade)
            {
                AdicionarItem(p, 1);
                return;
            }
            ProdutoEscolhido();
        }

        void Selecionar(Produto p)
        {
            foreach (OpcaoProduto o in produto.Items)
                if (o.Produto.Id == p.Id)
                {
                    produto.SelectedItem = o;
                    return;
                }
        }

        void ProdutoEscolhido()
        {
            var p = (produto.SelectedItem as OpcaoProduto)?.Produto;
            if (p == null) return;
            rotuloQuantidade.Text = p.Venda == TipoVenda.Peso ? "Peso (kg)" : "Quantidade (un)";
            if (p.Venda == TipoVenda.Unidade && quantidade.Text.Trim().Length == 0) quantidade.Text = "1";
            quantidade.Focus();
            quantidade.SelectAll();
        }

        void Adicionar()
        {
            var p = ProdutoDoTexto(out _);
            if (p == null)
            {
                aviso.Erro("Escolha o produto.");
                produto.Focus();
                return;
            }
            var qtd = Formato.LerQuantidade(quantidade.Text, p.Venda);
            if (qtd == null || qtd == 0)
            {
                aviso.Erro(p.Venda == TipoVenda.Peso
                    ? "Peso inválido. Use kg, por exemplo 0,385."
                    : "A quantidade deve ser um número inteiro, por exemplo 2.");
                quantidade.Focus();
                quantidade.SelectAll();
                return;
            }
            if (p.Venda == TipoVenda.Peso && qtd > PesoMaximoGramas)
            {
                aviso.Erro($"Peso muito alto ({Formato.Quantidade(qtd.Value, p.Venda)}). O peso é em kg: 385 g = 0,385.");
                quantidade.Focus();
                quantidade.SelectAll();
                return;
            }
            AdicionarItem(p, qtd.Value);
        }

        void AdicionarItem(Produto p, long qtd)
        {
            itens.Add(new ItemNaTela(p, qtd));
            aviso.Limpar();
            produto.SelectedIndex = -1;
            produto.Text = "";
            quantidade.Text = "";
            rotuloQuantidade.Text = "Peso (kg)";
            AtualizarItens();
            produto.Focus();
        }

        void RemoverItem()
        {
            if (listaItens.SelectedIndices.Count == 0) return;
            itens.RemoveAt(listaItens.SelectedIndices[0]);
            AtualizarItens();
        }

        void LimparVenda()
        {
            itens.Clear();
            desconto.Text = "";
            foreach (var t in new[] { dinheiro, pix, debito, credito }) t.Text = "";
            AtualizarItens();
            produto.Focus();
        }

        void AtualizarItens()
        {
            listaItens.BeginUpdate();
            listaItens.Items.Clear();
            foreach (var i in itens)
            {
                listaItens.Items.Add(new ListViewItem(new[]
                {
                    i.Produto.Nome,
                    Formato.Quantidade(i.Quantidade, i.Produto.Venda),
                    Formato.Reais(i.Produto.PrecoCentavos) + (i.Produto.Venda == TipoVenda.Peso ? "/kg" : ""),
                    Formato.Reais(i.Total),
                }));
            }
            if (listaItens.Items.Count > 0) listaItens.Items[listaItens.Items.Count - 1].EnsureVisible();
            listaItens.EndUpdate();
            listaItens.AjustarColunas();
            AtualizarTotais();
        }

        // ---------------- Totais e pagamento ----------------

        long Subtotal => itens.Sum(i => i.Total);

        long? Desconto => desconto.Text.Trim().Length == 0 ? 0 : Formato.LerReais(desconto.Text);

        long? Total => Desconto is long d && d <= Subtotal ? Subtotal - d : (long?)null;

        void AtualizarTotais()
        {
            subtotal.Text = Formato.Reais(Subtotal);
            var t = Total;
            total.Text = t is long v ? Formato.Reais(v) : "—";
            desconto.BackColor = t == null ? Ui.VermelhoClaro : Color.White;
            AtualizarSituacao();
        }

        static long Valor(TextBox t) => t.Text.Trim().Length == 0 ? 0 : Formato.LerReais(t.Text) ?? -1;

        void AtualizarSituacao()
        {
            AtualizarBotoes();
            if (itens.Count == 0)
            {
                Definir(situacao, "Adicione os itens da venda.", Ui.TextoSuave);
                return;
            }
            if (Total is not long t)
            {
                Definir(situacao, "Desconto inválido ou maior que o subtotal.", Ui.Vermelho);
                return;
            }
            var calc = Caixas.CalcularPagamento(t, Valor(dinheiro), Valor(pix), Valor(debito), Valor(credito));
            if (calc.Problema != null && calc.PagoCentavos > 0)
                Definir(situacao, calc.Problema, Ui.Vermelho);
            else if (calc.PagoCentavos == 0 && t > 0)
                Definir(situacao, $"A receber: {Formato.Reais(t)}", Ui.Texto);
            else if (calc.TrocoCentavos > 0)
                Definir(situacao, $"Troco: {Formato.Reais(calc.TrocoCentavos)}", Ui.Verde);
            else
                Definir(situacao, "Pagamento completo.", Ui.Verde);
        }

        static void Definir(Label l, string texto, Color cor)
        {
            if (l.Text != texto) l.Text = texto;
            l.ForeColor = cor;
        }

        void PagarRestanteEm(TextBox campo)
        {
            if (Total is not long t) return;
            var outros = new[] { dinheiro, pix, debito, credito }.Where(x => x != campo).Sum(x => Math.Max(0, Valor(x)));
            var restante = t - outros;
            campo.Text = restante > 0 ? Formato.CentavosParaCampo(restante) : "";
            Finalizar();
        }

        void AtualizarBotoes()
        {
            var temItens = itens.Count > 0;
            finalizar.Enabled = temItens;
            remover.Enabled = temItens;
            limpar.Enabled = temItens;
            cancelarVenda.Enabled = listaVendas.SelectedItems.Count > 0
                && listaVendas.SelectedItems[0].Tag is VendaResumo { Cancelada: false } v
                && (v.Passada || v.CaixaId == caixa?.Id);
        }

        void Finalizar()
        {
            if ((caixa == null && !lancandoPassada) || itens.Count == 0) return;
            if (Total is not long t)
            {
                aviso.Erro("Desconto inválido. Use, por exemplo, 2,00.");
                desconto.Focus();
                return;
            }
            var valores = new[] { dinheiro, pix, debito, credito }.Select(Valor).ToArray();
            if (valores.Any(v => v < 0))
            {
                aviso.Erro("Valor de pagamento inválido. Use, por exemplo, 20,00.");
                return;
            }
            var calc = Caixas.CalcularPagamento(t, valores[0], valores[1], valores[2], valores[3]);
            if (calc.Problema != null)
            {
                aviso.Erro(calc.Problema);
                dinheiro.Focus();
                return;
            }
            try
            {
                var id = servico.ComBanco(c => Caixas.RegistrarVenda(c, new NovaVenda
                {
                    Itens = itens.Select(i => new ItemPedido { ProdutoId = i.Produto.Id, Quantidade = i.Quantidade }).ToList(),
                    DescontoCentavos = Desconto ?? 0,
                    Pagamentos = calc.Pagamentos,
                    Quando = lancandoPassada ? quando.Value.ToUniversalTime() : (DateTime?)null,
                }));
                if (lancandoPassada)
                {
                    var contados = servico.ComBanco(c => Caixas.ItensJaContados(c, id));
                    aviso.Ok($"Venda nº {id} lançada em {quando.Value.ToString("dd/MM/yyyy", Formato.PtBr)}: {Formato.Reais(t)}." +
                             (contados.Count > 0
                                 ? $" Estoque não alterado para {string.Join(", ", contados)}: já houve contagem depois dessa data."
                                 : ""));
                }
                else
                    aviso.Ok($"Venda nº {id} registrada: {Formato.Reais(t)}." +
                             (calc.TrocoCentavos > 0 ? $"   TROCO: {Formato.Reais(calc.TrocoCentavos)}" : ""));
                LimparVenda();
                produtos = servico.ComBanco(c => Produtos.Listar(c, false));
                CarregarVendas();
            }
            catch (Exception e)
            {
                aviso.Erro(e);
            }
        }

        // ---------------- Vendas do caixa ----------------

        void CarregarVendas()
        {
            if (caixa == null && !lancandoPassada) return;
            try
            {
                var vendas = servico.ComBanco(c => lancandoPassada
                    ? Caixas.VendasNoDia(c, quando.Value)
                    : Caixas.Vendas(c, caixa!.Id));
                listaVendas.BeginUpdate();
                listaVendas.Items.Clear();
                foreach (var v in vendas)
                {
                    var item = new ListViewItem(new[]
                    {
                        Formato.DataHora(v.CriadoEm).Substring(11),
                        (v.Cancelada ? "CANCELADA · " : v.Passada ? "PASSADA · " : "") + v.Itens,
                        v.Formas.Length == 0 ? "—" : v.Formas,
                        Formato.Reais(v.TotalCentavos),
                    }) { Tag = v };
                    if (v.Cancelada) item.ForeColor = Ui.TextoSuave;
                    listaVendas.Items.Add(item);
                }
                listaVendas.EndUpdate();
                listaVendas.AjustarColunas();
            }
            catch (Exception e)
            {
                aviso.Erro(e);
            }
            AtualizarBotoes();
        }

        void CancelarVenda()
        {
            if (!(listaVendas.SelectedItems.Count > 0 && listaVendas.SelectedItems[0].Tag is VendaResumo v) || v.Cancelada) return;
            var motivo = Dialogos.PedirTexto(this, $"Cancelar venda nº {v.Id}",
                $"Cancelar a venda de {Formato.Reais(v.TotalCentavos)}? Motivo (opcional):", "Cancelar venda");
            if (motivo == null) return;
            try
            {
                servico.ComBanco(c => Caixas.CancelarVenda(c, v.Id, motivo));
                var contados = servico.ComBanco(c => Caixas.ItensJaContados(c, v.Id));
                aviso.Ok($"Venda nº {v.Id} cancelada. " + (contados.Count > 0
                    ? $"O estoque de {string.Join(", ", contados)} não mudou, porque não tinha sido baixado."
                    : "Os itens voltaram para o estoque."));
                produtos = servico.ComBanco(c => Produtos.Listar(c, false));
                CarregarVendas();
            }
            catch (Exception e)
            {
                aviso.Erro(e);
            }
        }

        bool Confirmar(string pergunta) =>
            MessageBox.Show(this, pergunta, "Caixa", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    }
}
