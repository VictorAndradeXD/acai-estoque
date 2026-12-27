using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using AcaiEstoque.Nucleo;
using AcaiEstoque.Telas;
using Xunit;
using static AcaiEstoque.Testes.Janela;

namespace AcaiEstoque.Testes
{
    /// <summary>
    /// Usa o app como a pessoa do balcão: digita, clica e confere o que ficou no banco.
    /// As regras em si são testadas nas outras classes; aqui o que se prova é que a tela as chama direito.
    /// </summary>
    [Collection("Telas")]
    public class UsoDasTelasTestes
    {
        static Produto Acai(Servico s) => s.ComBanco(c => Produtos.Listar(c, true)).Single(p => p.Nome == ProdutosTestes.AcaiKg().Nome);

        static Caixa? Aberto(Servico s) => s.ComBanco(Caixas.Aberto);

        static ListView Lista(Control janela) => Visiveis(janela).OfType<ListView>().Last();

        static void DarEntrada(Servico s, long gramas) => s.ComBanco(c =>
        {
            Estoque.Lancar(c, new Lancamento { ProdutoId = Acai(s).Id, Tipo = TipoLancamento.Entrada, Quantidade = gramas });
        });

        /// <summary>Meio quilo de açaí a R$ 59,90 o quilo: R$ 29,95.</summary>
        static void PorMeioQuiloNaVenda(Control janela)
        {
            Campo<ComboBox>(janela, "Produto ou código (F2)").Text = ProdutosTestes.AcaiKg().Nome;
            Campo<TextBox>(janela, "Peso (kg)").Text = "0,500";
            Clicar(janela, "Adicionar");
        }

        static void VenderMeioQuilo(Control janela)
        {
            Clicar(janela, "Caixa");
            PorMeioQuiloNaVenda(janela);
            Campo<TextBox>(janela, "Dinheiro recebido").Text = "50,00";
            Clicar(janela, "Finalizar venda (F10)");
        }

        [Fact]
        public void Cadastra_um_produto() => NaJanelaMinima((janela, s) =>
        {
            Clicar(janela, "Produtos");
            Clicar(janela, "Novo produto");
            Campo<TextBox>(janela, "Nome").Text = "Paçoca";
            Achar<RadioButton>(janela, "Por unidade").Checked = true;
            Campo<TextBox>(janela, "Preço por unidade (R$)").Text = "2,50";
            Campo<TextBox>(janela, "Avisar quando o estoque chegar a (un)").Text = "5";
            Clicar(janela, "Salvar");

            var p = s.ComBanco(c => Produtos.Listar(c, false)).Single(x => x.Nome == "Paçoca");
            Assert.Equal((TipoVenda.Unidade, 250L, 5L), (p.Venda, p.PrecoCentavos, p.EstoqueMinimo));
            Assert.Contains(Lista(janela).Items.Cast<ListViewItem>(), i => i.Text == "Paçoca");
        });

        [Fact]
        public void Lanca_entrada_e_perda_no_estoque() => NaJanelaMinima((janela, s) =>
        {
            Clicar(janela, "Estoque");
            Campo<ComboBox>(janela, "Produto").SelectedIndex = 0;
            Campo<TextBox>(janela, "Quantidade (kg)").Text = "10";
            Campo<TextBox>(janela, "Custo total pago (R$, opcional)").Text = "180,00";
            Clicar(janela, "Lançar");
            Assert.Equal(10_000, Acai(s).Saldo);

            Achar<RadioButton>(janela, "Perda").Checked = true;
            Campo<TextBox>(janela, "Quantidade (kg)").Text = "0,500";
            Campo<TextBox>(janela, "Observação (opcional)").Text = "Caiu no chão";
            Clicar(janela, "Lançar");
            Assert.Equal(9_500, Acai(s).Saldo);

            var historico = s.ComBanco(c => Estoque.Historico(c, null, 10));
            Assert.Contains(historico, m => m.CustoCentavos == 18_000);
            Assert.Contains(historico, m => m.Observacao == "Caiu no chão");
            Assert.Equal(2, Lista(janela).Items.Count);
        });

        [Fact]
        public void Vende_mostra_o_troco_e_baixa_o_estoque() => NaJanelaMinima((janela, s) =>
        {
            DarEntrada(s, 10_000);
            VenderMeioQuilo(janela);

            Assert.Contains("TROCO: " + Formato.Reais(2_005), TextoDoAviso(janela));
            var venda = Assert.Single(s.ComBanco(c => Caixas.Vendas(c, Aberto(s)!.Id)));
            Assert.Equal(2_995, venda.TotalCentavos);
            Assert.Equal(9_500, Acai(s).Saldo);
        });

        [Fact]
        public void Cancela_uma_venda_e_devolve_o_estoque() => NaJanelaMinima((janela, s) =>
        {
            DarEntrada(s, 10_000);
            VenderMeioQuilo(janela);
            Lista(janela).Items[0].Selected = true;
            ClicarEResponder(janela, "Cancelar venda", dialogo =>
            {
                Visiveis(dialogo).OfType<TextBox>().Single().Text = "Cliente desistiu";
                Clicar(dialogo, "Cancelar venda");
            });

            Assert.True(Assert.Single(s.ComBanco(c => Caixas.Vendas(c, Aberto(s)!.Id))).Cancelada);
            Assert.Equal(10_000, Acai(s).Saldo);
        });

