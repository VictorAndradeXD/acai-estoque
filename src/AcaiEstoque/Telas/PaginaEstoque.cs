using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using AcaiEstoque.Nucleo;

namespace AcaiEstoque.Telas
{
    internal sealed class PaginaEstoque : Pagina
    {
        static readonly Dictionary<string, string> RotulosTipo = new Dictionary<string, string>
        {
            ["entrada"] = "Entrada",
            ["venda"] = "Venda",
            ["perda"] = "Perda",
            ["ajuste"] = "Ajuste",
            ["cancelamento"] = "Cancelamento",
        };

        sealed class Opcao<T>
        {
            public Opcao(T valor, string texto) { Valor = valor; Texto = texto; }
            public T Valor { get; }
            public string Texto { get; }
            public override string ToString() => Texto;
        }

        readonly Servico servico;
        List<Produto> produtos = new List<Produto>();

        readonly Aviso aviso = new Aviso();
        readonly Label semProdutos = Ui.Rotulo(
            "Cadastre um produto com controle de estoque para lançar movimentações.", cor: Ui.TextoSuave);
        readonly TableLayoutPanel campos;
        readonly ComboBox produto = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = Ui.Fonte, MaxDropDownItems = 20 };
        readonly RadioButton entrada = Ui.Opcao("Entrada");
        readonly RadioButton perda = Ui.Opcao("Perda");
        readonly RadioButton contagem = Ui.Opcao("Contagem");
        readonly TextBox quantidade = Ui.CaixaTexto(15);
        readonly Label rotuloQuantidade;
        readonly TextBox custo = Ui.CaixaTexto(15);
        readonly TextBox observacao = Ui.CaixaTexto(200);
        readonly Control campoCusto, campoObservacao;
        readonly Label dicaContagem = Ui.Rotulo(
            "Informe o total que você contou. O sistema lança a diferença em relação ao saldo atual.",
            Ui.Pequena, Ui.TextoSuave);
        readonly Button lancar = Ui.Botao("Lançar", primario: true);

