using System.Collections.Generic;
using System.Linq;
using AcaiEstoque.Nucleo;
using Microsoft.Data.Sqlite;
using Xunit;

namespace AcaiEstoque.Testes
{
    public class CaixaTestes
    {
        static (SqliteConnection C, Produto Acai, Produto Copo, Produto Taxa) Loja()
        {
            var c = Banco.AbrirEmMemoria();
            var acai = Produtos.Salvar(c, ProdutosTestes.AcaiKg()); // R$ 59,90/kg
            var copo = Produtos.Salvar(c, new DadosProduto { Nome = "Copo 500 ml", Venda = TipoVenda.Unidade, PrecoCentavos = 300 });
            var taxa = Produtos.Salvar(c, new DadosProduto
            {
                Nome = "Taxa de entrega", Venda = TipoVenda.Unidade, PrecoCentavos = 500, ControlaEstoque = false,
            });
            Estoque.Lancar(c, new Lancamento { ProdutoId = acai.Id, Tipo = TipoLancamento.Entrada, Quantidade = 10_000 });
            Estoque.Lancar(c, new Lancamento { ProdutoId = copo.Id, Tipo = TipoLancamento.Entrada, Quantidade = 50 });
            return (c, acai, copo, taxa);
        }

        static NovaVenda Venda(long desconto, IEnumerable<(long Produto, long Qtd)> itens, params (FormaPagamento, long, long)[] pagamentos) =>
            new NovaVenda
            {
                DescontoCentavos = desconto,
                Itens = itens.Select(i => new ItemPedido { ProdutoId = i.Produto, Quantidade = i.Qtd }).ToList(),
                Pagamentos = pagamentos.Select(p => new Pagamento { Forma = p.Item1, ValorCentavos = p.Item2, TrocoCentavos = p.Item3 }).ToList(),
            };

        [Fact]
        public void Abre_so_um_caixa_e_nao_vende_sem_caixa()
        {
            var (c, acai, _, _) = Loja();
            using (c)
            {
                Assert.Null(Caixas.Aberto(c));
                Assert.Throws<ErroValidacao>(() => Caixas.RegistrarVenda(c,
                    Venda(0, new[] { (acai.Id, 100L) }, (FormaPagamento.Pix, 599, 0))));

                var caixa = Caixas.Abrir(c, 5000);
                Assert.Equal(5000, caixa.AberturaCentavos);
                Assert.Equal(caixa.Id, Caixas.Aberto(c)!.Id);
                Assert.Throws<ErroValidacao>(() => Caixas.Abrir(c, 0));
            }
        }

        [Fact]
        public void Venda_com_peso_unidade_e_troco_baixa_o_estoque()
        {
            var (c, acai, copo, taxa) = Loja();
            using (c)
            {
                var caixa = Caixas.Abrir(c, 5000);
                // 385 g a R$ 59,90/kg = R$ 23,06; 2 copos = R$ 6,00; taxa R$ 5,00 → R$ 34,06. Pagou R$ 50 em dinheiro.
                var id = Caixas.RegistrarVenda(c, Venda(0,
                    new[] { (acai.Id, 385L), (copo.Id, 2L), (taxa.Id, 1L) },
                    (FormaPagamento.Dinheiro, 5000, 1594)));

                Assert.Equal(10_000 - 385, Estoque.Saldo(c, acai.Id));
                Assert.Equal(48, Estoque.Saldo(c, copo.Id));
                Assert.Equal(0, Estoque.Saldo(c, taxa.Id)); // não controla estoque: nenhuma movimentação

                var venda = Caixas.Vendas(c, caixa.Id).Single();
                Assert.Equal(id, venda.Id);
                Assert.Equal(3406, venda.TotalCentavos);
                Assert.Equal(1594, venda.TrocoCentavos);
                Assert.Equal("Açaí tradicional 0,385 kg, Copo 500 ml 2 un, Taxa de entrega 1 un", venda.Itens);
                Assert.Equal("Dinheiro", venda.Formas);
            }
        }

