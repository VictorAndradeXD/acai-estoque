using System;
using System.Linq;
using AcaiEstoque.Nucleo;
using AcaiEstoque.Nucleo.Nuvem;
using Microsoft.Data.Sqlite;
using Xunit;

namespace AcaiEstoque.Testes
{
    public class RelatoriosTestes
    {
        static NovaVenda Venda(long produto, long qtd, params (FormaPagamento Forma, long Valor, long Troco)[] pg) => new NovaVenda
        {
            Itens = { new ItemPedido { ProdutoId = produto, Quantidade = qtd } },
            Pagamentos = pg.Select(p => new Pagamento { Forma = p.Forma, ValorCentavos = p.Valor, TrocoCentavos = p.Troco }).ToList(),
        };

        /// <summary>Move a venda para um horário local (o banco guarda em UTC).</summary>
        static void Datar(SqliteConnection c, long vendaId, DateTime local) =>
            Sql.Executar(c, "UPDATE vendas SET criado_em = $d WHERE id = $id",
                ("$d", HistoricoEnvios.Formatar(DateTime.SpecifyKind(local, DateTimeKind.Local))), ("$id", vendaId));

        [Fact]
        public void Vendas_por_dia_respeitam_o_periodo_o_horario_local_e_ignoram_canceladas()
        {
            using var c = Banco.AbrirEmMemoria();
            var copo = Produtos.Salvar(c, new DadosProduto { Nome = "Copo", Venda = TipoVenda.Unidade, PrecoCentavos = 1000 });
            Caixas.Abrir(c, 0);

            var hoje = DateTime.Today;
            // Hoje 23:50 (local): em UTC pode já ser "amanhã", mas tem que contar como hoje.
            var a = Caixas.RegistrarVenda(c, Venda(copo.Id, 2, (FormaPagamento.Dinheiro, 5000, 3000)));
            Datar(c, a, hoje.AddHours(23).AddMinutes(50));
            var b = Caixas.RegistrarVenda(c, Venda(copo.Id, 1, (FormaPagamento.Pix, 400, 0), (FormaPagamento.Credito, 600, 0)));
            Datar(c, b, hoje.AddHours(0).AddMinutes(5));
            var ontem = Caixas.RegistrarVenda(c, Venda(copo.Id, 3, (FormaPagamento.Debito, 3000, 0)));
            Datar(c, ontem, hoje.AddDays(-1).AddHours(12));
            var cancelada = Caixas.RegistrarVenda(c, Venda(copo.Id, 1, (FormaPagamento.Pix, 1000, 0)));
            Caixas.CancelarVenda(c, cancelada, "teste");
            var antiga = Caixas.RegistrarVenda(c, Venda(copo.Id, 1, (FormaPagamento.Pix, 1000, 0)));
            Datar(c, antiga, hoje.AddDays(-10));

            var soHoje = Relatorios.Vendas(c, hoje, hoje);
            Assert.Equal(2, soHoje.Totais.Vendas);
            Assert.Equal(3000, soHoje.Totais.TotalCentavos);
            Assert.Equal(2000, soHoje.Totais.PorForma[FormaPagamento.Dinheiro]); // 50 - 30 de troco
            Assert.Equal(400, soHoje.Totais.PorForma[FormaPagamento.Pix]);
            Assert.Equal(600, soHoje.Totais.PorForma[FormaPagamento.Credito]);
            Assert.Equal(1500, soHoje.Totais.TicketMedioCentavos);
            Assert.Equal(1, soHoje.Canceladas);
            Assert.Equal(hoje, Assert.Single(soHoje.Dias).Dia);

            // Datas invertidas valem o mesmo período.
            var doisDias = Relatorios.Vendas(c, hoje, hoje.AddDays(-1));
            Assert.Equal(3, doisDias.Totais.Vendas);
            Assert.Equal(new[] { hoje, hoje.AddDays(-1) }, doisDias.Dias.Select(d => d.Dia));
            Assert.Equal(3000, doisDias.Dias[1].Totais.PorForma[FormaPagamento.Debito]);
        }

