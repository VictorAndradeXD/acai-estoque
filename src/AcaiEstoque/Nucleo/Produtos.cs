using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;

namespace AcaiEstoque.Nucleo
{
    /// <summary>Como o produto é vendido, o que define a unidade das quantidades.</summary>
    public enum TipoVenda
    {
        /// <summary>Preço por kg; quantidades em gramas.</summary>
        Peso,
        /// <summary>Preço por unidade; quantidades em unidades.</summary>
        Unidade,
    }

    public sealed class Produto
    {
        public long Id { get; set; }
        public string Nome { get; set; } = "";
        public TipoVenda Venda { get; set; }
        public long PrecoCentavos { get; set; }
        public bool ControlaEstoque { get; set; }
        public long EstoqueMinimo { get; set; }
        public string? CodigoBarras { get; set; }
        public bool Ativo { get; set; }
        public long Saldo { get; set; }
    }

    /// <summary>Dados vindos do formulário. Sem Id cria; com Id atualiza.</summary>
    public sealed class DadosProduto
    {
        public long? Id { get; set; }
        public string Nome { get; set; } = "";
        public TipoVenda Venda { get; set; }
        public long PrecoCentavos { get; set; }
        public bool ControlaEstoque { get; set; } = true;
        public long EstoqueMinimo { get; set; }
        public string? CodigoBarras { get; set; }
    }

    public static class Produtos
    {
        internal static string ComoTexto(TipoVenda v) => v == TipoVenda.Peso ? "peso" : "unidade";

        internal static TipoVenda DeTexto(string s) => s switch
        {
            "peso" => TipoVenda.Peso,
            "unidade" => TipoVenda.Unidade,
            _ => throw new InvalidOperationException($"tipo de venda desconhecido: {s}"),
        };

        /// <summary>
        /// Valor em centavos de uma quantidade. Para peso, arredonda meio centavo para cima
        /// (ex.: 385 g a R$ 59,90/kg = R$ 23,06).
        /// </summary>
        public static long ValorCentavos(TipoVenda venda, long precoCentavos, long quantidade) =>
            venda == TipoVenda.Unidade ? precoCentavos * quantidade : (precoCentavos * quantidade + 500) / 1000;

        // As colunas ncm e cfop (da migração 001) ficam no banco, sempre vazias: o app não usa.
        const string Select = @"
            SELECT p.id, p.nome, p.venda, p.preco_centavos, p.controla_estoque, p.estoque_minimo,
                   p.codigo_barras, p.ativo, s.saldo
            FROM produtos p
            JOIN estoque_saldos s ON s.produto_id = p.id";

        static Produto DeLinha(SqliteDataReader r) => new Produto
        {
            Id = r.GetInt64(0),
            Nome = r.GetString(1),
            Venda = DeTexto(r.GetString(2)),
            PrecoCentavos = r.GetInt64(3),
            ControlaEstoque = r.GetInt64(4) != 0,
            EstoqueMinimo = r.GetInt64(5),
            CodigoBarras = Sql.TextoOuNulo(r, 6),
            Ativo = r.GetInt64(7) != 0,
            Saldo = r.GetInt64(8),
        };

        public static List<Produto> Listar(SqliteConnection c, bool incluirInativos) =>
            Sql.Listar(c, Select + " WHERE p.ativo = 1 OR $inativos ORDER BY p.ativo DESC, p.nome_chave",
                DeLinha, ("$inativos", incluirInativos));

        public static Produto Buscar(SqliteConnection c, long id) =>
            Sql.Listar(c, Select + " WHERE p.id = $id", DeLinha, ("$id", id)).FirstOrDefault()
            ?? throw new NaoEncontrado();

        /// <summary>Texto vazio vira null; o resto perde espaços nas pontas.</summary>
        static string? Opcional(string? texto)
        {
            var t = texto?.Trim();
            return string.IsNullOrEmpty(t) ? null : t;
        }

        /// <summary>"  Açaí   Tradicional " -> "Açaí Tradicional".</summary>
        internal static string NormalizarEspacos(string nome) =>
            string.Join(" ", (nome ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        /// <summary>"  Açaí   Tradicional " -> "açaí tradicional" (entende acentos, ao contrário do NOCASE do SQLite).</summary>
        internal static string ChaveDoNome(string nome) => NormalizarEspacos(nome).ToLowerInvariant();

        public static Produto Salvar(SqliteConnection c, DadosProduto d)
        {
            var nome = NormalizarEspacos(d.Nome);
            if (nome.Length == 0) throw new ErroValidacao("Informe o nome do produto.");
            if (d.PrecoCentavos < 0) throw new ErroValidacao("O preço não pode ser negativo.");
            if (d.EstoqueMinimo < 0) throw new ErroValidacao("O estoque mínimo não pode ser negativo.");
            var codigoBarras = Opcional(d.CodigoBarras);

            var p = new (string, object?)[]
            {
                ("$id", d.Id),
                ("$nome", nome),
                ("$chave", ChaveDoNome(nome)),
                ("$venda", ComoTexto(d.Venda)),
                ("$preco", d.PrecoCentavos),
                ("$controla", d.ControlaEstoque),
                ("$minimo", d.EstoqueMinimo),
                ("$codigo", codigoBarras),
            };

            long id;
            try
            {
                if (d.Id is null)
                {
                    id = (long)Sql.Escalar(c, @"
                        INSERT INTO produtos (nome, nome_chave, venda, preco_centavos, controla_estoque,
                                              estoque_minimo, codigo_barras)
                        VALUES ($nome, $chave, $venda, $preco, $controla, $minimo, $codigo)
                        RETURNING id", p)!;
                }
                else
                {
                    var alteradas = Sql.Executar(c, @"
                        UPDATE produtos
                        SET nome = $nome, nome_chave = $chave, venda = $venda, preco_centavos = $preco,
                            controla_estoque = $controla, estoque_minimo = $minimo, codigo_barras = $codigo,
                            atualizado_em = strftime('%Y-%m-%dT%H:%M:%fZ', 'now')
                        WHERE id = $id", p);
                    if (alteradas == 0) throw new NaoEncontrado();
                    id = d.Id.Value;
                }
            }
            catch (SqliteException e) when (Sql.ViolouUnicidade(e))
            {
                throw new ErroValidacao("Já existe um produto ativo com esse nome ou com esse código de barras.");
            }
            return Buscar(c, id);
        }

        /// <summary>Desativar esconde o produto do caixa sem apagar o histórico de vendas.</summary>
        public static void DefinirAtivo(SqliteConnection c, long id, bool ativo)
        {
            int alteradas;
            try
            {
                alteradas = Sql.Executar(c, @"
                    UPDATE produtos SET ativo = $ativo, atualizado_em = strftime('%Y-%m-%dT%H:%M:%fZ', 'now')
                    WHERE id = $id", ("$id", id), ("$ativo", ativo));
            }
            catch (SqliteException e) when (Sql.ViolouUnicidade(e))
            {
                throw new ErroValidacao("Já existe outro produto ativo com esse nome.");
            }
            if (alteradas == 0) throw new NaoEncontrado();
        }
    }
}