        [Fact]
        public void Pagamento_misto_e_desconto()
        {
            var (c, acai, copo, _) = Loja();
            using (c)
            {
                var caixa = Caixas.Abrir(c, 0);
                // 1 kg = R$ 59,90, desconto de R$ 0,90 → R$ 59,00: R$ 40 no Pix + R$ 20 em dinheiro (troco R$ 1).
                Caixas.RegistrarVenda(c, Venda(90, new[] { (acai.Id, 1000L) },
                    (FormaPagamento.Pix, 4000, 0), (FormaPagamento.Dinheiro, 2000, 100)));
                Caixas.RegistrarVenda(c, Venda(0, new[] { (copo.Id, 1L) }, (FormaPagamento.Credito, 300, 0)));

                var r = Caixas.Resumo(c, caixa.Id);
                Assert.Equal(2, r.Vendas);
                Assert.Equal(5900 + 300, r.TotalVendidoCentavos);
                Assert.Equal(90, r.DescontosCentavos);
                Assert.Equal(4000, r.PorForma[FormaPagamento.Pix]);
                Assert.Equal(1900, r.PorForma[FormaPagamento.Dinheiro]);
                Assert.Equal(300, r.PorForma[FormaPagamento.Credito]);
                Assert.Equal(0, r.PorForma[FormaPagamento.Debito]);
                Assert.Equal(1900, r.DinheiroEsperadoCentavos);
            }
        }

        [Fact]
        public void Recusa_vendas_invalidas_sem_gravar_nada()
        {
            var (c, acai, copo, _) = Loja();
            using (c)
            {
                var caixa = Caixas.Abrir(c, 0);
                var copo2 = new[] { (copo.Id, 2L) }; // R$ 6,00
                foreach (var v in new[]
                {
                    Venda(0, new (long, long)[0], (FormaPagamento.Pix, 100, 0)),           // sem itens
                    Venda(0, new[] { (copo.Id, 0L) }, (FormaPagamento.Pix, 100, 0)),       // quantidade zero
                    Venda(0, copo2, (FormaPagamento.Pix, 500, 0)),                         // falta dinheiro
                    Venda(0, copo2, (FormaPagamento.Pix, 700, 0)),                         // pix passou do total
                    Venda(0, copo2, (FormaPagamento.Pix, 700, 100)),                       // troco no pix
                    Venda(0, copo2, (FormaPagamento.Dinheiro, 600, 600)),                  // troco = valor
                    Venda(700, copo2),                                                     // desconto > total
                    Venda(-1, copo2, (FormaPagamento.Pix, 601, 0)),                        // desconto negativo
                })
                    Assert.Throws<ErroValidacao>(() => Caixas.RegistrarVenda(c, v));
                Assert.Throws<NaoEncontrado>(() => Caixas.RegistrarVenda(c, Venda(0, new[] { (999L, 1L) })));

                Produtos.DefinirAtivo(c, acai.Id, false);
                Assert.Throws<ErroValidacao>(() => Caixas.RegistrarVenda(c,
                    Venda(0, new[] { (acai.Id, 100L) }, (FormaPagamento.Pix, 599, 0))));

                Assert.Empty(Caixas.Vendas(c, caixa.Id));
                Assert.Equal(50, Estoque.Saldo(c, copo.Id));

                // Desconto total: venda de graça, sem pagamento.
                Caixas.RegistrarVenda(c, Venda(600, copo2));
                Assert.Single(Caixas.Vendas(c, caixa.Id));
            }
        }

        [Fact]
        public void Estoque_zerado_nao_impede_a_venda()
        {
            var (c, _, copo, _) = Loja();
            using (c)
            {
                Caixas.Abrir(c, 0);
                Caixas.RegistrarVenda(c, Venda(0, new[] { (copo.Id, 60L) }, (FormaPagamento.Pix, 18000, 0)));
                Assert.Equal(-10, Estoque.Saldo(c, copo.Id));
            }
        }