        readonly ComboBox filtro = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = Ui.Fonte, Width = Ui.Px(300) };
        readonly Label vazio = Ui.Rotulo("Nenhuma movimentação ainda.", cor: Ui.TextoSuave);
        readonly Lista lista = new Lista();

        public PaginaEstoque(Servico servico)
        {
            this.servico = servico;

            Linha(Ui.TituloPagina("Estoque"));
            Linha(aviso);

            campoCusto = Ui.ComRotulo("Custo total pago (R$, opcional)", custo);
            campoObservacao = Ui.ComRotulo("Observação (opcional)", observacao);
            campos = Ui.Coluna(
                Ui.Grade(
                    Ui.ComRotulo("Produto", produto),
                    Ui.ComRotulo("Tipo", Ui.Linha(entrada, perda, contagem)),
                    Ui.ComRotulo("Quantidade (kg)", quantidade, out rotuloQuantidade),
                    Ui.Coluna(campoCusto, campoObservacao)),
                dicaContagem,
                Ui.Cabecalho(new Label { AutoSize = true }, lancar));
            Linha(Ui.Cartao(Ui.TituloSecao("Lançar movimentação"), semProdutos, campos));

            Linha(Ui.Cabecalho(Ui.TituloSecao("Histórico"), filtro));
            Linha(vazio);
            lista.DefinirColunas(("Data", 14, false), ("Produto", 24, false), ("Tipo", 12, false),
                ("Quantidade", 14, true), ("Custo", 11, true), ("Observação", 25, false));
            Linha(lista, ocupaResto: true);

            entrada.Checked = true;
            foreach (var r in new[] { entrada, perda, contagem }) r.CheckedChanged += (s, e) => AtualizarCampos();
            produto.SelectedIndexChanged += (s, e) => AtualizarCampos();
            filtro.SelectionChangeCommitted += (s, e) => CarregarHistorico();
            lancar.Click += (s, e) => Lancar();
            foreach (var t in new[] { quantidade, custo, observacao })
                t.KeyDown += (s, e) =>
                {
                    if (e.KeyCode != Keys.Enter) return;
                    e.SuppressKeyPress = true;
                    Lancar();
                };
            AtualizarCampos();
        }

        Produto? ProdutoEscolhido => (produto.SelectedItem as Opcao<Produto>)?.Valor;

        TipoLancamento Tipo => entrada.Checked ? TipoLancamento.Entrada
            : perda.Checked ? TipoLancamento.Perda : TipoLancamento.Ajuste;

        public override void AoMostrar() => Carregar();

        void Carregar()
        {
            try
            {
                var escolhido = ProdutoEscolhido?.Id;
                var filtrado = (filtro.SelectedItem as Opcao<long?>)?.Valor;
                produtos = servico.ComBanco(c => Produtos.Listar(c, false)).Where(p => p.ControlaEstoque).ToList();

                produto.BeginUpdate();
                produto.Items.Clear();
                foreach (var p in produtos)
                {
                    var i = produto.Items.Add(new Opcao<Produto>(p, $"{p.Nome} — {Formato.Quantidade(p.Saldo, p.Venda)}"));
                    if (p.Id == escolhido) produto.SelectedIndex = i;
                }
                produto.EndUpdate();

                filtro.BeginUpdate();
                filtro.Items.Clear();
                filtro.Items.Add(new Opcao<long?>(null, "Todos os produtos"));
                filtro.SelectedIndex = 0;
                foreach (var p in produtos)
                {
                    var i = filtro.Items.Add(new Opcao<long?>(p.Id, p.Nome));
                    if (p.Id == filtrado) filtro.SelectedIndex = i;
                }
                filtro.EndUpdate();

                semProdutos.Visible = produtos.Count == 0;
                campos.Visible = produtos.Count > 0;
                AtualizarCampos();
                CarregarHistorico();
            }
            catch (Exception e)
            {
                aviso.Erro(e);
            }
        }

        void CarregarHistorico()
        {
            try
            {
                var produtoId = (filtro.SelectedItem as Opcao<long?>)?.Valor;
                var historico = servico.ComBanco(c => Estoque.Historico(c, produtoId, 200));
                lista.BeginUpdate();
                lista.Items.Clear();
                foreach (var m in historico)
                {
                    var item = new ListViewItem(new[]
                    {
                        Formato.DataHora(m.CriadoEm),
                        m.ProdutoNome,
                        RotulosTipo.TryGetValue(m.Tipo, out var r) ? r : m.Tipo,
                        (m.Quantidade > 0 ? "+" : "−") + Formato.Quantidade(Math.Abs(m.Quantidade), m.Venda),
                        m.CustoCentavos is long c ? Formato.Reais(c) : "",
                        m.Observacao ?? "",
                    }) { UseItemStyleForSubItems = false };
                    if (m.Quantidade < 0) item.SubItems[3].ForeColor = Ui.Vermelho;
                    item.SubItems[5].ForeColor = Ui.TextoSuave;
                    lista.Items.Add(item);
                }
                lista.EndUpdate();
                lista.AjustarColunas();
                vazio.Visible = historico.Count == 0;
            }
            catch (Exception e)
            {
                aviso.Erro(e);
            }
        }

        void AtualizarCampos()
        {
            var unidade = ProdutoEscolhido?.Venda == TipoVenda.Unidade ? "un" : "kg";
            rotuloQuantidade.Text = (Tipo == TipoLancamento.Ajuste ? "Quantidade contada" : "Quantidade") + $" ({unidade})";
            campoCusto.Visible = Tipo == TipoLancamento.Entrada;
            campoObservacao.Visible = Tipo != TipoLancamento.Entrada;
            dicaContagem.Visible = Tipo == TipoLancamento.Ajuste;
        }

        void Lancar()
        {
            var p = ProdutoEscolhido;
            if (p == null)
            {
                aviso.Erro("Escolha o produto.");
                produto.Focus();
                return;
            }
            var qtd = Formato.LerQuantidade(quantidade.Text, p.Venda);
            if (qtd == null)
            {
                aviso.Erro(p.Venda == TipoVenda.Peso
                    ? "Quantidade inválida. Use kg, por exemplo 10 ou 0,500."
                    : "A quantidade deve ser um número inteiro.");
                quantidade.Focus();
                return;
            }
            long? custoCentavos = null;
            if (Tipo == TipoLancamento.Entrada && custo.Text.Trim().Length > 0)
            {
                custoCentavos = Formato.LerReais(custo.Text);
                if (custoCentavos == null)
                {
                    aviso.Erro("Custo inválido. Use, por exemplo, 180,00.");
                    custo.Focus();
                    return;
                }
            }
            try
            {
                var saldo = servico.ComBanco(c => Estoque.Lancar(c, new Lancamento
                {
                    ProdutoId = p.Id,
                    Tipo = Tipo,
                    Quantidade = qtd.Value,
                    CustoCentavos = custoCentavos,
                    Observacao = Tipo == TipoLancamento.Entrada ? null : observacao.Text,
                }));
                aviso.Ok($"{p.Nome}: saldo agora é {Formato.Quantidade(saldo, p.Venda)}.");
                quantidade.Text = custo.Text = observacao.Text = "";
                Carregar();
                quantidade.Focus();
            }
            catch (Exception e)
            {
                aviso.Erro(e);
            }
        }
    }
}
