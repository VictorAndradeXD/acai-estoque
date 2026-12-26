using System;
using System.Windows.Forms;
using AcaiEstoque.Nucleo;

namespace AcaiEstoque.Telas
{
    internal sealed class PaginaProdutos : Pagina
    {
        readonly Servico servico;

        readonly CheckBox mostrarInativos = Ui.Marcador("Mostrar desativados");
        readonly Button novo = Ui.Botao("Novo produto", primario: true);
        readonly Button editar = Ui.Botao("Editar");
        readonly Button alternar = Ui.Botao("Desativar");
        readonly Aviso aviso = new Aviso();
        readonly Label vazio = Ui.Rotulo("Nenhum produto cadastrado ainda.", cor: Ui.TextoSuave);
        readonly Lista lista = new Lista();

        // Formulário
        readonly TableLayoutPanel formulario;
        readonly Label tituloFormulario = Ui.TituloSecao("Novo produto");
        readonly TextBox nome = Ui.CaixaTexto(120);
        readonly RadioButton porPeso = Ui.Opcao("Por peso (kg)");
        readonly RadioButton porUnidade = Ui.Opcao("Por unidade");
        readonly TextBox preco = Ui.CaixaTexto(15);
        readonly TextBox codigoBarras = Ui.CaixaTexto(60);
        readonly CheckBox controlaEstoque = Ui.Marcador("Controlar estoque deste produto");
        readonly TextBox estoqueMinimo = Ui.CaixaTexto(15);
        readonly Control campoMinimo;
        readonly Label rotuloPreco, rotuloMinimo;
        readonly Button salvar = Ui.Botao("Salvar", primario: true);
        readonly Button cancelar = Ui.Botao("Cancelar");
        long? editandoId;

        public PaginaProdutos(Servico servico)
        {
            this.servico = servico;

            Linha(Ui.Cabecalho(Ui.TituloPagina("Produtos"), mostrarInativos, editar, alternar, novo));
            Linha(aviso);

            var campoPreco = Ui.ComRotulo("Preço por kg (R$)", preco, out rotuloPreco);
            campoMinimo = Ui.ComRotulo("Avisar quando o estoque chegar a (kg)", estoqueMinimo, out rotuloMinimo);
            formulario = Ui.Cartao(
                tituloFormulario,
                Ui.Grade(
                    Ui.ComRotulo("Nome", nome),
                    Ui.ComRotulo("Como é vendido", Ui.Linha(porPeso, porUnidade)),
                    campoPreco,
                    Ui.ComRotulo("Código de barras (opcional)", codigoBarras),
                    Ui.Coluna(controlaEstoque),
                    campoMinimo),
                Ui.Cabecalho(new Label { AutoSize = true }, cancelar, salvar));
            formulario.Visible = false;
            Linha(formulario);

            Linha(vazio);
            lista.DefinirColunas(("Nome", 40, false), ("Venda", 14, false), ("Preço", 15, true),
                ("Estoque", 16, true), ("Situação", 15, false));
            Linha(lista, ocupaResto: true);

            porPeso.Checked = true;
            controlaEstoque.Checked = true;
            mostrarInativos.CheckedChanged += (s, e) => Carregar();
            novo.Click += (s, e) => AbrirFormulario(null);
            editar.Click += (s, e) => { if (Selecionado is Produto p) AbrirFormulario(p); };
            lista.ItemActivate += (s, e) => { if (Selecionado is Produto p && !formulario.Visible) AbrirFormulario(p); };
            alternar.Click += (s, e) => AlternarAtivo();
            lista.SelectedIndexChanged += (s, e) => AtualizarBotoes();
            porPeso.CheckedChanged += (s, e) => AtualizarRotulos();
            controlaEstoque.CheckedChanged += (s, e) => campoMinimo.Visible = controlaEstoque.Checked;
            salvar.Click += (s, e) => Salvar();
            cancelar.Click += (s, e) => FecharFormulario();
            AtualizarBotoes();
        }

        Produto? Selecionado => lista.SelectedItems.Count > 0 ? lista.SelectedItems[0].Tag as Produto : null;

        public override void AoMostrar() => Carregar();

        void Carregar(long? selecionar = null)
        {
            selecionar ??= Selecionado?.Id;
            try
            {
                var produtos = servico.ComBanco(c => Produtos.Listar(c, mostrarInativos.Checked));
                lista.BeginUpdate();
                lista.Items.Clear();
                foreach (var p in produtos)
                {
                    var (selo, fundo, cor) = Selo(p);
                    var item = new ListViewItem(new[]
                    {
                        p.Nome,
                        p.Venda == TipoVenda.Peso ? "Por kg" : "Por unidade",
                        Formato.Reais(p.PrecoCentavos) + (p.Venda == TipoVenda.Peso ? "/kg" : ""),
                        p.ControlaEstoque ? Formato.Quantidade(p.Saldo, p.Venda) : "",
                        p.Ativo ? selo : "desativado",
                    }) { Tag = p, UseItemStyleForSubItems = true };
                    if (!p.Ativo) item.ForeColor = Ui.TextoSuave;
                    else if (fundo.HasValue) { item.BackColor = fundo.Value; item.ForeColor = cor; }
                    lista.Items.Add(item);
                    if (p.Id == selecionar) item.Selected = true;
                }
                lista.EndUpdate();
                lista.AjustarColunas();
                vazio.Visible = produtos.Count == 0;
            }
            catch (Exception e)
            {
                aviso.Erro(e);
            }
            AtualizarBotoes();
        }

