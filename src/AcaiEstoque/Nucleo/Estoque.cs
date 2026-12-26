using System.Collections.Generic;
using Microsoft.Data.Sqlite;

namespace AcaiEstoque.Nucleo
{
    /// <summary>Lançamentos manuais. Vendas e cancelamentos movimentam o estoque pelo caixa.</summary>
    public enum TipoLancamento
    {
        /// <summary>Mercadoria que chegou. Quantidade é o que entrou.</summary>
        Entrada,
        /// <summary>Mercadoria perdida (venceu, derreteu, caiu). Quantidade é o que saiu.</summary>
        Perda,
        /// <summary>Contagem física. Quantidade é o total contado; o sistema lança a diferença.</summary>
        Ajuste,
    }

    public sealed class Lancamento
    {
        public long ProdutoId { get; set; }
        public TipoLancamento Tipo { get; set; }
        /// <summary>Sempre positiva (ou zero no ajuste), na unidade do produto: gramas ou unidades.</summary>
        public long Quantidade { get; set; }
        /// <summary>Custo total da entrada, opcional.</summary>
        public long? CustoCentavos { get; set; }
        public string? Observacao { get; set; }
    }

    public sealed class Movimentacao
    {
        public long Id { get; set; }
        public long ProdutoId { get; set; }
        public string ProdutoNome { get; set; } = "";
        public TipoVenda Venda { get; set; }
        /// <summary>entrada, venda, perda, ajuste ou cancelamento.</summary>
        public string Tipo { get; set; } = "";
        public long Quantidade { get; set; }
        public long? CustoCentavos { get; set; }
        public long? VendaId { get; set; }
        public string? Observacao { get; set; }
        /// <summary>UTC, ISO-8601.</summary>
        public string CriadoEm { get; set; } = "";
    }

    public static class Estoque
    {
        public static long Saldo(SqliteConnection c, long produtoId) =>
            (long)Sql.Escalar(c, "SELECT saldo FROM estoque_saldos WHERE produto_id = $id", ("$id", produtoId))!;

        /// <summary>Registra o lançamento e devolve o saldo novo.</summary>
        public static long Lancar(SqliteConnection c, Lancamento l) => Sql.EmTransacao(c, () =>
        {
            var produto = Produtos.Buscar(c, l.ProdutoId);
            if (!produto.ControlaEstoque)
                throw new ErroValidacao($"O produto \"{produto.Nome}\" não controla estoque.");
            if (l.Quantidade < 0) throw new ErroValidacao("A quantidade não pode ser negativa.");
            if (l.CustoCentavos < 0) throw new ErroValidacao("O custo não pode ser negativo.");

            string tipo;
            long delta;
            switch (l.Tipo)
            {
                case TipoLancamento.Entrada or TipoLancamento.Perda when l.Quantidade == 0:
                    throw new ErroValidacao("Informe uma quantidade maior que zero.");
                case TipoLancamento.Entrada:
                    (tipo, delta) = ("entrada", l.Quantidade);
                    break;
                case TipoLancamento.Perda:
                    (tipo, delta) = ("perda", -l.Quantidade);
                    break;
                default:
                    var diferenca = l.Quantidade - produto.Saldo;
                    if (diferenca == 0)
                        throw new ErroValidacao("A contagem bate com o saldo atual; nada a ajustar.");
                    (tipo, delta) = ("ajuste", diferenca);
                    break;
            }
            var custo = l.Tipo == TipoLancamento.Entrada ? l.CustoCentavos : null;
            var observacao = string.IsNullOrWhiteSpace(l.Observacao) ? null : l.Observacao!.Trim();

            Sql.Executar(c, @"
                INSERT INTO movimentacoes_estoque (produto_id, tipo, quantidade, custo_centavos, observacao)
                VALUES ($produto, $tipo, $qtd, $custo, $obs)",
                ("$produto", l.ProdutoId), ("$tipo", tipo), ("$qtd", delta), ("$custo", custo), ("$obs", observacao));
            return Saldo(c, l.ProdutoId);
        });

        /// <summary>Movimentações mais recentes primeiro, de um produto ou de todos.</summary>
        public static List<Movimentacao> Historico(SqliteConnection c, long? produtoId, int limite) =>
            Sql.Listar(c, @"
                SELECT m.id, m.produto_id, p.nome, p.venda, m.tipo, m.quantidade, m.custo_centavos,
                       m.venda_id, m.observacao, m.criado_em
                FROM movimentacoes_estoque m
                JOIN produtos p ON p.id = m.produto_id
                WHERE $produto IS NULL OR m.produto_id = $produto
                ORDER BY m.id DESC
                LIMIT $limite",
                r => new Movimentacao
                {
                    Id = r.GetInt64(0),
                    ProdutoId = r.GetInt64(1),
                    ProdutoNome = r.GetString(2),
                    Venda = Produtos.DeTexto(r.GetString(3)),
                    Tipo = r.GetString(4),
                    Quantidade = r.GetInt64(5),
                    CustoCentavos = Sql.LongOuNulo(r, 6),
                    VendaId = Sql.LongOuNulo(r, 7),
                    Observacao = Sql.TextoOuNulo(r, 8),
                    CriadoEm = r.GetString(9),
                },
                ("$produto", produtoId), ("$limite", limite));
    }
}