        [Fact]
        public void Mais_vendidos_somam_quantidade_e_valor_sem_canceladas()
        {
            using var c = Banco.AbrirEmMemoria();
            var acai = Produtos.Salvar(c, ProdutosTestes.AcaiKg()); // R$ 59,90/kg
            var copo = Produtos.Salvar(c, new DadosProduto { Nome = "Copo", Venda = TipoVenda.Unidade, PrecoCentavos = 300 });
            Caixas.Abrir(c, 0);
            Caixas.RegistrarVenda(c, Venda(acai.Id, 500, (FormaPagamento.Pix, 2995, 0)));
            Caixas.RegistrarVenda(c, Venda(acai.Id, 250, (FormaPagamento.Pix, 1498, 0)));
            Caixas.RegistrarVenda(c, Venda(copo.Id, 2, (FormaPagamento.Pix, 600, 0)));
            Caixas.CancelarVenda(c, Caixas.RegistrarVenda(c, Venda(copo.Id, 5, (FormaPagamento.Pix, 1500, 0))), null);

            var lista = Relatorios.MaisVendidos(c, DateTime.Today, DateTime.Today);
            Assert.Equal(new[] { acai.Id, copo.Id }, lista.Select(p => p.ProdutoId));
            Assert.Equal(750, lista[0].Quantidade);
            Assert.Equal(2995 + 1498, lista[0].ValorCentavos);
            Assert.Equal(2, lista[0].Vendas);
            Assert.Equal(2, lista[1].Quantidade);
            Assert.Empty(Relatorios.MaisVendidos(c, DateTime.Today.AddDays(-3), DateTime.Today.AddDays(-1)));
        }

        [Fact]
        public void Caixas_do_periodo_mostram_a_diferenca_da_gaveta()
        {
            using var c = Banco.AbrirEmMemoria();
            var copo = Produtos.Salvar(c, new DadosProduto { Nome = "Copo", Venda = TipoVenda.Unidade, PrecoCentavos = 1000 });
            var primeiro = Caixas.Abrir(c, 5000);
            Caixas.RegistrarVenda(c, Venda(copo.Id, 1, (FormaPagamento.Dinheiro, 2000, 1000)));
            Caixas.Fechar(c, primeiro.Id, 5800, null); // esperado 60,00: faltou 2,00
            var segundo = Caixas.Abrir(c, 1000);

            var caixas = Relatorios.CaixasDoPeriodo(c, DateTime.Today, DateTime.Today);
            Assert.Equal(new[] { segundo.Id, primeiro.Id }, caixas.Select(x => x.Resumo.Caixa.Id));
            Assert.Null(caixas[0].DiferencaCentavos);
            Assert.Equal(-200, caixas[1].DiferencaCentavos);
            Assert.Equal(1000, caixas[1].Resumo.TotalVendidoCentavos);
        }

        [Fact]
        public void Estoque_baixo_lista_zerados_e_abaixo_do_minimo()
        {
            using var c = Banco.AbrirEmMemoria();
            Produto Novo(string nome, long minimo, long saldo, bool controla = true)
            {
                var p = Produtos.Salvar(c, new DadosProduto
                {
                    Nome = nome, Venda = TipoVenda.Unidade, PrecoCentavos = 100, EstoqueMinimo = minimo, ControlaEstoque = controla,
                });
                if (saldo != 0)
                    Estoque.Lancar(c, new Lancamento
                    {
                        ProdutoId = p.Id, Tipo = saldo > 0 ? TipoLancamento.Entrada : TipoLancamento.Ajuste, Quantidade = saldo,
                    });
                return p;
            }
            var folgado = Novo("Folgado", 10, 50);
            var noMinimo = Novo("No mínimo", 10, 10);
            var quaseNada = Novo("Quase nada", 10, 2);
            var zerado = Novo("Zerado", 0, 0);
            var semControle = Novo("Sem controle", 0, 0, controla: false);

            var baixo = Relatorios.EstoqueBaixo(c).Select(p => p.Nome).ToList();
            Assert.Equal(new[] { "Zerado", "Quase nada", "No mínimo" }, baixo);
            Assert.DoesNotContain(folgado.Nome, baixo);
            Assert.DoesNotContain(semControle.Nome, baixo);
            Assert.NotNull(quaseNada); Assert.NotNull(noMinimo); Assert.NotNull(zerado);
        }
    }
}
