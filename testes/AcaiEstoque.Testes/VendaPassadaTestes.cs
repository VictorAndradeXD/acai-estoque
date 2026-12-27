using System;
using System.Linq;
using AcaiEstoque.Nucleo;
using AcaiEstoque.Nucleo.Nuvem;
using Microsoft.Data.Sqlite;
using Xunit;

namespace AcaiEstoque.Testes
{
    /// <summary>Venda que a loja esqueceu de registrar e lança depois, com a data em que aconteceu.</summary>
    public class VendaPassadaTestes
    {
        /// <summary>Ontem, no horário local: longe da virada do dia, para o teste valer a qualquer hora.</summary>
        static DateTime Ontem(int hora) => DateTime.Today.AddDays(-1).AddHours(hora).ToUniversalTime();

        static (SqliteConnection C, Produto Copo) Loja()
        {
            var c = Banco.AbrirEmMemoria();
            var copo = Produtos.Salvar(c, new DadosProduto { Nome = "Copo 500 ml", Venda = TipoVenda.Unidade, PrecoCentavos = 300 });
            Estoque.Lancar(c, new Lancamento { ProdutoId = copo.Id, Tipo = TipoLancamento.Entrada, Quantidade = 50 });
            // A mercadoria chegou antes das vendas dos testes.
            Sql.Executar(c, "UPDATE movimentacoes_estoque SET criado_em = $q", ("$q", HistoricoEnvios.Formatar(Ontem(6))));
            return (c, copo);
        }

        static NovaVenda Copos(Produto copo, long qtd, DateTime? quando, FormaPagamento forma = FormaPagamento.Dinheiro)
        {
            var v = new NovaVenda { Quando = quando };
            v.Itens.Add(new ItemPedido { ProdutoId = copo.Id, Quantidade = qtd });
            v.Pagamentos.Add(new Pagamento { Forma = forma, ValorCentavos = 300 * qtd });
            return v;
        }

        /// <summary>Caixa de ontem, das 10h às 22h, com fundo de R$ 100 e o valor contado informado.</summary>
        static long CaixaDeOntem(SqliteConnection c, long contado)
        {
            var id = Caixas.Abrir(c, 10_000).Id;
            Caixas.Fechar(c, id, contado, null);
            Sql.Executar(c, "UPDATE caixas SET aberto_em = $a, fechado_em = $f WHERE id = $id",
                ("$a", HistoricoEnvios.Formatar(Ontem(10))), ("$f", HistoricoEnvios.Formatar(Ontem(22))), ("$id", id));
            return id;
        }

        [Fact]
        public void Entra_no_caixa_do_dia_corrige_a_diferenca_e_baixa_o_estoque()
        {
            var (c, copo) = Loja();
            using (c)
            {
                var ontem = CaixaDeOntem(c, 10_600); // sobraram R$ 6,00: a venda que esqueceram
                var hoje = Caixas.Abrir(c, 5000);

                var id = Caixas.RegistrarVenda(c, Copos(copo, 2, Ontem(15)));

                Assert.Equal(48, Estoque.Saldo(c, copo.Id));
                var r = Caixas.Resumo(c, ontem);
                Assert.Equal(1, r.Vendas);
                Assert.Equal(r.Caixa.FechamentoContadoCentavos, r.DinheiroEsperadoCentavos);
                Assert.Equal(0, Caixas.Resumo(c, hoje.Id).Vendas); // o caixa de hoje não muda

                var venda = Caixas.VendasNoDia(c, DateTime.Today.AddDays(-1)).Single();
                Assert.Equal(id, venda.Id);
                Assert.True(venda.Passada);
                Assert.Equal(Ontem(15), venda.CriadoEm);
                Assert.Empty(Caixas.VendasNoDia(c, DateTime.Today));
                Assert.Empty(Caixas.ItensJaContados(c, id));

                var mov = Estoque.Historico(c, copo.Id, 1).Single();
                Assert.Equal(-2, mov.Quantidade);
                Assert.Equal(HistoricoEnvios.Formatar(Ontem(15)), mov.CriadoEm);
                Assert.StartsWith("Venda passada", mov.Observacao);
            }
        }

        [Fact]
        public void Aparece_nos_relatorios_do_dia_em_que_aconteceu()
        {
            var (c, copo) = Loja();
            using (c)
            {
                Caixas.RegistrarVenda(c, Copos(copo, 2, Ontem(15), FormaPagamento.Pix));
                var ontem = DateTime.Today.AddDays(-1);
                Assert.Equal(600, Relatorios.Vendas(c, ontem, ontem).Totais.TotalCentavos);
                Assert.Equal(0, Relatorios.Vendas(c, DateTime.Today, DateTime.Today).Totais.TotalCentavos);
                Assert.Equal(2, Relatorios.MaisVendidos(c, ontem, ontem).Single().Quantidade);
            }
        }