        static (string Texto, System.Drawing.Color? Fundo, System.Drawing.Color Cor) Selo(Produto p)
        {
            if (!p.ControlaEstoque) return ("sem controle de estoque", null, Ui.Texto);
            if (p.Saldo < 0) return ("estoque negativo", Ui.VermelhoClaro, Ui.Vermelho);
            if (p.EstoqueMinimo > 0 && p.Saldo <= p.EstoqueMinimo) return ("estoque baixo", Ui.AmareloClaro, Ui.Amarelo);
            return ("", null, Ui.Texto);
        }

        void AtualizarBotoes()
        {
            var p = Selecionado;
            editar.Enabled = p != null && !formulario.Visible;
            alternar.Enabled = p != null;
            alternar.Text = p is { Ativo: false } ? "Reativar" : "Desativar";
            novo.Enabled = !formulario.Visible;
        }

        void AtualizarRotulos()
        {
            var peso = porPeso.Checked;
            rotuloPreco.Text = peso ? "Preço por kg (R$)" : "Preço por unidade (R$)";
            rotuloMinimo.Text = peso ? "Avisar quando o estoque chegar a (kg)" : "Avisar quando o estoque chegar a (un)";
        }

        void AbrirFormulario(Produto? p)
        {
            aviso.Limpar();
            editandoId = p?.Id;
            tituloFormulario.Text = p == null ? "Novo produto" : "Editar produto";
            nome.Text = p?.Nome ?? "";
            (p?.Venda == TipoVenda.Unidade ? porUnidade : porPeso).Checked = true;
            preco.Text = p == null ? "" : Formato.CentavosParaCampo(p.PrecoCentavos);
            codigoBarras.Text = p?.CodigoBarras ?? "";
            controlaEstoque.Checked = p?.ControlaEstoque ?? true;
            estoqueMinimo.Text = p is { EstoqueMinimo: > 0 } ? Formato.QuantidadeParaCampo(p.EstoqueMinimo, p.Venda) : "";
            campoMinimo.Visible = controlaEstoque.Checked;
            AtualizarRotulos();
            formulario.Visible = true;
            if (ParentForm != null)
            {
                ParentForm.AcceptButton = salvar;
                ParentForm.CancelButton = cancelar;
            }
            AtualizarBotoes();
            nome.Focus();
        }

        void FecharFormulario()
        {
            formulario.Visible = false;
            if (ParentForm != null)
            {
                ParentForm.AcceptButton = null;
                ParentForm.CancelButton = null;
            }
            AtualizarBotoes();
        }

        void Salvar()
        {
            var venda = porPeso.Checked ? TipoVenda.Peso : TipoVenda.Unidade;
            var precoCentavos = Formato.LerReais(preco.Text);
            if (precoCentavos == null)
            {
                aviso.Erro("Preço inválido. Use, por exemplo, 59,90.");
                preco.Focus();
                return;
            }
            var minimo = estoqueMinimo.Text.Trim().Length == 0 ? 0 : Formato.LerQuantidade(estoqueMinimo.Text, venda);
            if (minimo == null)
            {
                aviso.Erro(venda == TipoVenda.Peso
                    ? "Estoque mínimo inválido. Use kg, por exemplo 2,5."
                    : "Estoque mínimo deve ser um número inteiro.");
                estoqueMinimo.Focus();
                return;
            }
            try
            {
                var salvo = servico.ComBanco(c => Produtos.Salvar(c, new DadosProduto
                {
                    Id = editandoId,
                    Nome = nome.Text,
                    Venda = venda,
                    PrecoCentavos = precoCentavos.Value,
                    ControlaEstoque = controlaEstoque.Checked,
                    EstoqueMinimo = controlaEstoque.Checked ? minimo.Value : 0,
                    CodigoBarras = codigoBarras.Text,
                }));
                FecharFormulario();
                aviso.Ok($"\"{salvo.Nome}\" salvo.");
                Carregar(salvo.Id);
            }
            catch (Exception e)
            {
                aviso.Erro(e);
            }
        }

        void AlternarAtivo()
        {
            if (!(Selecionado is Produto p)) return;
            try
            {
                servico.ComBanco(c => Produtos.DefinirAtivo(c, p.Id, !p.Ativo));
                aviso.Ok($"\"{p.Nome}\" {(p.Ativo ? "desativado" : "reativado")}.");
                Carregar(p.Id);
            }
            catch (Exception e)
            {
                aviso.Erro(e);
            }
        }
    }
}
