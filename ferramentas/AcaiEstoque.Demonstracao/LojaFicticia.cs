using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AcaiEstoque.Nucleo;
using AcaiEstoque.Nucleo.Nuvem;
using Microsoft.Data.Sqlite;

namespace AcaiEstoque.Demonstracao
{
    /// <summary>
    /// Cria um banco com cerca de um mês de movimento inventado, usando as regras do próprio app.
    /// O app grava tudo com a hora de agora; por isso as datas são acertadas depois, direto no banco.
    /// </summary>
    internal sealed class LojaFicticia
    {
        const int Dias = 27;
        const long FundoDeTroco = 15_000;

        // Semente fixa: a loja sai sempre igual.
        readonly Random sorte = new Random(42);
        readonly SqliteConnection c;
        readonly DateTime agora = DateTime.Now;

        long tradicional, zero, cupuacu, garrafa, agua, refrigerante, suco, granola, leite, morango, pacoca, embalagem;
        long[] extras = Array.Empty<long>();

        LojaFicticia(SqliteConnection c) => this.c = c;

        public static void Criar(string pasta)
        {
            using var c = Banco.Abrir(Path.Combine(pasta, "acai.db"));
            new LojaFicticia(c).Preencher();
        }

        void Preencher()
        {
            CadastrarProdutos();
            var hoje = agora.Date;
            for (var dia = hoje.AddDays(-Dias); dia < hoje; dia = dia.AddDays(1))
            {
                Repor(dia, primeiroDia: dia == hoje.AddDays(-Dias));
                var caixa = AbrirCaixa(dia.AddHours(10));
                var cheio = dia.DayOfWeek is DayOfWeek.Friday or DayOfWeek.Saturday or DayOfWeek.Sunday;
                Vender(dia.AddHours(10), dia.AddHours(21).AddMinutes(40), cheio ? sorte.Next(30, 42) : sorte.Next(20, 30));
                FecharCaixa(caixa, dia.AddHours(22));
            }
            // Hoje o caixa está aberto. Logo depois da meia-noite não cabe venda nenhuma antes de agora.
            var abertura = agora.AddHours(-6) > hoje ? agora.AddHours(-6) : hoje;
            AbrirCaixa(abertura);
            Vender(abertura, agora.AddMinutes(-3), (agora - abertura).TotalMinutes > 60 ? 11 : 0);
        }

        long Produto(string nome, TipoVenda venda, long preco, long minimo, string? codigo = null) =>
            Produtos.Salvar(c, new DadosProduto { Nome = nome, Venda = venda, PrecoCentavos = preco, EstoqueMinimo = minimo, CodigoBarras = codigo }).Id;

        void CadastrarProdutos()
        {
            tradicional = Produto("Açaí tradicional", TipoVenda.Peso, 5990, 15_000);
            zero = Produto("Açaí zero açúcar", TipoVenda.Peso, 6490, 8_000);
            cupuacu = Produto("Creme de cupuaçu", TipoVenda.Peso, 6290, 5_000);
            garrafa = Produto("Açaí na garrafa 300 ml", TipoVenda.Unidade, 1490, 12, "7890000000017");
            agua = Produto("Água mineral 500 ml", TipoVenda.Unidade, 400, 24, "7890000000024");
            refrigerante = Produto("Refrigerante lata 350 ml", TipoVenda.Unidade, 650, 24, "7890000000031");
            suco = Produto("Suco de laranja 300 ml", TipoVenda.Unidade, 900, 10, "7890000000048");
            granola = Produto("Granola (porção)", TipoVenda.Unidade, 250, 30);
            leite = Produto("Leite em pó (porção)", TipoVenda.Unidade, 300, 30);
            morango = Produto("Morango (porção)", TipoVenda.Unidade, 450, 20);
            pacoca = Produto("Paçoca", TipoVenda.Unidade, 200, 40, "7890000000055");
            embalagem = Produto("Embalagem para viagem", TipoVenda.Unidade, 100, 50);
            Produtos.DefinirAtivo(c, Produto("Sorvete de flocos", TipoVenda.Peso, 4990, 0), false);
            extras = new[] { granola, leite, morango, pacoca, agua, refrigerante, suco, garrafa, embalagem };
        }

