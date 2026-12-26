using System.Linq;
using AcaiEstoque.Nucleo;
using Xunit;

namespace AcaiEstoque.Testes
{
    public class ProdutosTestes
    {
        internal static DadosProduto AcaiKg() => new DadosProduto
        {
            Nome = "Açaí tradicional",
            Venda = TipoVenda.Peso,
            PrecoCentavos = 5990,
            ControlaEstoque = true,
            EstoqueMinimo = 2000,
        };

        [Fact]
        public void Calcula_valor_por_peso_e_por_unidade()
        {
            Assert.Equal(2306, Produtos.ValorCentavos(TipoVenda.Peso, 5990, 385));
            Assert.Equal(5990, Produtos.ValorCentavos(TipoVenda.Peso, 5990, 1000));
            Assert.Equal(0, Produtos.ValorCentavos(TipoVenda.Peso, 1000, 0));
            Assert.Equal(900, Produtos.ValorCentavos(TipoVenda.Unidade, 300, 3));
        }

        [Fact]
        public void Cria_lista_e_atualiza()
        {
            using var c = Banco.AbrirEmMemoria();
            var criado = Produtos.Salvar(c, AcaiKg());
            Assert.Equal(0, criado.Saldo);
            Assert.True(criado.Ativo);

            var dados = AcaiKg();
            dados.Id = criado.Id;
            dados.PrecoCentavos = 6490;
            dados.CodigoBarras = "   ";
            var atualizado = Produtos.Salvar(c, dados);
            Assert.Equal(6490, atualizado.PrecoCentavos);
            Assert.Null(atualizado.CodigoBarras);

            dados.CodigoBarras = " 7891234567895 ";
            Assert.Equal("7891234567895", Produtos.Salvar(c, dados).CodigoBarras);

            Assert.Single(Produtos.Listar(c, false));
        }

        [Fact]
        public void Recusa_nome_repetido_entre_ativos()
        {
            using var c = Banco.AbrirEmMemoria();
            var primeiro = Produtos.Salvar(c, AcaiKg());

            // Mesmo nome com outra caixa (inclusive nos acentos) e espaços sobrando.
            var repetido = AcaiKg();
            repetido.Nome = "  AÇAÍ   Tradicional ";
            Assert.Throws<ErroValidacao>(() => Produtos.Salvar(c, repetido));

            // Desativado, o nome fica livre de novo.
            Produtos.DefinirAtivo(c, primeiro.Id, false);
            var segundo = Produtos.Salvar(c, AcaiKg());
            Assert.Equal("Açaí tradicional", segundo.Nome);
            Assert.Single(Produtos.Listar(c, false));
            Assert.Equal(2, Produtos.Listar(c, true).Count);

            // Reativar o antigo colidiria com o novo.
            Assert.Throws<ErroValidacao>(() => Produtos.DefinirAtivo(c, primeiro.Id, true));
        }

        [Fact]
        public void Valida_campos()
        {
            using var c = Banco.AbrirEmMemoria();
            var semNome = AcaiKg();
            semNome.Nome = "  ";
            Assert.Throws<ErroValidacao>(() => Produtos.Salvar(c, semNome));

            var precoNegativo = AcaiKg();
            precoNegativo.PrecoCentavos = -1;
            Assert.Throws<ErroValidacao>(() => Produtos.Salvar(c, precoNegativo));

            var inexistente = AcaiKg();
            inexistente.Id = 42;
            Assert.Throws<NaoEncontrado>(() => Produtos.Salvar(c, inexistente));
        }

        static Lancamento Lanc(long produtoId, TipoLancamento tipo, long quantidade) =>
            new Lancamento { ProdutoId = produtoId, Tipo = tipo, Quantidade = quantidade };

        [Fact]
        public void Entrada_perda_e_ajuste_movimentam_o_saldo()
        {
            using var c = Banco.AbrirEmMemoria();
            var acai = Produtos.Salvar(c, AcaiKg());

            var entrada = Lanc(acai.Id, TipoLancamento.Entrada, 10_000);
            entrada.CustoCentavos = 18_000;
            Assert.Equal(10_000, Estoque.Lancar(c, entrada));
            Assert.Equal(9_500, Estoque.Lancar(c, Lanc(acai.Id, TipoLancamento.Perda, 500)));
            // Contou 9,2 kg: o sistema lança -300 g.
            Assert.Equal(9_200, Estoque.Lancar(c, Lanc(acai.Id, TipoLancamento.Ajuste, 9_200)));

            var h = Estoque.Historico(c, acai.Id, 10);
            Assert.Equal(new[] { ("ajuste", -300L), ("perda", -500L), ("entrada", 10_000L) },
                h.Select(m => (m.Tipo, m.Quantidade)).ToArray());
            Assert.Equal(18_000, h[2].CustoCentavos);
        }

        [Fact]
        public void Recusa_lancamentos_invalidos()
        {
            using var c = Banco.AbrirEmMemoria();
            var acai = Produtos.Salvar(c, AcaiKg());

            foreach (var l in new[]
            {
                Lanc(acai.Id, TipoLancamento.Entrada, 0),
                Lanc(acai.Id, TipoLancamento.Perda, -1),
                Lanc(acai.Id, TipoLancamento.Ajuste, 0), // saldo já é zero
            })
                Assert.Throws<ErroValidacao>(() => Estoque.Lancar(c, l));
            Assert.Throws<NaoEncontrado>(() => Estoque.Lancar(c, Lanc(999, TipoLancamento.Entrada, 1)));

            var semEstoque = AcaiKg();
            semEstoque.Nome = "Taxa de entrega";
            semEstoque.ControlaEstoque = false;
            var taxa = Produtos.Salvar(c, semEstoque);
            Assert.Throws<ErroValidacao>(() => Estoque.Lancar(c, Lanc(taxa.Id, TipoLancamento.Entrada, 1)));
            Assert.Empty(Estoque.Historico(c, null, 10));

            // A transação que falhou não deixou nada pendurado: dá para lançar de novo.
            Assert.Equal(1, Estoque.Lancar(c, Lanc(acai.Id, TipoLancamento.Entrada, 1)));
        }
    }
}