        [Fact]
        public void Sem_caixa_no_dia_cria_um_so_e_ja_fechado()
        {
            var (c, copo) = Loja();
            using (c)
            {
                Caixas.RegistrarVenda(c, Copos(copo, 1, Ontem(15)));
                Caixas.RegistrarVenda(c, Copos(copo, 1, Ontem(11)));

                Assert.Null(Caixas.Aberto(c));
                var ontem = DateTime.Today.AddDays(-1);
                var caixa = Relatorios.CaixasDoPeriodo(c, ontem, ontem).Single();
                Assert.Equal(2, caixa.Resumo.Vendas);
                Assert.Null(caixa.DiferencaCentavos); // ninguém contou a gaveta: não há diferença a mostrar
                Caixas.Abrir(c, 0); // e não atrapalha abrir o caixa de hoje
            }
        }

        [Fact]
        public void Venda_fora_do_horario_vai_para_o_caixa_mais_proximo_do_mesmo_dia()
        {
            var (c, copo) = Loja();
            using (c)
            {
                var ontem = CaixaDeOntem(c, 10_000);
                Caixas.RegistrarVenda(c, Copos(copo, 1, Ontem(9)));  // antes de abrir
                Caixas.RegistrarVenda(c, Copos(copo, 1, Ontem(23))); // depois de fechar
                Assert.Equal(2, Caixas.Resumo(c, ontem).Vendas);
            }
        }

        [Fact]
        public void Caixa_esquecido_aberto_desde_ontem_recebe_a_venda()
        {
            var (c, copo) = Loja();
            using (c)
            {
                var caixa = Caixas.Abrir(c, 0);
                Sql.Executar(c, "UPDATE caixas SET aberto_em = $a", ("$a", HistoricoEnvios.Formatar(Ontem(10))));
                Caixas.RegistrarVenda(c, Copos(copo, 1, Ontem(15)));
                Assert.Equal(1, Caixas.Resumo(c, caixa.Id).Vendas);
            }
        }

        [Fact]
        public void Contagem_feita_depois_da_venda_nao_desconta_duas_vezes()
        {
            var (c, copo) = Loja();
            using (c)
            {
                // Venderam 2 ontem sem registrar; hoje contaram 48 na prateleira.
                Estoque.Lancar(c, new Lancamento { ProdutoId = copo.Id, Tipo = TipoLancamento.Ajuste, Quantidade = 48 });
                var id = Caixas.RegistrarVenda(c, Copos(copo, 2, Ontem(15)));
                Assert.Equal(48, Estoque.Saldo(c, copo.Id));
                Assert.Equal(new[] { "Copo 500 ml" }, Caixas.ItensJaContados(c, id));

                // Cancelar também não mexe: não houve baixa.
                Caixas.CancelarVenda(c, id, null);
                Assert.Equal(48, Estoque.Saldo(c, copo.Id));
            }
        }

        [Fact]
        public void Contagem_feita_antes_da_venda_nao_impede_a_baixa()
        {
            var (c, copo) = Loja();
            using (c)
            {
                Estoque.Lancar(c, new Lancamento { ProdutoId = copo.Id, Tipo = TipoLancamento.Ajuste, Quantidade = 40 });
                Sql.Executar(c, "UPDATE movimentacoes_estoque SET criado_em = $q WHERE tipo = 'ajuste'",
                    ("$q", HistoricoEnvios.Formatar(Ontem(8))));
                Caixas.RegistrarVenda(c, Copos(copo, 2, Ontem(15)));
                Assert.Equal(38, Estoque.Saldo(c, copo.Id));
            }
        }

        [Fact]
        public void Pode_cancelar_com_o_caixa_do_dia_fechado_mas_so_a_passada()
        {
            var (c, copo) = Loja();
            using (c)
            {
                var caixa = Caixas.Abrir(c, 0);
                var normal = Caixas.RegistrarVenda(c, Copos(copo, 1, null));
                Caixas.Fechar(c, caixa.Id, 300, null);
                var passada = Caixas.RegistrarVenda(c, Copos(copo, 2, Ontem(15)));

                Caixas.CancelarVenda(c, passada, "digitei errado");
                Assert.Equal(49, Estoque.Saldo(c, copo.Id));
                Assert.Throws<ErroValidacao>(() => Caixas.CancelarVenda(c, normal, null));
            }
        }

        [Fact]
        public void Recusa_data_no_futuro_sem_gravar_nada()
        {
            var (c, copo) = Loja();
            using (c)
            {
                Caixas.Abrir(c, 0);
                Assert.Throws<ErroValidacao>(() => Caixas.RegistrarVenda(c, Copos(copo, 1, DateTime.UtcNow.AddDays(1))));
                Assert.Equal(50, Estoque.Saldo(c, copo.Id));
            }
        }

        [Fact]
        public void Venda_normal_nao_e_marcada_como_passada()
        {
            var (c, copo) = Loja();
            using (c)
            {
                var caixa = Caixas.Abrir(c, 0);
                Caixas.RegistrarVenda(c, Copos(copo, 1, null));
                Assert.False(Caixas.Vendas(c, caixa.Id).Single().Passada);
                Assert.Null(Estoque.Historico(c, copo.Id, 1).Single().Observacao);
            }
        }
    }
}