        /// <summary>Tudo no primeiro dia; depois, às segundas e quintas.</summary>
        void Repor(DateTime dia, bool primeiroDia)
        {
            var quando = dia.AddHours(8);
            if (dia.Day % 9 == 0) Lancar(quando, morango, TipoLancamento.Perda, 3, null, "Passou do ponto");
            if (!primeiroDia && dia.DayOfWeek is not (DayOfWeek.Monday or DayOfWeek.Thursday)) return;
            Lancar(quando, tradicional, TipoLancamento.Entrada, 36_500, 80_300);
            Lancar(quando, zero, TipoLancamento.Entrada, 12_000, 30_000);
            Lancar(quando, cupuacu, TipoLancamento.Entrada, 9_000, 20_700);
            foreach (var (produto, quantidade, custo) in new[]
            {
                (granola, 24L, 1_920L), (leite, 27L, 3_240L), (morango, 18L, 3_600L), (pacoca, 22L, 1_760L), (agua, 24L, 2_880L),
                (refrigerante, 16L, 4_800L), (embalagem, 24L, 960L), (suco, 8L, 3_200L), (garrafa, 8L, 5_600L),
            })
                Lancar(quando, produto, TipoLancamento.Entrada, primeiroDia ? quantidade * 2 : quantidade, primeiroDia ? custo * 2 : custo);
        }

        void Lancar(DateTime quando, long produto, TipoLancamento tipo, long quantidade, long? custo, string? observacao = null)
        {
            Estoque.Lancar(c, new Lancamento { ProdutoId = produto, Tipo = tipo, Quantidade = quantidade, CustoCentavos = custo, Observacao = observacao });
            Datar("UPDATE movimentacoes_estoque SET criado_em = $quando WHERE id = (SELECT MAX(id) FROM movimentacoes_estoque)", quando);
        }

        long AbrirCaixa(DateTime quando)
        {
            var id = Caixas.Abrir(c, FundoDeTroco).Id;
            Datar("UPDATE caixas SET aberto_em = $quando WHERE id = $id", quando, id);
            return id;
        }

        void FecharCaixa(long id, DateTime quando)
        {
            // Quase sempre o dinheiro bate; às vezes sobra ou falta um pouco.
            var diferenca = sorte.NextDouble() < 0.7 ? 0 : new long[] { -200, -50, 100, -500, 25 }[sorte.Next(5)];
            Caixas.Fechar(c, id, Caixas.Resumo(c, id).DinheiroEsperadoCentavos + diferenca, null);
            Datar("UPDATE caixas SET fechado_em = $quando WHERE id = $id", quando, id);
        }

        void Vender(DateTime inicio, DateTime fim, int vendas)
        {
            var horas = Enumerable.Range(0, vendas)
                .Select(_ => inicio.AddMinutes(sorte.NextDouble() * (fim - inicio).TotalMinutes)).OrderBy(h => h).ToList();
            foreach (var hora in horas)
            {
                var itens = new List<ItemPedido> { new ItemPedido { ProdutoId = Sabor(), Quantidade = sorte.Next(230, 620) } };
                foreach (var extra in Enumerable.Range(0, sorte.Next(0, 4)).Select(_ => extras[sorte.Next(extras.Length)]).Distinct())
                    itens.Add(new ItemPedido { ProdutoId = extra, Quantidade = 1 });
                var total = itens.Sum(i =>
                {
                    var p = Produtos.Buscar(c, i.ProdutoId);
                    return Produtos.ValorCentavos(p.Venda, p.PrecoCentavos, i.Quantidade);
                });
                var id = Caixas.RegistrarVenda(c, new NovaVenda { Itens = itens, Pagamentos = { Pagamento(total) } });
                Datar("UPDATE vendas SET criado_em = $quando WHERE id = $id", hora, id);
                Datar("UPDATE movimentacoes_estoque SET criado_em = $quando WHERE venda_id = $id", hora, id);
            }
        }

        long Sabor()
        {
            var x = sorte.NextDouble();
            return x < 0.68 ? tradicional : x < 0.84 ? zero : cupuacu;
        }

        Pagamento Pagamento(long total)
        {
            var x = sorte.NextDouble();
            if (x < 0.80)
                return new Pagamento { Forma = x < 0.44 ? FormaPagamento.Pix : x < 0.62 ? FormaPagamento.Debito : FormaPagamento.Credito, ValorCentavos = total };
            var nota = (total + 999) / 1_000 * 1_000;
            return new Pagamento { Forma = FormaPagamento.Dinheiro, ValorCentavos = nota, TrocoCentavos = nota - total };
        }

        void Datar(string sql, DateTime quando, long id = 0)
        {
            using var comando = c.CreateCommand();
            comando.CommandText = sql;
            comando.Parameters.AddWithValue("$quando", HistoricoEnvios.Formatar(quando));
            if (sql.Contains("$id")) comando.Parameters.AddWithValue("$id", id);
            comando.ExecuteNonQuery();
        }
    }
}