        [Fact]
        public void Lanca_uma_venda_passada() => NaJanelaMinima((janela, s) =>
        {
            DarEntrada(s, 10_000);
            Clicar(janela, "Venda passada");
            var quando = Visiveis(janela).OfType<DateTimePicker>().Single().Value;
            PorMeioQuiloNaVenda(janela);
            Clicar(janela, "Pix");

            var venda = Assert.Single(s.ComBanco(c => Caixas.VendasNoDia(c, quando)));
            Assert.True(venda.Passada);
            Assert.Equal(2_995, venda.TotalCentavos);
            Assert.Equal(9_500, Acai(s).Saldo);
            Assert.Empty(s.ComBanco(c => Caixas.Vendas(c, Aberto(s)!.Id)));
        });

        [Fact]
        public void Mostra_os_quatro_relatorios() => NaJanelaMinima((janela, s) =>
        {
            // Sem entrada antes, a venda deixa o estoque negativo: aparece também em "Estoque baixo".
            VenderMeioQuilo(janela);
            Clicar(janela, "Relatórios");
            foreach (var (secao, coluna) in new[]
            {
                ("Vendas por dia", "Dia"), ("Mais vendidos", "Produto"), ("Caixas", "Aberto em"), ("Estoque baixo", "Saldo agora"),
            })
            {
                Clicar(janela, secao);
                Assert.Contains(Lista(janela).Columns.Cast<ColumnHeader>(), c => c.Text == coluna);
                Assert.True(Lista(janela).Items.Count == 1, $"\"{secao}\" deveria ter uma linha.");
            }
        });

        [Fact]
        public void Salva_a_planilha_do_relatorio() => NaJanelaMinima((janela, s) =>
        {
            // Ponto e vírgula e aspas no nome não podem criar coluna a mais.
            s.ComBanco(c =>
            {
                var id = Produtos.Salvar(c, new DadosProduto { Nome = "Copo \"G\"; 500 ml", Venda = TipoVenda.Unidade, PrecoCentavos = 1_000 }).Id;
                Caixas.RegistrarVenda(c, new NovaVenda
                {
                    Itens = { new ItemPedido { ProdutoId = id, Quantidade = 2 } },
                    Pagamentos = { new Pagamento { Forma = FormaPagamento.Pix, ValorCentavos = 2_000 } },
                });
            });
            Clicar(janela, "Relatórios");
            Clicar(janela, "Mais vendidos");
            var arquivo = Path.Combine(s.PastaDados, "planilha.csv");
            Visiveis(janela).OfType<PaginaRelatorios>().Single().SalvarPlanilha(arquivo);

            // O Excel só acerta os acentos se o arquivo começar com a marca do UTF-8.
            Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, File.ReadAllBytes(arquivo).Take(3));
            var linhas = File.ReadAllLines(arquivo);
            Assert.Equal(2, linhas.Length);
            Assert.Equal(string.Join(";", Lista(janela).Columns.Cast<ColumnHeader>().Select(c => c.Text)), linhas[0]);
            Assert.Contains("\"Copo \"\"G\"\"; 500 ml\"", linhas[1]);
            Assert.Contains(Formato.Reais(2_000), linhas[1]);
            Assert.Contains("Planilha salva", TextoDoAviso(janela));
        });

        [Fact]
        public void Faz_uma_copia_local() => NaJanelaMinima((janela, s) =>
        {
            Clicar(janela, "Backup");
            Clicar(janela, "Fazer cópia local agora");
            Esperar(() => TextoDoAviso(janela) == "Cópia local criada e verificada.", "a cópia local");
            Assert.Single(Directory.GetFiles(s.PastaBackups, "acai-*.db"));
        });

        [Fact]
        public void Fecha_o_caixa_e_abre_de_novo() => NaJanelaMinima((janela, s) =>
        {
            var id = Aberto(s)!.Id;
            VenderMeioQuilo(janela);
            // Fundo de R$ 150,00 mais os R$ 29,95 da venda; a gaveta tem R$ 1,00 a menos.
            ClicarEResponder(janela, "Fechar caixa", dialogo =>
            {
                Campo<TextBox>(dialogo, "Dinheiro contado na gaveta (R$)").Text = "178,95";
                Clicar(dialogo, "Fechar caixa");
            });
            Assert.Null(Aberto(s));
            Assert.Equal(17_895, s.ComBanco(c => Caixas.Buscar(c, id)).FechamentoContadoCentavos);
            Assert.Contains(FormFechamento.TextoDiferenca(-100), TextoDoAviso(janela));

            Campo<TextBox>(janela, "Fundo de troco (R$)").Text = "80,00";
            Clicar(janela, "Abrir caixa");
            Assert.Equal(8_000, Aberto(s)!.AberturaCentavos);
        });
    }
}