        [Fact]
        public void Cancelar_devolve_o_estoque_e_sai_do_resumo()
        {
            var (c, acai, copo, _) = Loja();
            using (c)
            {
                var caixa = Caixas.Abrir(c, 1000);
                var id = Caixas.RegistrarVenda(c, Venda(0, new[] { (acai.Id, 500L), (copo.Id, 1L) },
                    (FormaPagamento.Dinheiro, 3295, 0)));
                Caixas.CancelarVenda(c, id, " cliente desistiu ");

                Assert.Equal(10_000, Estoque.Saldo(c, acai.Id));
                Assert.Equal(50, Estoque.Saldo(c, copo.Id));
                var v = Caixas.Vendas(c, caixa.Id).Single();
                Assert.True(v.Cancelada);
                Assert.Equal("cliente desistiu", v.MotivoCancelamento);

                var r = Caixas.Resumo(c, caixa.Id);
                Assert.Equal(0, r.Vendas);
                Assert.Equal(1, r.Canceladas);
                Assert.Equal(1000, r.DinheiroEsperadoCentavos);

                Assert.Throws<ErroValidacao>(() => Caixas.CancelarVenda(c, id, null)); // já cancelada
                Assert.Throws<NaoEncontrado>(() => Caixas.CancelarVenda(c, 999, null));
                Assert.Equal(new[] { "cancelamento", "cancelamento", "venda", "venda" },
                    Estoque.Historico(c, null, 4).Select(m => m.Tipo).ToArray());
            }
        }

        [Fact]
        public void Fecha_o_caixa_e_permite_abrir_outro()
        {
            var (c, _, copo, _) = Loja();
            using (c)
            {
                var caixa = Caixas.Abrir(c, 2000);
                var id = Caixas.RegistrarVenda(c, Venda(0, new[] { (copo.Id, 1L) }, (FormaPagamento.Dinheiro, 300, 0)));
                Caixas.Fechar(c, caixa.Id, 2250, " faltou troco ");

                var fechado = Caixas.Buscar(c, caixa.Id);
                Assert.NotNull(fechado.FechadoEm);
                Assert.Equal(2250, fechado.FechamentoContadoCentavos);
                Assert.Equal("faltou troco", fechado.Observacao);
                Assert.Null(Caixas.Aberto(c));
                Assert.Throws<ErroValidacao>(() => Caixas.Fechar(c, caixa.Id, 0, null));
                // Venda de caixa fechado não se cancela mais.
                Assert.Throws<ErroValidacao>(() => Caixas.CancelarVenda(c, id, null));

                var novo = Caixas.Abrir(c, 0);
                Assert.Throws<ErroValidacao>(() => Caixas.CancelarVenda(c, id, null));
                Assert.NotEqual(caixa.Id, novo.Id);
            }
        }

        [Fact]
        public void Calcula_falta_troco_e_problemas_do_pagamento()
        {
            var r = Caixas.CalcularPagamento(3406, 5000, 0, 0, 0);
            Assert.Null(r.Problema);
            Assert.Equal(1594, r.TrocoCentavos);
            Assert.Equal(1594, r.Pagamentos.Single().TrocoCentavos);

            r = Caixas.CalcularPagamento(3406, 1000, 2000, 0, 0);
            Assert.Equal(406, r.FaltaCentavos);
            Assert.NotNull(r.Problema);

            r = Caixas.CalcularPagamento(3406, 0, 3406, 0, 0);
            Assert.Null(r.Problema);
            Assert.Equal(0, r.TrocoCentavos);

            r = Caixas.CalcularPagamento(3406, 0, 2000, 2000, 0);
            Assert.NotNull(r.Problema); // cartão + pix passou do total

            r = Caixas.CalcularPagamento(3406, 1000, 2000, 500, 0);
            Assert.Null(r.Problema);
            Assert.Equal(94, r.TrocoCentavos);
            Assert.Equal(3, r.Pagamentos.Count);
        }
    }
}
